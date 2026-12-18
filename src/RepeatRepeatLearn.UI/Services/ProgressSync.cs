using CommunityToolkit.Mvvm.ComponentModel;
using RepeatRepeatLearn.Core.Progress;

namespace RepeatRepeatLearn.UI.Services;

/// <summary>
/// Keeps the signed-in learner's progress in their account, so it follows them between devices: a full sync when the app
/// starts, after signing in and after each exam, and changes are sent a few seconds after they happen. Offline, changes
/// wait on the device and go out with the next sync.
/// </summary>
public sealed partial class ProgressSync : ObservableObject
{
    /// <summary>How long to wait after a change before sending it (answers come in bursts).</summary>
    private static readonly TimeSpan SendDelay = TimeSpan.FromSeconds(4);

    private readonly ProgressStore _store;
    private readonly ProgressSyncClient _client;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private CancellationTokenSource? _pendingSend;

    public ProgressSync(ProgressStore store, AuthService auth)
    {
        _store = store;
        _client = new ProgressSyncClient(new HttpClient { Timeout = TimeSpan.FromSeconds(30) },
            new Uri(SupabaseConfig.Url.TrimEnd('/') + "/"), SupabaseConfig.PublishableKey, auth.GetSyncAccountAsync);
        store.ChangedHere += SendSoon;
    }

    /// <summary>For the Account page, e.g. "Synced at 14:05".</summary>
    [ObservableProperty]
    public partial string Status { get; set; } = "Not synced yet.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    public partial bool IsSyncing { get; set; }

    public bool IsIdle => !IsSyncing;

    /// <summary>Sends what changed here and, with <paramref name="pull"/>, takes in what changed on other devices.</summary>
    public async Task SyncAsync(bool pull = true)
    {
        if (_store.AccountId is null)
        {
            Status = "Not signed in: progress stays on this device.";
            return;
        }

        await _gate.WaitAsync();
        IsSyncing = true;
        var book = _store.Book;
        try
        {
            var result = await _client.SyncAsync(book, pull);
            if (!ReferenceEquals(book, _store.Book))
                return; // someone else signed in meanwhile
            _store.SaveSynced();
            Status = result is null ? "Not signed in: progress stays on this device." : $"Synced at {DateTime.Now:HH:mm}.";
        }
        catch (Exception ex)
        {
            // Syncing must never stop studying: whatever went wrong (offline, the server, an odd answer) is shown and
            // the changes wait for the next sync.
            if (ReferenceEquals(book, _store.Book))
                _store.SaveSynced(); // what did go out is no longer pending
            Status = $"Not synced: {(ex is SyncException ? ex.Message : $"something went wrong ({ex.GetType().Name}).")}";
        }
        finally
        {
            IsSyncing = false;
            _gate.Release();
        }
    }

    /// <summary>A change was made here: send it in a moment (one request for a burst of answers).</summary>
    private async void SendSoon()
    {
        if (_store.AccountId is null)
            return;
        _pendingSend?.Cancel();
        var cancel = _pendingSend = new CancellationTokenSource();
        try
        {
            await Task.Delay(SendDelay, cancel.Token);
        }
        catch (TaskCanceledException)
        {
            return;
        }
        await SyncAsync(pull: false);
    }
}
