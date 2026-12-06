using Windows.Networking.Connectivity;

namespace Zhibei.Desktop;

sealed class CoverConnection : IDisposable
{
    readonly Action<Action> dispatch;
    bool disposed;

    public bool Online { get; private set; }
    public int Disconnects { get; private set; }
    public event Action? Reconnected;

    public CoverConnection(Action<Action> dispatch)
    {
        this.dispatch = dispatch;
        NetworkInformation.NetworkStatusChanged += OnNetworkChanged;
        Online = HasInternet();
    }

    static bool HasInternet() => NetworkInformation.GetInternetConnectionProfile()?.GetNetworkConnectivityLevel()
        == NetworkConnectivityLevel.InternetAccess;

    void OnNetworkChanged(object sender)
    {
        bool online = HasInternet();
        dispatch(() =>
        {
            if (disposed || Online == online) return;
            Online = online;
            if (online) Reconnected?.Invoke();
            else Disconnects++;
        });
    }

    public void Dispose()
    {
        disposed = true;
        NetworkInformation.NetworkStatusChanged -= OnNetworkChanged;
    }
}
