namespace Zhibei.Desktop;

sealed class CatalogRecovery(CoverConnection connection, SemaphoreSlim refreshGate, CancellationToken lifetime,
    Func<Task> refresh)
{
    bool pending;

    public void Succeeded() => pending = false;

    public void Failed(bool onlineAtStart, int disconnectsAtStart)
    {
        if (lifetime.IsCancellationRequested || onlineAtStart && connection.Disconnects == disconnectsAtStart) return;
        pending = true;
        // The network may recover before the outstanding request reports its failure.
        if (connection.Online) _ = Retry();
    }

    public async Task Retry()
    {
        await refreshGate.WaitAsync();
        try
        {
            if (!pending || !connection.Online || lifetime.IsCancellationRequested) return;
            pending = false;
            await refresh();
        }
        finally { refreshGate.Release(); }
    }
}
