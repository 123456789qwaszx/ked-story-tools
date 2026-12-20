using Avalonia.Controls;
using Avalonia.Threading;
using St.Authoring.Composing;
using St.Authoring.Playing;

namespace St.App;

public partial class MainWindow
{
    private readonly TextBlock _liveNote = new() { FontSize = 11, IsVisible = false };
    private readonly Button _liveButton = new()
    {
        Content = "실시간 연결", Classes = { "small" }, Margin = new Avalonia.Thickness(4, 0, 0, 0),
    };
    private LivePreviewClient? _live;
    private bool _liveReady;
    private (string Line, long AtUs, int Revision)? _sentPreview;

    internal Button LivePreviewButton => _liveButton;

    private void RefreshLiveButton()
    {
        _liveButton.Content = _live is null ? "실시간 연결" : _liveReady ? "연결 해제" : "연결 중…";
        _liveButton.IsEnabled = _live != null || (PlayEnabled && ShownTimeline?.Line.LineId is not null);
        _liveNote.IsVisible = _liveButton.IsEnabled;
        _liveNote.Text = _live == null ? "연결 시 현재 게임 재생 종료 · 무음 미리보기 · 진행 미저장" : "실시간 미리보기 · 무음 · 게임 진행 미저장";
        ToolTip.SetTip(_liveButton, _live != null ? "실시간 미리 보기를 끝냅니다. 연결 중에도 취소할 수 있습니다."
            : !PlayEnabled ? PlayTipOutside
            : ShownTimeline?.Line.LineId is null ? "줄 ID(#line:)가 있는 줄을 고르세요."
            : "Player에서 현재 재생을 끝내고 저장 없이 미리 봅니다. 눈금을 끌거나 타이밍 재생을 누르세요. 소리는 나지 않습니다.");
    }

    private void ToggleLivePreview()
    {
        if (_live != null)
        {
            DisconnectLivePreview();
            _status.Text = "Player 연결을 해제했습니다.";
            return;
        }

        if (_session is null || ProjectFolder.Find(_session.Root) is not { } project)
        {
            return;
        }

        RefreshFromDisk();
        if (ShownTimeline?.Line.LineId is null || _session.ComposeProblem != null)
        {
            _status.Text = "줄 ID와 대본 합치기 결과를 확인한 뒤 다시 연결해 주세요.";
            return;
        }

        PlayResult result = _player.PreparePreview(_session.Root);
        if (!result.Ok && result.Outcome != PlayOutcome.Starting)
        {
            _status.Text = result.Message;
            return;
        }

        LivePreviewClient client = new();
        _live = client;
        client.Ready += () => Dispatcher.UIThread.Post(() =>
        {
            if (_live != client)
            {
                return;
            }

            _liveReady = true;
            RefreshLiveButton();
            _status.Text = "Player 연결됨 · 눈금을 끌어 미리 보세요.";
        });
        client.Replied += reply => Dispatcher.UIThread.Post(() => ShowPreviewReply(client, reply));
        RefreshLiveButton();
        ShowPlayhead(TimelinePlayhead ?? 0);
        _status.Text = "Player에 연결 중…";
        TimeSpan wait = TimeSpan.FromSeconds(result.Outcome == PlayOutcome.Requested ? 3 : 20);
        _ = Task.Run(() => RunLivePreviewAsync(client, project, wait));
    }

    private async Task RunLivePreviewAsync(LivePreviewClient client, string project, TimeSpan wait)
    {
        try
        {
            await client.RunAsync(project, wait);
        }
        catch (Exception error)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (client == _live)
                {
                    DisconnectLivePreview();
                    _status.Text = $"Player 연결 종료 · {error.Message}";
                }
            });
        }
    }

    private void DisconnectLivePreview()
    {
        _live?.Dispose();
        _live = null;
        _liveReady = false;
        _sentPreview = null;
        RefreshLiveButton();
    }

    private void SendLivePlayhead()
    {
        if (_live is null)
        {
            return;
        }

        if (_session?.ComposeProblem != null || ShownTimeline?.Line.LineId is not { } line || TimelinePlayhead is not { } seconds)
        {
            if (_sentPreview != null)
            {
                _live.Cancel(EditRevision);
                _sentPreview = null;
            }

            return;
        }

        // 화면에 쓰는 상대 눈금과 달리 앞 앵커가 시작된 순간부터 센다.
        long us = (long)Math.Round(seconds * 1_000_000d, MidpointRounding.AwayFromZero);
        if (_sentPreview != (line, us, EditRevision))
        {
            _sentPreview = (line, us, EditRevision);
            _live.Seek(line, us, EditRevision);
        }
    }

    private void ShowPreviewReply(LivePreviewClient client, PreviewReply reply)
    {
        if (_live != client || reply.Id != client.Latest || reply.Revision != EditRevision)
        {
            return;
        }

        if (reply.Error is { } error)
        {
            _sentPreview = null;
            _status.Text = $"Player 미리 보기 실패 · {error}";
        }
        else if (reply.Line is null)
        {
            if (_session?.ComposeProblem is null)
            {
                _status.Text = "Player 연결됨 · 눈금을 끌어 미리 보세요.";
            }
        }
        else if (ShownTimeline is { } timeline && timeline.Line.LineId == reply.Line)
        {
            string label = reply.Partial ? "Player 일부 반영 · 생략된 명령 있음" : "Player 반영";
            _status.Text = $"{label} · {reply.Line} · {timeline.DisplayTime(reply.AtUs / 1_000_000f)}";
        }
    }
}
