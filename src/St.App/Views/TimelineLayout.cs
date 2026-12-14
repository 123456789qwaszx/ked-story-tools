using Avalonia;
using Ked.Presentation.Core;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.App.Views;

/// <summary>타임라인에서 잡은 것.</summary>
internal enum TimelineHitKind
{
    None,

    /// <summary>막대의 몸 — 옆으로 끌면 지연.</summary>
    Bar,

    /// <summary>막대의 오른쪽 끝 — 끌면 길이.</summary>
    BarEnd,

    /// <summary>앵커의 핀 — 누르면 그 앵커를 고른다. 끌어도 아무것도 바꾸지 않는다(§2.19).</summary>
    AnchorPin,
}

/// <param name="Index">막대나 앵커의 차례(<see cref="LineTimeline.Bars"/> · <see cref="LineTimeline.Anchors"/>). 잡은 것이 없으면 -1.</param>
internal readonly record struct TimelineHit(TimelineHitKind Kind, int Index)
{
    public static readonly TimelineHit None = new(TimelineHitKind.None, -1);
}

/// <summary>
/// 타임라인의 자리 셈 — 시각과 화면 좌표를 잇고, 막대의 자리를 정하고, 누른 곳에 무엇이 있는지 답한다.
/// 그리기(<see cref="TimelineView"/>)와 떼어 둔 순수 계산이다 — 화면 없이 시험한다.
///
///   위에서부터: 눈금 · 레일(대사가 쳐지는 줄 — 앵커마다 핀이 꽂히고, 핀이 겹치면 줄을 나눈다) · 종류의 트랙(막대가 겹치면 그 트랙 안에서 줄을 나눈다)
///   — docs/PLAN.md §2.22 R6(§2.19의 이름 딱지 줄과 대사 조각 줄을 레일 하나로 줄였다 — 대사 조각은 마우스를 올리면 뜬다).
///   핀은 누르는 곳이다. 세로줄 · 노란 끝줄은 보이기만 한다 — 간격은 타임라인에서 끌지 않는다(§2.22 R1).
///   가로: 왼쪽에 트랙 이름의 칸(늘 제자리), 그 오른쪽이 시간이다. 배수 1이면 줄의 길이가 폭에 꼭 맞고,
///   넓히면(<see cref="Zoom"/>) 그 배수만큼 촘촘해지며 <see cref="ViewStart"/>부터 보인다(§2.22 R2 — 영상 편집 툴처럼).
/// </summary>
internal sealed class TimelineLayout
{
    public const double LabelWidth = 84;
    public const double RulerHeight = 32;
    public const double LaneHeight = 20;

    /// <summary>레일의 한 줄 — 핀 하나의 높이와 틈.</summary>
    public const double PinHeight = 22;

    // 핀 사이의 가로 틈 — 이보다 가까우면 다음 줄로 내린다.
    private const double PinGap = 3;
    public const double RightMargin = 28;

    /// <summary>즉시 실행하거나 길이를 모르는 커맨드의 표시 폭. 실제 시간은 늘어나지 않는다.</summary>
    public const double PointWidth = LaneHeight - 4;
    private readonly List<(CommandKind Kind, string Name, double Top)> _rows = [];
    public IReadOnlyList<(CommandKind Kind, string Name, double Top)> Rows => _rows;
    private readonly Dictionary<int, double> _pointLabels = [];

    // 끝을 잡는 폭.
    private const double EdgeGrip = 6;

    // 줄이 아주 짧아도 1초는 편다 — 막대가 화면 폭만큼 부풀지 않게.
    private const float MinimumSpan = 1f;

    private readonly List<int> _lanes = [];
    private readonly Dictionary<CommandKind, (double Top, int Lanes)> _tracks = [];
    private readonly List<Rect> _pins = [];

    /// <summary>가장 크게 넓힐 수 있는 배수.</summary>
    public const double MaxZoom = 40;

    /// <param name="zoom">넓힌 배수 — 1이면 줄 전체가 폭에 맞는다. 1 아래는 1로.</param>
    /// <param name="viewStart">시간 칸의 왼쪽 끝에 오는 시각(초) — 보이는 자리 밖이면 맞춘다.</param>
    /// <param name="wordPin">고른 낱말(아직 앵커가 없다)의 핀 — 그 낱말이 드러나는 때와 이름(§2.25). 없으면 null.</param>
    /// <param name="grouped">동작별 트랙을 한 종류로 묶어 볼 그룹.</param>
    /// <param name="labelWidths">점 옆에 그릴 글의 실제 너비. 길이나 시작 시각과는 별개다.</param>
    public TimelineLayout(LineTimeline timeline, IReadOnlyList<CommandKind> tracks, double width, double zoom = 1, float viewStart = 0f, (float Seconds, string Label)? wordPin = null,
        IReadOnlySet<CommandKind>? grouped = null, IReadOnlyDictionary<CommandAddress, double>? labelWidths = null)
    {
        WordPin = wordPin;
        Timeline = timeline;
        Tracks = tracks;
        Width = Math.Max(width, LabelWidth + RightMargin + 100);
        Span = Math.Max(timeline.End, MinimumSpan);
        Zoom = Math.Clamp(double.IsFinite(zoom) ? zoom : 1, 1, MaxZoom);
        PixelsPerSecond = FitPixelsPerSecond * Zoom;
        ViewStart = Math.Clamp(viewStart, 0f, MaxViewStart);

        // 앵커의 핀 — 열리는 때에 가운데를 맞추고, 겹치면 들어갈 수 있는 첫 줄에.
        List<double> pinEnds = [];

        foreach (TimelineAnchor anchor in timeline.Anchors)
        {
            // 넓혀서 보이는 자리 밖이면 핀이 서지 않는다(빈 자리).
            if (X(anchor.Open) < LabelWidth - 0.5 || X(anchor.Open) > Width)
            {
                _pins.Add(default);
                continue;
            }

            double box = PinWidth(PinLabel(anchor));
            double left = Math.Clamp(X(anchor.Open) - box / 2, LabelWidth, Math.Max(LabelWidth, Width - box - 2));
            int row = pinEnds.FindIndex(end => end + PinGap <= left);

            if (row < 0)
            {
                row = pinEnds.Count;
                pinEnds.Add(left + box);
            }
            else
            {
                pinEnds[row] = left + box;
            }

            _pins.Add(new Rect(left, RailTop + 2 + row * PinHeight, box, PinHeight - 4));
        }

        // 고른 낱말의 핀 — 앵커의 핀과 같은 줄 나누기로(겹치면 다음 줄).
        if (wordPin is { } pin && X(pin.Seconds) >= LabelWidth - 0.5 && X(pin.Seconds) <= Width)
        {
            // 시각의 차례로 놓인 앵커의 핀 사이에 끼므로 줄의 끝이 아니라 그 줄의 핀들과 겹치는지 본다.
            double box = PinWidth(pin.Label);
            double left = Math.Clamp(X(pin.Seconds) - box / 2, LabelWidth, Math.Max(LabelWidth, Width - box - 2));
            int row = 0;

            while (_pins.Any(c => c.Width > 0 && Math.Abs(c.Top - (RailTop + 2 + row * PinHeight)) < 0.5
                                   && c.Left < left + box + PinGap && left < c.Right + PinGap))
            {
                row++;
            }

            while (pinEnds.Count <= row)
            {
                pinEnds.Add(0);
            }

            WordPinRect = new Rect(left, RailTop + 2 + row * PinHeight, box, PinHeight - 4);
        }

        PinRows = Math.Max(1, pinEnds.Count);
        RailHeight = PinRows * PinHeight + 2;
        TracksTop = RailTop + RailHeight + 4;

        // 트랙마다 겹치는 막대를 줄로 나눈다 — 시작이 이른 것부터, 들어갈 수 있는 첫 줄에.
        double top = TracksTop;
        _lanes.AddRange(Enumerable.Repeat(0, timeline.Bars.Count));

        foreach (CommandKind kind in tracks)
        {
            List<double> ends = [];
            // 동작이 같은 커맨드는 한 줄을 공유한다. 겹치면 그 동작 바로 아래에 한 줄 더 둔다.
            var actions = Enumerable.Range(0, timeline.Bars.Count)
                .Where(i => timeline.Bars[i].Kind == kind)
                .GroupBy(i => grouped?.Contains(kind) == true ? "" : timeline.Bars[i].Name);
            foreach (var action in actions)
            {
                int first = ends.Count;
                _rows.Add((kind, action.Key, top + first * LaneHeight));
                foreach (int index in action.OrderBy(i => timeline.Bars[i].Start).ThenBy(i => i))
                {
                    TimelineBar bar = timeline.Bars[index];
                    (double left, double right) = BarSpan(bar);
                    int lane = ends.FindIndex(first, end => end <= left + 0.5);
                    if (IsPoint(bar) && labelWidths?.TryGetValue(bar.Address, out double widthOfLabel) == true)
                    {
                        _pointLabels[index] = widthOfLabel;
                        right += 3 + widthOfLabel;
                    }

                    if (lane < 0)
                    {
                        lane = ends.Count;
                        ends.Add(right);
                    }
                    else
                    {
                        ends[lane] = right;
                    }

                    _lanes[index] = lane;
                }
            }

            int lanes = Math.Max(1, ends.Count);
            _tracks[kind] = (top, lanes);
            top += lanes * LaneHeight + 4;
        }

        Height = top;
    }

    /// <summary>핀의 폭 — 글자 수로 어림한다(그림과 같은 셈을 쓴다).</summary>
    public static double PinWidth(string name)
        => 10 + name.Sum(c => c < 128 ? 6.6 : 11.5);

    /// <summary>핀에 쓰는 이름(§2.24) — start는 「시작」, end는 「끝」, 앞 앵커는 「열리기 전」, 박자는 그 낱말(「손님이」 — 앵커가 여는 글 조각의 첫 낱말).</summary>
    public static string PinLabel(TimelineAnchor anchor) => anchor.Kind switch
    {
        LineAnchorKind.Start => "시작",
        LineAnchorKind.End => "끝",
        LineAnchorKind.Pre => "열리기 전",
        _ => St.Authoring.Composing.BeatWords.FirstLabel(anchor.Text) ?? anchor.Name,
    };

    /// <summary>고른 낱말의 핀 — 때와 이름. 없으면 null.</summary>
    public (float Seconds, string Label)? WordPin { get; }

    /// <summary>고른 낱말의 핀의 자리. 없거나 보이는 자리 밖이면 빈 자리(폭 0).</summary>
    public Rect WordPinRect { get; }

    /// <summary>핀이 차지하는 줄의 수.</summary>
    public int PinRows { get; }

    /// <summary>레일의 위쪽 — 눈금 바로 밑.</summary>
    public double RailTop => RulerHeight + 2;

    /// <summary>레일의 높이 — 핀의 줄 수만큼.</summary>
    public double RailHeight { get; }

    /// <summary>첫 트랙의 위쪽.</summary>
    public double TracksTop { get; }

    /// <summary>앵커(<see cref="LineTimeline.Anchors"/>의 차례)의 핀 자리. 보이는 자리 밖이면 빈 자리(폭 0).</summary>
    public Rect AnchorPin(int index) => _pins[index];

    public LineTimeline Timeline { get; }

    /// <summary>트랙의 종류 — 위에서부터.</summary>
    public IReadOnlyList<CommandKind> Tracks { get; }

    public double Width { get; }

    public double Height { get; }

    public double PixelsPerSecond { get; }

    /// <summary>넓힌 배수(1 ~ <see cref="MaxZoom"/>).</summary>
    public double Zoom { get; }

    /// <summary>시간 칸의 왼쪽 끝에 오는 시각(초).</summary>
    public float ViewStart { get; }

    /// <summary>시간축 전체의 길이(초) — 줄의 끝, 아주 짧으면 1초.</summary>
    public float Span { get; }

    /// <summary>시간 칸에 한 번에 보이는 길이(초).</summary>
    public float VisibleSeconds => (float)(TimeWidth / PixelsPerSecond);

    /// <summary>가장 오른쪽까지 굴렸을 때의 <see cref="ViewStart"/>.</summary>
    public float MaxViewStart => Math.Max(0f, Span - (float)(TimeWidth / PixelsPerSecond));

    // 시간 칸의 폭 — 이름 칸과 오른쪽 여백을 뺀다.
    private double TimeWidth => Width - LabelWidth - RightMargin;

    private double FitPixelsPerSecond => TimeWidth / Span;


    /// <summary>시각(초) → 가로 좌표.</summary>
    public double X(float seconds) => LabelWidth + (seconds - ViewStart) * PixelsPerSecond;

    /// <summary>가로 좌표 → 시각(초). 0보다 앞은 0이다.</summary>
    public float Seconds(double x) => (float)Math.Max(0, ViewStart + (x - LabelWidth) / PixelsPerSecond);

    /// <summary>
    /// <paramref name="zoom"/>배로 넓힐 때 <paramref name="x"/>(가로 좌표) 아래의 시각이 그 자리에 남게 하는 왼쪽 끝 — 영상 편집 툴의 Ctrl+휠.
    /// 이름 칸 위나 줄 밖이면 가까운 끝을 기준으로 한다. 배수와 왼쪽 끝은 맞춘 값이다.
    /// </summary>
    public (double Zoom, float ViewStart) ZoomAt(double zoom, double x)
    {
        double clamped = Math.Clamp(double.IsFinite(zoom) ? zoom : 1, 1, MaxZoom);
        double at = Math.Clamp(x, LabelWidth, LabelWidth + TimeWidth);
        float seconds = (float)(ViewStart + (at - LabelWidth) / PixelsPerSecond);
        float start = (float)(seconds - (at - LabelWidth) / (FitPixelsPerSecond * clamped));
        float max = Math.Max(0f, Span - (float)(TimeWidth / (FitPixelsPerSecond * clamped)));
        return (clamped, Math.Clamp(start, 0f, max));
    }

    /// <summary>그 종류의 트랙이 차지하는 세로 자리.</summary>
    public (double Top, double Height) Track(CommandKind kind)
        => _tracks.TryGetValue(kind, out (double Top, int Lanes) track) ? (track.Top, track.Lanes * LaneHeight) : (TracksTop, 0);

    /// <summary>막대의 자리. 길이가 0이거나 미상이면 점의 폭이다. 트랙에 없는 종류면 빈 자리.</summary>
    public Rect BarRect(int index)
    {
        TimelineBar bar = Timeline.Bars[index];

        if (!_tracks.TryGetValue(bar.Kind, out (double Top, int Lanes) track))
        {
            return default;
        }

        (double left, double right) = BarSpan(bar);
        return new Rect(left, track.Top + _lanes[index] * LaneHeight + 2, right - left, LaneHeight - 4);
    }

    public Rect PointLabelRect(int index)
    {
        Rect dot = BarRect(index);
        return new Rect(dot.Right + 3, dot.Top, _pointLabels.GetValueOrDefault(index), dot.Height);
    }

    public CommandKind? GroupAt(Point point)
    {
        if (point.X >= 0 && point.X < LabelWidth)
        {
            foreach (CommandKind kind in Tracks)
            {
                (double top, double height) = Track(kind);
                if (point.Y >= top && point.Y < top + height)
                {
                    return kind;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// 누른 곳에 무엇이 있는가 — 트랙에서는 막대가 먼저, 그다음 레일의 핀(누르면 고른다).
    /// 세로줄 · 노란 끝줄은 잡히지 않는다(§2.22 R1). 왼쪽 이름 칸은 시간이 아니다 — 거기 밑에 숨은 막대도 잡히지 않는다.
    /// </summary>
    public TimelineHit HitTest(Point point)
    {
        if (point.X < LabelWidth)
        {
            return TimelineHit.None;
        }

        if (point.Y >= TracksTop)
        {
            // 뒤에 그린 것(위에 놓인 것)부터 본다.
            for (int i = Timeline.Bars.Count - 1; i >= 0; i--)
            {
                Rect rect = BarRect(i);

                if (rect.Width <= 0 || (!rect.Inflate(new Thickness(1, 0)).Contains(point)
                    && !(_pointLabels.ContainsKey(i) && PointLabelRect(i).Contains(point))))
                {
                    continue;
                }

                TimelineBar bar = Timeline.Bars[i];
                bool edge = bar.Resizable && bar.Duration is not null && point.X <= rect.Right + 1
                    && point.X >= rect.Right - Math.Min(EdgeGrip, rect.Width / 3);
                return new TimelineHit(edge ? TimelineHitKind.BarEnd : TimelineHitKind.Bar, i);
            }
        }

        // 뒤의 것(위에 놓인 것)부터.
        for (int i = _pins.Count - 1; i >= 0; i--)
        {
            if (_pins[i].Width > 0 && _pins[i].Contains(point))
            {
                return new TimelineHit(TimelineHitKind.AnchorPin, i);
            }
        }

        return TimelineHit.None;
    }

    public static bool IsPoint(TimelineBar bar) => bar.Duration is null or 0f;

    // 바늘과 눈금은 같은 원점에서 프레임에 맞춘다. 음수는 표시할 때만 쓰고 재생은 줄 도착부터 센다.
    public float ScrubTime(double x)
    {
        float time = Seconds(x);
        if (time <= 0f)
        {
            return 0f;
        }
        float frame = MathF.Round(Timeline.FromDialogueStart(time) * DurationToken.FramesPerSecond);
        return Math.Clamp(Timeline.DialogueStart + frame / DurationToken.FramesPerSecond, 0f, Span);
    }

    private (double Left, double Right) BarSpan(TimelineBar bar)
    {
        double left = X(bar.Start);
        return (left, left + (bar.Duration is > 0f ? Math.Max(1, bar.Duration.Value * PixelsPerSecond) : PointWidth));
    }
}
