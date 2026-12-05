using System.Diagnostics;
using System.Text;

namespace MyToolkit.Logging;

/// <summary>A breadcrumb trail of the last UI and navigation steps, appended to a file the moment they happen (flushed to the operating system, so it survives a native crash), so a crash dump that has no managed stack still says what the app was doing. The file is cut back to its newest lines once it passes a size cap.</summary>
/// <remarks>Platform-free. Off until <see cref="Open"/> is called and <see cref="Enabled"/> is true (<c>UseMyToolkit</c> opens <see cref="Default"/> in the log folder unless <c>options.CrashTrail</c> is false; <c>{APPNAME}_TRAIL=0</c> keeps it disabled). Never throws.</remarks>
public sealed class CrashTrail
{
    private const long MaxBytes = 100 * 1024;
    private const int KeepLines = 200;
    private const int CheckEvery = 50;

    private readonly object _gate = new();
    private readonly long _started = Stopwatch.GetTimestamp();
    private string? _path;
    private StreamWriter? _writer;
    private int _sinceCheck;

    /// <summary>The trail of this process.</summary>
    public static CrashTrail Default { get; } = new();

    /// <summary>Marks are dropped while false.</summary>
    public bool Enabled { get; set; }

    public string? Path => _path;

    /// <summary>The newest lines the file already held when it was opened: the end of the previous session, for a crash report.</summary>
    public IReadOnlyList<string> PreviousTail { get; private set; } = [];

    /// <summary>Starts a new trail at <paramref name="path"/>. What the previous session wrote is moved to <c>crash-trail.prev.log</c> first (and read into <see cref="PreviousTail"/>), so a crash report can still show it.</summary>
    public void Open(string path)
    {
        lock (_gate)
        {
            try
            {
                _path = path;
                var folder = System.IO.Path.GetDirectoryName(path)!;
                Directory.CreateDirectory(folder);
                var previous = System.IO.Path.Combine(folder, "crash-trail.prev.log");
                if (File.Exists(path))
                    File.Move(path, previous, overwrite: true);

                PreviousTail = Tail(previous, 60);
                Reopen();
                WriteLine("trail", "session start");
            }
            catch (Exception)
            {
                _writer = null;
            }
        }
    }

    /// <summary>One step: <c>{ms since start} t{thread} {area} {message}</c>.</summary>
    public void Mark(string area, string message)
    {
        if (!Enabled || _writer is null)
            return;

        lock (_gate)
            WriteLine(area, message);
    }

    /// <summary>The last <paramref name="count"/> lines of a text file, oldest first; empty when it cannot be read.</summary>
    public static IReadOnlyList<string> Tail(string path, int count)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var queue = new Queue<string>(count + 1);
            while (reader.ReadLine() is { } line)
            {
                queue.Enqueue(line);
                if (queue.Count > count)
                    queue.Dequeue();
            }

            return queue.ToList();
        }
        catch (Exception)
        {
            return [];
        }
    }

    private void WriteLine(string area, string message)
    {
        try
        {
            var ms = (long)Stopwatch.GetElapsedTime(_started).TotalMilliseconds;
            _writer!.WriteLine($"{ms} t{Environment.CurrentManagedThreadId} {area} {message}");
            if (++_sinceCheck >= CheckEvery)
            {
                _sinceCheck = 0;
                Rotate();
            }
        }
        catch (Exception)
        {
            // A trail that cannot write is not worth a failure.
        }
    }

    // Past the cap only the newest lines stay.
    private void Rotate()
    {
        if (_path is null || new FileInfo(_path).Length <= MaxBytes)
            return;

        _writer?.Dispose();
        var keep = Tail(_path, KeepLines);
        File.WriteAllLines(_path, keep);
        Reopen();
    }

    private void Reopen()
    {
        var stream = new FileStream(_path!, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);

        // Every line goes to the operating system at once: nothing is lost when the process dies.
        _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
    }
}
