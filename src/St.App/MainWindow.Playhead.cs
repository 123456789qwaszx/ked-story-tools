using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;
using St.App.Views;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// 바늘(docs/PLAN.md §2.22 R3 · R4) — 타임라인의 눈금을 끌면 바늘이 따르고, 대본의 고른 줄은 그때까지 쳐진 글자만 밝다.
/// 「▶」(타이밍 재생)은 바늘을 줄의 끝까지 흘린다 — 툴 안의 미리 보기다. Unity로 보내는 재생(「▶ 재생」 · F6)과 다르다.
/// 바늘은 파일에 쓰지 않는다. 줄을 바꾸면 걷힌다 — 고쳐 다시 읽을 때는 남는다.
/// </summary>
public partial class MainWindow
{
    private readonly Button _timingPlay = new() { Content = "▶", Classes = { "small" }, Margin = new Avalonia.Thickness(4, 0, 0, 0) };
    private readonly DispatcherTimer _playTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };

    // 대본의 고른 줄의 본문(글자 칸은 MainWindow.Beats) — 바늘의 때까지 밝히고 나머지는 흐리게. 바늘이 없으면 null.
    private string _bodyString = string.Empty;
    private int? _revealed;

    private float _playFrom;
    private TimeSpan _playStartedAt;

    /// <summary>재생의 시계 — 시험이 바꿔 끼운다.</summary>
    internal Func<TimeSpan> PlaybackClock { get; set; } = () => TimeSpan.FromSeconds(Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);

    /// <summary>바늘의 시각(초). 없으면 null.</summary>
    internal float? TimelinePlayhead => _timeline.Playhead;

    /// <summary>타이밍 재생 중인가.</summary>
    internal bool TimelinePlaying => _playTimer.IsEnabled;

    /// <summary>타임라인 머리의 글(바늘 · 줄의 길이).</summary>
    internal string TimelineCaption => _timelineCaption.Text ?? string.Empty;

    /// <summary>타이밍 재생 단추 — 시험이 누른다.</summary>
    internal Button TimelinePlayButton => _timingPlay;

    /// <summary>고른 줄의 본문이 바늘의 때에 어떻게 보이는가 — 밝은 앞과 흐린 뒤. 바늘이 없으면 (본문 전체, 빈 글).</summary>
    internal (string Lit, string Dim) BodyReveal
        => _revealed is { } visible ? (_bodyString[..visible], _bodyString[visible..]) : (_bodyString, string.Empty);

    private void BuildPlayhead()
    {
        _timeline.Scrubbed += seconds =>
        {
            StopTimelinePlayback();
            ShowPlayhead(seconds);
        };
        _timeline.SizeChanged += (_, _) => RefreshTimingPlay();
        _playTimer.Tick += (_, _) => TickPlayback();
        _liveButton.Click += (_, _) => ToggleLivePreview();
        ToolTip.SetShowOnDisabled(_liveButton, true);
        _timingPlay.Click += (_, _) => ToggleTimelinePlayback();
        ToolTip.SetTip(_timingPlay, "타이밍 재생 — 바늘이 줄의 끝까지 흐르고 대사가 그 때까지 쳐진다(기준 속도의 어림). 실시간 연결을 켜면 Player도 바늘을 따른다. 일반 재생은 「▶ 게임 재생」(F6)");
    }

    /// <summary>바늘을 그 때에 놓는다(null이면 걷는다) — 본문의 밝힘과 머리의 글이 따른다.</summary>
    internal void ShowPlayhead(float? seconds)
    {
        _timeline.SetPlayhead(ShownTimeline is null ? null : seconds);
        ApplyBodyReveal();
        RefreshTimelineHead();
        SendLivePlayhead();
    }

    /// <summary>타이밍 재생을 켜고 끈다 — 바늘이 줄의 끝에 있거나 없으면 처음부터.</summary>
    internal void ToggleTimelinePlayback()
    {
        if (TimelinePlaying)
        {
            StopTimelinePlayback();
            return;
        }

        if (ShownTimeline is not { } timeline)
        {
            return;
        }

        _playFrom = TimelinePlayhead is { } at && at < timeline.End - 0.01f ? at : 0f;
        _playStartedAt = PlaybackClock();
        _playTimer.Start();
        ShowPlayhead(_playFrom);
        RefreshTimingPlay();
    }

    /// <summary>재생의 한 박자 — 시계만큼 바늘을 흘리고, 줄의 끝에 닿으면 멈춘다. 타이머가 부르고 시험도 부른다.</summary>
    internal void TickPlayback()
    {
        if (!TimelinePlaying)
        {
            return;
        }

        if (ShownTimeline is not { } timeline)
        {
            StopTimelinePlayback();
            return;
        }

        float now = _playFrom + (float)(PlaybackClock() - _playStartedAt).TotalSeconds;

        if (now >= timeline.End)
        {
            StopTimelinePlayback();
            ShowPlayhead(timeline.End);
            return;
        }

        ShowPlayhead(now);
    }

    private void StopTimelinePlayback()
    {
        _playTimer.Stop();
        RefreshTimingPlay();
    }

    private void RefreshTimingPlay()
    {
        _timingPlay.Content = _timeline.Bounds.Width >= 510
            ? TimelinePlaying ? "■ 타이밍 정지" : "▶ 타이밍 재생"
            : TimelinePlaying ? "■ 정지" : "▶ 타이밍";
        Avalonia.Automation.AutomationProperties.SetName(_timingPlay, TimelinePlaying ? "타이밍 정지" : "타이밍 재생");
        _timingPlay.IsEnabled = ShownTimeline is not null;
        RefreshLiveButton();
    }

    // 바늘이 있으면 그 때까지 쳐진 글자만 밝게 — 없으면 본문 그대로. 다시 볼 줄(새 글)처럼 타임라인의 글과 다르면 밝히지 않는다.
    private void ApplyBodyReveal()
    {
        _revealed = TimelinePlayhead is { } seconds && ShownTimeline is { } timeline && timeline.Line.Body == _bodyString
            ? Math.Clamp(timeline.VisibleAt(seconds), 0, _bodyString.Length)
            : null;

        // 밝은 글자는 물려받은 색 그대로 — Foreground에 null을 넣으면 보이지 않는다.
        for (int i = 0; i < _glyphs.Count; i++)
        {
            if (_revealed is { } visible && i >= visible)
            {
                _glyphs[i].Foreground = Palette.Faint;
            }
            else
            {
                _glyphs[i].ClearValue(TextBlock.ForegroundProperty);
            }
        }
    }

    // 줄을 바꾸면 — 재생을 멈추고 바늘을 걷는다.
    private void ForgetPlayhead()
    {
        StopTimelinePlayback();
        _timeline.SetPlayhead(null);
        SendLivePlayhead();
    }
}
