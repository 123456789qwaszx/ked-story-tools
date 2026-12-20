using Avalonia.Controls;
using Avalonia.Threading;
using Ked.Workspace;

namespace St.App;

public partial class MainWindow
{
    private string? _workspaceLease;
    private async void ExpireLease(string key)
    {
        await Task.Delay(TimeSpan.FromSeconds(55));
        if (_workspaceLease == key && IsVisible) ReleaseLease(true);
    }

    private void ReleaseLease(bool refresh)
    {
        _workspaceLease = null;
        IsEnabled = true;
        if (refresh)
        {
            try { RefreshFromDisk(); }
            catch (Exception) { _status.Text = "원본을 확인한 뒤 다시 열어 주세요."; }
        }
    }

    private string? WorkspaceStory()
    {
        if (_session?.Root is not { } root) return null;
        return Path.GetFileName(root) == "staging" ? Path.GetDirectoryName(root) : root;
    }

    internal void ConnectWorkspace(string? session, string? path)
    {
        if (session == null || string.IsNullOrWhiteSpace(path)) return;
        var wire = new WorkspaceWire(session, "stager", path);
        var stop = new CancellationTokenSource();
        Closed += (_, _) => stop.Cancel();
        _ = wire.Serve(["hello", "focus", "pause", "refresh", "resume"], async call =>
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (stop.IsCancellationRequested || !IsVisible || Environment.TickCount64 >= call.Deadline ||
                    !wire.Matches(WorkspaceStory())) return "rejected";
                if (call.Command is "refresh" or "resume")
                {
                    if (_workspaceLease == null || call.Value != _workspaceLease) return "rejected";
                    ReleaseLease(call.Command == "refresh");
                    return "completed";
                }
                if (!IsEnabled || _workspaceLease != null) return "rejected";
                if (call.Command == "pause")
                {
                    if (!Guid.TryParseExact(call.Value,"N",out _) ||
                        FocusManager?.GetFocusedElement() is TextBox || OwnedWindows.Any(w => w.IsVisible))
                        return "rejected";
                    _workspaceLease = call.Value;
                    IsEnabled = false;
                    ExpireLease(call.Value!);
                }
                if (call.Command == "focus")
                {
                    if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                    Activate();
                }
                return "completed";
            }), stop.Token);
    }
}
