using Avalonia.Controls;
using Avalonia.Threading;
using Ked.Workspace;

namespace St.App;

public partial class MainWindow
{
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
        _ = wire.Serve(["hello", "focus"], async call =>
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (stop.IsCancellationRequested || !IsVisible || !IsEnabled || Environment.TickCount64 >= call.Deadline ||
                    !wire.Matches(WorkspaceStory())) return "rejected";
                if (call.Command == "focus")
                {
                    if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                    Activate();
                }
                return "completed";
            }), stop.Token);
    }
}
