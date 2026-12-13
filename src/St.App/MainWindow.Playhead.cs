using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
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
    private readonly Button _timingPlay = new() { Content = "▶", Padding = new Avalonia.Thickness(6, 1), FontSize = 11, MinHeight = 0, Margin = new Avalonia.Thickness(4, 0, 0, 0) };
    private readonly DispatcherTimer _playTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };

    // 대본의 고른 줄의 본문 — 바늘의 때까지 밝히고 나머지는 흐리게.
    private TextBlock? _bodyText;
    private string _bodyString = string.Empty;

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
    {
        get
        {
            if (_bodyText?.Inlines is { Count: 2 } inlines && inlines[0] is Run lit && inlines[1] is Run dim)
            {
                return (lit.Text ?? string.Empty, dim.Text ?? string.Empty);
            }

            return (_bodyText?.Text ?? string.Empty, string.Empty);
        }
    }

    private void BuildPlayhead()
    {
        _timeline.Scrubbed += seconds =>
        {
            StopTimelinePlayback();
            ShowPlayhead(seconds);
        };
        _playTimer.Tick += (_, _) => TickPlayback();
        _timingPlay.Click += (_, _) => ToggleTimelinePlayback();
        ToolTip.SetTip(_timingPlay, "타이밍 재생 — 바늘이 줄의 끝까지 흐르고 대사가 그 때까지 쳐진다(툴 안의 미리 보기 · 기준 속도의 어림). 눈금을 끌면 그 자리를 본다. Unity로 보내는 재생은 위의 「▶ 재생」(F6)");
    }

    /// <summary>바늘을 그 때에 놓는다(null이면 걷는다) — 본문의 밝힘과 머리의 글이 따른다.</summary>
    internal void ShowPlayhead(float? seconds)
    {
        _timeline.SetPlayhead(ShownTimeline is null ? null : seconds);
        ApplyBodyReveal();
        RefreshTimelineHead();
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
        _timingPlay.Content = TimelinePlaying ? "■" : "▶";
        _timingPlay.IsEnabled = ShownTimeline is not null;
    }

    // 대본의 머리를 다시 지을 때 — 본문의 글 칸을 기억해 둔다.
    private TextBlock BodyTextOf(LibraryLine line)
    {
        _bodyString = line.Read.Body;
        _bodyText = new TextBlock { Text = _bodyString, FontSize = 17, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        ApplyBodyReveal();
        return _bodyText;
    }

    // 바늘이 있으면 그 때까지 쳐진 글자만 밝게 — 없으면 본문 그대로.
    private void ApplyBodyReveal()
    {
        if (_bodyText is null)
        {
            return;
        }

        if (TimelinePlayhead is not { } seconds || ShownTimeline is not { } timeline || timeline.Line.Body != _bodyString)
        {
            _bodyText.Inlines = null;
            _bodyText.Text = _bodyString;
            return;
        }

        int visible = Math.Clamp(timeline.VisibleAt(seconds), 0, _bodyString.Length);
        _bodyText.Text = null;
        _bodyText.Inlines = new InlineCollection
        {
            new Run(_bodyString[..visible]),
            new Run(_bodyString[visible..]) { Foreground = Palette.Faint },
        };
    }

    // 줄을 바꾸면 — 재생을 멈추고 바늘을 걷는다.
    private void ForgetPlayhead()
    {
        StopTimelinePlayback();
        _timeline.SetPlayhead(null);
    }
}
