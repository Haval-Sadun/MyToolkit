using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace MyToolkit.Services.Beam;

/// <summary>How a beam ended on the sending side.</summary>
public enum BeamOutcome
{
    Sent,
    TimedOut,
    Cancelled,
    TooManyAttempts,
}

/// <summary>Why a beam failed on the receiving side.</summary>
public enum BeamFailure
{
    /// <summary>Nothing answered at that address.</summary>
    Unreachable,

    /// <summary>The code was not the one shown on the sending phone.</summary>
    WrongCode,

    /// <summary>The data did not arrive whole, or was not from a beam of this app.</summary>
    Damaged,
}

public sealed class BeamException(BeamFailure failure, Exception? inner = null) : Exception(failure.ToString(), inner)
{
    public BeamFailure Failure { get; } = failure;
}

/// <summary>What both sides of a beam agree on: the wire format and the keys. The code never travels; it only unlocks the data.
/// Wire: sender sends magic, salt, challenge; receiver answers HMAC(key, challenge); sender then sends AES-GCM nonce, tag, length and data. key = PBKDF2(code, salt).
/// Two apps with different <paramref name="Tag"/>s ignore each other's beams, so an app only ever receives its own.
/// The code is short on purpose (typed by hand): it stops guessing at the sender, not an attacker who records the whole transfer and tries every code offline.</summary>
/// <param name="Tag">A short ASCII name of the app (such as "ZTB"); the magic, the discovery question and the answer are built from it. Changing it breaks beams with older versions.</param>
/// <param name="LinkScheme">The URI scheme of the beam link in the QR code (such as "ztbeam").</param>
/// <param name="DiscoveryPort">The UDP port the sender answers "who is beaming?" on.</param>
/// <param name="CodeLength">How many digits the code has.</param>
/// <param name="MaxBytes">The largest payload a receiver accepts.</param>
public sealed record BeamProtocol(string Tag, string LinkScheme, int DiscoveryPort = 48240, int CodeLength = 6, long MaxBytes = 256L * 1024 * 1024)
{
    private const int Iterations = 100_000;

    internal byte[] Magic => Encoding.ASCII.GetBytes(Tag + "1");

    internal byte[] Ask => Encoding.ASCII.GetBytes(Tag + "?");

    internal string AnswerPrefix => Tag + "! ";

    /// <summary>A new random code of digits.</summary>
    public string NewCode() => string.Concat(Enumerable.Range(0, CodeLength).Select(_ => RandomNumberGenerator.GetInt32(0, 10)));

    internal static byte[] Key(string code, byte[] salt) => Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(code), salt, Iterations, HashAlgorithmName.SHA256, 32);

    internal static byte[] Proof(byte[] key, byte[] challenge) => HMACSHA256.HashData(key, challenge);
}

/// <summary>Offers one file to one other device on the same network. Shows a code; the other device finds this one, proves it knows the code, and takes the file, encrypted with it.
/// Stops after one successful transfer, five wrong codes, or its lifetime. Platform-free.</summary>
public sealed class BeamSender : IDisposable
{
    private const int MaxWrongCodes = 5;
    private static readonly TimeSpan Handshake = TimeSpan.FromSeconds(10);

    private readonly BeamProtocol _protocol;
    private readonly byte[] _data;
    private readonly string _code;
    private readonly TimeSpan _lifetime;
    private readonly TcpListener _listener;
    private UdpClient? _discovery;

    /// <param name="listenOn">Any for a real beam; loopback in tests.</param>
    public BeamSender(BeamProtocol protocol, string filePath, string code, TimeSpan lifetime, IPAddress? listenOn = null, bool discoverable = true)
    {
        _protocol = protocol;
        if (new FileInfo(filePath).Length > protocol.MaxBytes)
            throw new ArgumentOutOfRangeException(nameof(filePath), "The file is larger than the protocol allows.");

        _data = File.ReadAllBytes(filePath);
        _code = code;
        _lifetime = lifetime;
        _listener = new TcpListener(listenOn ?? IPAddress.Any, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        if (discoverable)
            _discovery = OpenDiscovery();
    }

    public int Port { get; }

    /// <summary>The code the other device must type.</summary>
    public string Code => _code;

    /// <summary>Raised when the other device has proven the code and the file is going over.</summary>
    public event Action? Sending;

    public async Task<BeamOutcome> RunAsync(CancellationToken cancellationToken)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        lifetime.CancelAfter(_lifetime);
        var wrong = 0;
        var answering = _discovery is null ? Task.CompletedTask : AnswerAsync(_discovery, lifetime.Token);
        try
        {
            while (true)
            {
                using var client = await _listener.AcceptTcpClientAsync(lifetime.Token).ConfigureAwait(false);
                switch (await ServeAsync(client, lifetime.Token).ConfigureAwait(false))
                {
                    case Served.Sent:
                        return BeamOutcome.Sent;
                    case Served.WrongCode when ++wrong >= MaxWrongCodes:
                        return BeamOutcome.TooManyAttempts;
                }
            }
        }
        catch (OperationCanceledException)
        {
            return cancellationToken.IsCancellationRequested ? BeamOutcome.Cancelled : BeamOutcome.TimedOut;
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            // Disposed while waiting: the same as a cancel.
            return BeamOutcome.Cancelled;
        }
        finally
        {
            await lifetime.CancelAsync().ConfigureAwait(false);
            Dispose();
            await answering.ConfigureAwait(false);
        }
    }

    public void Dispose()
    {
        _listener.Stop();
        _discovery?.Dispose();
        _discovery = null;
    }

    private enum Served
    {
        Failed,
        WrongCode,
        Sent,
    }

    private async Task<Served> ServeAsync(TcpClient client, CancellationToken lifetime)
    {
        // A device that connects and stalls must not hold the beam: the handshake has its own short limit.
        using var handshake = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        handshake.CancelAfter(Handshake);
        try
        {
            var stream = client.GetStream();
            var salt = RandomNumberGenerator.GetBytes(16);
            var challenge = RandomNumberGenerator.GetBytes(16);
            await stream.WriteAsync(_protocol.Magic, handshake.Token).ConfigureAwait(false);
            await stream.WriteAsync(salt, handshake.Token).ConfigureAwait(false);
            await stream.WriteAsync(challenge, handshake.Token).ConfigureAwait(false);

            var proof = new byte[32];
            await stream.ReadExactlyAsync(proof, handshake.Token).ConfigureAwait(false);
            var key = BeamProtocol.Key(_code, salt);
            if (!CryptographicOperations.FixedTimeEquals(proof, BeamProtocol.Proof(key, challenge)))
            {
                await stream.WriteAsync(new byte[] { 0 }, handshake.Token).ConfigureAwait(false);
                return Served.WrongCode;
            }

            Sending?.Invoke();
            var nonce = RandomNumberGenerator.GetBytes(12);
            var tag = new byte[16];
            var cipher = new byte[_data.Length];
            using (var aes = new AesGcm(key, tag.Length))
                aes.Encrypt(nonce, _data, cipher, tag);

            var length = BitConverter.GetBytes((long)cipher.Length);
            await stream.WriteAsync(new byte[] { 1 }, lifetime).ConfigureAwait(false);
            await stream.WriteAsync(nonce, lifetime).ConfigureAwait(false);
            await stream.WriteAsync(tag, lifetime).ConfigureAwait(false);
            await stream.WriteAsync(length, lifetime).ConfigureAwait(false);
            await stream.WriteAsync(cipher, lifetime).ConfigureAwait(false);
            await stream.FlushAsync(lifetime).ConfigureAwait(false);

            // The receiver closes once it has read everything: wait for that, so the data is not cut off by this side closing first.
            await WaitForCloseAsync(stream, lifetime).ConfigureAwait(false);
            return Served.Sent;
        }
        catch (OperationCanceledException) when (!lifetime.IsCancellationRequested)
        {
            return Served.Failed;
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or EndOfStreamException)
        {
            return Served.Failed;
        }
    }

    private static async Task WaitForCloseAsync(NetworkStream stream, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            await stream.ReadAsync(new byte[1], limit.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException)
        {
            // The file is out; how the other side closes does not matter.
        }
    }

    // The discovery answer carries only the port: the asker sees this device's address on the packet.
    private UdpClient? OpenDiscovery()
    {
        try
        {
            var udp = new UdpClient(AddressFamily.InterNetwork);
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, _protocol.DiscoveryPort));
            return udp;
        }
        catch (SocketException)
        {
            // No discovery (the port is taken, or the network forbids it): the address shown on screen still works.
            return null;
        }
    }

    private async Task AnswerAsync(UdpClient udp, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                var received = await udp.ReceiveAsync(token).ConfigureAwait(false);
                if (received.Buffer.AsSpan().SequenceEqual(_protocol.Ask))
                    await udp.SendAsync(Encoding.ASCII.GetBytes(_protocol.AnswerPrefix + Port), received.RemoteEndPoint, token).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException)
        {
            // Stopped, or the network went away: the beam itself carries on.
        }
    }
}

/// <summary>Finds beams of one app on the network and takes a file from one. Platform-free.</summary>
public static class BeamReceiver
{
    // A sender that goes quiet this long mid-transfer ends the receive.
    private static readonly TimeSpan StallLimit = TimeSpan.FromSeconds(30);

    /// <summary>This device's address on the local network; null when there is none (offline). Opens no connection: a UDP "connect" only picks the route.</summary>
    public static IPAddress? LocalAddress()
    {
        try
        {
            using var probe = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            probe.Connect(IPAddress.Parse("192.0.2.1"), 9);
            return (probe.LocalEndPoint as IPEndPoint)?.Address is { } address && !IPAddress.IsLoopback(address) ? address : null;
        }
        catch (SocketException)
        {
            return null;
        }
    }

    /// <summary>Asks the network who is beaming and collects the answers for <paramref name="wait"/>.</summary>
    public static async Task<IReadOnlyList<IPEndPoint>> FindAsync(BeamProtocol protocol, TimeSpan wait, CancellationToken cancellationToken)
    {
        var found = new List<IPEndPoint>();
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0)) { EnableBroadcast = true };
        var targets = new List<IPAddress> { IPAddress.Broadcast };
        if (LocalAddress()?.GetAddressBytes() is { } bytes)
            targets.Add(new IPAddress([bytes[0], bytes[1], bytes[2], 255]));

        var sent = false;
        foreach (var target in targets)
        {
            try
            {
                await udp.SendAsync(protocol.Ask, new IPEndPoint(target, protocol.DiscoveryPort), cancellationToken).ConfigureAwait(false);
                sent = true;
            }
            catch (SocketException)
            {
                // Some networks refuse the limited broadcast; the subnet one may still work.
            }
        }

        if (!sent)
            return found;

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(wait);
        try
        {
            while (true)
            {
                var received = await udp.ReceiveAsync(limit.Token).ConfigureAwait(false);
                var text = Encoding.ASCII.GetString(received.Buffer);
                if (text.StartsWith(protocol.AnswerPrefix, StringComparison.Ordinal) && int.TryParse(text.AsSpan(protocol.AnswerPrefix.Length), out var port) && port is > 0 and < 65536)
                {
                    var endpoint = new IPEndPoint(received.RemoteEndPoint.Address, port);
                    if (!found.Contains(endpoint))
                        found.Add(endpoint);
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return found;
        }
        catch (SocketException)
        {
            return found;
        }
    }

    /// <summary>Takes the file from the beam at <paramref name="sender"/> into <paramref name="destination"/>. Throws <see cref="BeamException"/>; the destination is only written when the data is whole and authentic.</summary>
    public static async Task ReceiveAsync(BeamProtocol protocol, IPEndPoint sender, string code, string destination, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        using var client = new TcpClient();
        try
        {
            using var connect = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            connect.CancelAfter(TimeSpan.FromSeconds(8));
            await client.ConnectAsync(sender, connect.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new BeamException(BeamFailure.Unreachable, ex);
        }

        using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = stall.Token;
        try
        {
            var stream = client.GetStream();
            var magic = protocol.Magic;
            var header = new byte[magic.Length + 32];
            stall.CancelAfter(StallLimit);
            await stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
            if (!header.AsSpan(0, magic.Length).SequenceEqual(magic))
                throw new BeamException(BeamFailure.Damaged);

            var salt = header.AsMemory(magic.Length, 16).ToArray();
            var challenge = header.AsMemory(magic.Length + 16, 16).ToArray();
            var key = await Task.Run(() => BeamProtocol.Key(code, salt), token).ConfigureAwait(false);
            await stream.WriteAsync(BeamProtocol.Proof(key, challenge), token).ConfigureAwait(false);

            var status = new byte[1];
            stall.CancelAfter(StallLimit);
            await stream.ReadExactlyAsync(status, token).ConfigureAwait(false);
            if (status[0] != 1)
                throw new BeamException(BeamFailure.WrongCode);

            var meta = new byte[12 + 16 + 8];
            stall.CancelAfter(StallLimit);
            await stream.ReadExactlyAsync(meta, token).ConfigureAwait(false);
            var length = BitConverter.ToInt64(meta, 28);
            if (length <= 0 || length > protocol.MaxBytes)
                throw new BeamException(BeamFailure.Damaged);

            var cipher = new byte[length];
            var done = 0;
            while (done < cipher.Length)
            {
                stall.CancelAfter(StallLimit);
                var read = await stream.ReadAsync(cipher.AsMemory(done, Math.Min(81920, cipher.Length - done)), token).ConfigureAwait(false);
                if (read == 0)
                    throw new BeamException(BeamFailure.Damaged);

                done += read;
                progress?.Report(done / (double)cipher.Length);
            }

            try
            {
                // In place: the whole file is held once, not twice.
                using var aes = new AesGcm(key, 16);
                aes.Decrypt(meta.AsSpan(0, 12), cipher, meta.AsSpan(12, 16), cipher);
            }
            catch (CryptographicException ex)
            {
                throw new BeamException(BeamFailure.Damaged, ex);
            }

            var partial = destination + ".part";
            await File.WriteAllBytesAsync(partial, cipher, token).ConfigureAwait(false);
            File.Move(partial, destination, true);
        }
        catch (Exception ex) when (ex is IOException or SocketException or EndOfStreamException or OutOfMemoryException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new BeamException(BeamFailure.Damaged, ex);
        }
    }
}

/// <summary>The address and code of a beam as one link, for the QR code: scanning it fills in what the other phone would otherwise type.</summary>
public static class BeamLink
{
    public static string Format(BeamProtocol protocol, IPAddress address, int port, string code) => $"{protocol.LinkScheme}://{address}:{port}/?c={code}";

    /// <summary>False for anything that is not a well-formed link of this app's beams, so a stray QR code is ignored.</summary>
    public static bool TryParse(BeamProtocol protocol, string? text, out IPEndPoint endpoint, out string code)
    {
        endpoint = new IPEndPoint(IPAddress.None, 0);
        code = string.Empty;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != protocol.LinkScheme || !IPAddress.TryParse(uri.Host, out var address) || uri.Port is <= 0 or > 65535)
            return false;

        const string key = "c=";
        var query = uri.Query.TrimStart('?');
        if (!query.StartsWith(key, StringComparison.Ordinal))
            return false;

        var digits = query[key.Length..];
        if (digits.Length != protocol.CodeLength || !digits.All(char.IsAsciiDigit))
            return false;

        endpoint = new IPEndPoint(address, uri.Port);
        code = digits;
        return true;
    }
}
