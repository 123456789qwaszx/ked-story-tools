using Avalonia.Controls;
using Avalonia.Threading;
using Ked.Workspace;
using St.Authoring.Composing;

namespace St.App;

public partial class MainWindow
{
    private string? _workspaceLease;
    private WorkspaceWire? _previewPort;
    private long _previewRevision;
    internal Task? PreviewRequest { get; private set; }

    private async Task SendPreview(WorkspaceWire port, string line)
    {
        var reply = await port.Send(port.Create("preview", line, ++_previewRevision, 5000));
        if (!IsVisible || !port.Matches(WorkspaceStory())) return;
        _status.Text = reply?.Result switch
        {
            "sent" => $"미리보기 요청 · {line}",
            "rejected" => "저장 중이거나 작업 중인 프로젝트가 다릅니다.",
            "unavailable" => "런처에서 연 Player가 준비되면 다시 시도하세요.",
            "failed" => "미리보기 보류 · 런처에서 합성 상태와 Player를 확인하세요.",
            _ => "미리보기 응답이 없습니다. 런처와 편집기의 연결을 확인하세요."
        };
    }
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
        return _session?.Root is { } root ? StoryLink.StoryOf(root) : null;
    }

    internal void ConnectWorkspace(string? session, string? path)
    {
        if (session == null || string.IsNullOrWhiteSpace(path)) return;
        var wire = new WorkspaceWire(session, "stager", path);
        _previewPort = new WorkspaceWire(session + "-play", "stagePreview", path);
        var stop = new CancellationTokenSource();
        Closed += (_, _) => stop.Cancel();
        _ = wire.Serve(["hello", "focus", "locate", "follow", "pause", "refresh", "resume"], async call =>
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (stop.IsCancellationRequested || !IsVisible || Environment.TickCount64 >= call.Deadline)
                    return "rejected";
                if (_startProjectStory != null && wire.Matches(_startProjectStory))
                    return "preparing";
                if (!wire.Matches(WorkspaceStory())) return "rejected";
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
                if (call.Command is "locate" or "follow")
                {
                    if (call.Revision <= 0 || call.Value is not { Length: > 0 } id) return "rejected";
                    if (HasDraft || _live != null || PreviewRequest is { IsCompleted: false } || _console?.IsActive == true ||
                        FocusManager?.GetFocusedElement() is TextBox || OwnedWindows.Any(w => w != _console && w.IsVisible) ||
                        (call.Command == "follow" && IsActive)) return "busy";
                    if (_session?.ComposeProblem != null || Library?.StoryLines.Count(p => p.Line.Id == id) != 1 ||
                        (SelectedLine?.Id != id && !SelectLine(id)) || SelectedLine?.Id != id) return "rejected";
                }
                if (call.Command is "focus" or "locate")
                {
                    if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                    Activate();
                }
                return "completed";
            }), stop.Token);
    }
}
