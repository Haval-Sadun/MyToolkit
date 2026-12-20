namespace MyToolkit.Services.Net;

/// <summary>MAUI <see cref="Connectivity"/> behind <see cref="INetworkStatus"/>; never throws.</summary>
public sealed class NetworkStatus : INetworkStatus, IDisposable
{
    private readonly AppLogger _logger;
    private int _loggedFailure;

    public NetworkStatus(AppLogger logger)
    {
        _logger = logger;
        try
        {
            Connectivity.Current.ConnectivityChanged += OnConnectivityChanged;
        }
        catch (Exception ex)
        {
            LogOnce(ex);
        }
    }

    // The network changed: a "host not found" or a QUIC session from the old one says nothing about the new one.
    private static void OnConnectivityChanged(object? sender, ConnectivityChangedEventArgs e)
    {
        HappyEyeballsConnector.ForgetUnresolvable();
#if ANDROID
        Platforms.Android.CronetHttpHandler.ResetAll("network_changed");
#endif
    }

    public void Dispose()
    {
        try
        {
            Connectivity.Current.ConnectivityChanged -= OnConnectivityChanged;
        }
        catch (Exception)
        {
            // Platform without connectivity: nothing was subscribed.
        }
    }

    public bool IsOnline
    {
        get
        {
            try
            {
                return Connectivity.Current.NetworkAccess is not (NetworkAccess.None or NetworkAccess.Local);
            }
            catch (Exception ex)
            {
                LogOnce(ex);
                return true;
            }
        }
    }

    public bool IsUnmetered
    {
        get
        {
            try
            {
                return Connectivity.Current.ConnectionProfiles.Any(profile => profile is ConnectionProfile.WiFi or ConnectionProfile.Ethernet);
            }
            catch (Exception ex)
            {
                LogOnce(ex);
                return false;
            }
        }
    }

    // Once per launch: a platform that can't report connectivity would otherwise log on every check.
    private void LogOnce(Exception ex)
    {
        if (Interlocked.Exchange(ref _loggedFailure, 1) == 0)
            _logger.LogException(ex, "network status unavailable");
    }
}
