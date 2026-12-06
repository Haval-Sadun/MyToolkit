namespace MyToolkit.Backup;

/// <summary>A backup file another app handed to this one (tapped in a messenger or file manager). The platform half puts the file on this device and offers it here; the app picks it up once it can show a screen, even when it was started by the tap. Platform-free.</summary>
public static class IncomingBackup
{
    private static readonly object Gate = new();
    private static string? _pending;
    private static Func<string, Task>? _handler;

    /// <summary>Offers a file already copied to this device. Held until a handler is attached; a newer file replaces an older one still waiting.</summary>
    public static void Offer(string localZip)
    {
        Func<string, Task>? handler;
        lock (Gate)
        {
            handler = _handler;
            if (handler is null)
                _pending = localZip;
        }

        if (handler is not null)
            _ = handler(localZip);
    }

    /// <summary>Sets who deals with offered files and hands over one that arrived before. The handler must not throw.</summary>
    public static void Attach(Func<string, Task> handler)
    {
        string? waiting;
        lock (Gate)
        {
            _handler = handler;
            waiting = _pending;
            _pending = null;
        }

        if (waiting is not null)
            _ = handler(waiting);
    }
}
