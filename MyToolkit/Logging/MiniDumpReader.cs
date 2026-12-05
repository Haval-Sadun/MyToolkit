using System.Text;

namespace MyToolkit.Logging;

/// <summary>What a minidump says about the crash: the exception, the faulting thread, and the native frames (as <c>module+0xoffset</c>), newest first.</summary>
public sealed record MiniDumpSummary(uint ExceptionCode, ulong ExceptionAddress, uint ThreadId, IReadOnlyList<string> Frames);

/// <summary>Reads the crash out of a Windows x64 minidump (the file Windows Error Reporting writes for a native crash) without a debugger or symbols: the exception record, the faulting thread's stack, and the modules loaded. The frames are the return addresses found on the stack, so a few can be stale values; each is a module and an offset a symbol server can name.</summary>
/// <remarks>Platform-free. Reads only the parts it needs, so a large dump costs a few kilobytes. Never throws.</remarks>
public static class MiniDumpReader
{
    private const uint Signature = 0x504D444D;
    private const uint ThreadListStream = 3;
    private const uint ModuleListStream = 4;
    private const uint ExceptionStream = 6;
    private const int ContextRspOffset = 0x98;
    private const int ContextRipOffset = 0xF8;
    private const int ContextSize = 0x100;
    private const int MaxStackBytes = 256 * 1024;
    private const int MaxFrames = 80;

    /// <summary>The summary of the dump at <paramref name="path"/>, or null when it cannot be read (missing, still being written, not a minidump).</summary>
    public static MiniDumpSummary? TryRead(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Read(stream);
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static MiniDumpSummary? Read(Stream stream)
    {
        try
        {
            using var reader = new BinaryReader(stream, Encoding.Unicode, leaveOpen: true);
            if (stream.Length < 32 || reader.ReadUInt32() != Signature)
                return null;

            reader.ReadUInt32();
            var streamCount = reader.ReadUInt32();
            var directory = reader.ReadUInt32();
            var streams = new Dictionary<uint, uint>();
            for (var i = 0u; i < streamCount && i < 64; i++)
            {
                stream.Position = directory + i * 12;
                var type = reader.ReadUInt32();
                reader.ReadUInt32();
                streams[type] = reader.ReadUInt32();
            }

            if (!streams.TryGetValue(ExceptionStream, out var exceptionRva))
                return null;

            stream.Position = exceptionRva;
            var threadId = reader.ReadUInt32();
            reader.ReadUInt32();
            var code = reader.ReadUInt32();
            stream.Position = exceptionRva + 8 + 16;
            var address = reader.ReadUInt64();
            stream.Position = exceptionRva + 8 + 152;
            var contextSize = reader.ReadUInt32();
            var contextRva = reader.ReadUInt32();

            var modules = streams.TryGetValue(ModuleListStream, out var moduleRva) ? ReadModules(stream, reader, moduleRva) : [];
            var (rip, rsp) = contextSize >= ContextSize ? ReadRegisters(stream, reader, contextRva) : (address, 0UL);
            var frames = new List<string>();
            AddFrame(frames, Describe(modules, rip == 0 ? address : rip));
            if (rsp != 0 && streams.TryGetValue(ThreadListStream, out var threadRva))
                ScanStack(stream, reader, threadRva, threadId, rsp, modules, frames);

            return new MiniDumpSummary(code, address, threadId, frames);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static List<(ulong Base, ulong End, string Name)> ReadModules(Stream stream, BinaryReader reader, uint rva)
    {
        stream.Position = rva;
        var count = Math.Min(reader.ReadUInt32(), 2048u);
        var modules = new List<(ulong, ulong, string)>();
        for (var i = 0u; i < count; i++)
        {
            stream.Position = rva + 4 + i * 108;
            var imageBase = reader.ReadUInt64();
            var size = reader.ReadUInt32();
            reader.ReadUInt32();
            reader.ReadUInt32();
            var nameRva = reader.ReadUInt32();
            stream.Position = nameRva;
            var nameBytes = reader.ReadUInt32();
            var name = Encoding.Unicode.GetString(reader.ReadBytes((int)Math.Min(nameBytes, 1024u)));
            modules.Add((imageBase, imageBase + size, name[(name.LastIndexOfAny(['\\', '/']) + 1)..]));
        }

        modules.Sort((a, b) => a.Item1.CompareTo(b.Item1));
        return modules;
    }

    private static (ulong Rip, ulong Rsp) ReadRegisters(Stream stream, BinaryReader reader, uint contextRva)
    {
        stream.Position = contextRva + ContextRspOffset;
        var rsp = reader.ReadUInt64();
        stream.Position = contextRva + ContextRipOffset;
        return (reader.ReadUInt64(), rsp);
    }

    // The words on the faulting thread's stack that point into a module: the return addresses, with some stale values mixed in.
    private static void ScanStack(Stream stream, BinaryReader reader, uint threadRva, uint threadId, ulong rsp, List<(ulong Base, ulong End, string Name)> modules, List<string> frames)
    {
        stream.Position = threadRva;
        var count = Math.Min(reader.ReadUInt32(), 4096u);
        for (var i = 0u; i < count; i++)
        {
            stream.Position = threadRva + 4 + i * 48;
            if (reader.ReadUInt32() != threadId)
                continue;

            stream.Position = threadRva + 4 + i * 48 + 24;
            var start = reader.ReadUInt64();
            var size = reader.ReadUInt32();
            var memoryRva = reader.ReadUInt32();
            if (rsp < start || rsp >= start + size)
                return;

            var skip = rsp - start;
            var length = (int)Math.Min(Math.Min(size - skip, (ulong)MaxStackBytes), (ulong)int.MaxValue);
            stream.Position = memoryRva + (long)skip;
            var bytes = reader.ReadBytes(length);
            for (var offset = 0; offset + 8 <= bytes.Length && frames.Count < MaxFrames; offset += 8)
                AddFrame(frames, Describe(modules, BitConverter.ToUInt64(bytes, offset)));

            return;
        }
    }

    private static void AddFrame(List<string> frames, string? frame)
    {
        if (frame is not null && (frames.Count == 0 || frames[^1] != frame))
            frames.Add(frame);
    }

    private static string? Describe(List<(ulong Base, ulong End, string Name)> modules, ulong address)
    {
        foreach (var (start, end, name) in modules)
        {
            if (address >= start && address < end)
                return $"{name}+0x{address - start:X}";
        }

        return null;
    }
}
