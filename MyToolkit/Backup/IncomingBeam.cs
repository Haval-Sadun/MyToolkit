namespace MyToolkit.Backup;

/// <summary>A beam link (<c>scheme://</c>) opened from outside the app (the phone's camera app scanned a beam's QR code). Held until the app can show a screen, like <see cref="IncomingBackup"/>. Platform-free.</summary>
public static class IncomingBeam
{
    private static readonly object Gate = new();
    private static string? _pending;
    private static Func<string, Task>? _handler;

    public static void Offer(string link)
    {
        Func<string, Task>? handler;
        lock (Gate)
        {
            handler = _handler;
            if (handler is null)
                _pending = link;
        }

        if (handler is not null)
            _ = handler(link);
    }

    /// <summary>Sets who deals with links and hands over one that arrived before. The handler must not throw.</summary>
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
