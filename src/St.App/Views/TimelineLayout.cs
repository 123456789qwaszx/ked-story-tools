using Avalonia;
using Ked.Presentation.Core;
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

    /// <summary>앵커의 세로줄 — 끌면 앞 앵커의 간격.</summary>
    Anchor,

    /// <summary>앵커의 이름 딱지 — 누르면 그 앵커를 고른다. 끌어도 아무것도 바꾸지 않는다(§2.19).</summary>
    AnchorName,

    /// <summary>줄의 끝(넘김을 받는 때) — 끌면 end의 간격.</summary>
    Ready,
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
///   위에서부터: 눈금 · 앵커의 이름 딱지(겹치면 줄을 나눈다) · 대사 · 종류의 트랙(막대가 겹치면 그 트랙 안에서 줄을 나눈다)
///   — docs/PLAN.md §2.19(세로형 연출 편집기 2단계). 이름 딱지는 누르는 곳, 세로줄은 끄는 곳이다.
///   가로: 왼쪽에 트랙 이름의 칸, 그 오른쪽이 시간이다 — 줄의 길이가 폭에 맞게 들어온다.
/// </summary>
internal sealed class TimelineLayout
{
    public const double LabelWidth = 84;
    public const double RulerHeight = 32;
    public const double LaneHeight = 20;
    public const double TextHeight = 24;
    public const double ChipHeight = 18;

    // 이름 딱지 사이의 가로 틈 — 이보다 가까우면 다음 줄로 내린다.
    private const double ChipGap = 3;
    public const double RightMargin = 28;

    /// <summary>길이를 모르는 커맨드(표정 · 이모지 · 모션 파일에 없는 모션)를 그리는 점의 폭.</summary>
    public const double PointWidth = 10;

    // 끝을 잡는 폭 · 세로줄을 잡는 폭.
    private const double EdgeGrip = 6;
    private const double LineGrip = 5;

    // 줄이 아주 짧아도 1초는 편다 — 막대가 화면 폭만큼 부풀지 않게.
    private const float MinimumSpan = 1f;

    private readonly List<int> _lanes = [];
    private readonly Dictionary<CommandKind, (double Top, int Lanes)> _tracks = [];
    private readonly List<Rect> _chips = [];

    public TimelineLayout(LineTimeline timeline, IReadOnlyList<CommandKind> tracks, double width)
    {
        Timeline = timeline;
        Tracks = tracks;
        Width = Math.Max(width, LabelWidth + RightMargin + 100);
        PixelsPerSecond = (Width - LabelWidth - RightMargin) / Math.Max(timeline.End, MinimumSpan);

        // 앵커의 이름 딱지 — 열리는 때에 가운데를 맞추고, 겹치면 들어갈 수 있는 첫 줄에.
        List<double> chipEnds = [];

        foreach (TimelineAnchor anchor in timeline.Anchors)
        {
            double chip = ChipWidth(anchor.Name);
            double left = Math.Clamp(X(anchor.Open) - chip / 2, LabelWidth, Math.Max(LabelWidth, Width - chip - 2));
            int row = chipEnds.FindIndex(end => end + ChipGap <= left);

            if (row < 0)
            {
                row = chipEnds.Count;
                chipEnds.Add(left + chip);
            }
            else
            {
                chipEnds[row] = left + chip;
            }

            _chips.Add(new Rect(left, RulerHeight + 1 + row * ChipHeight, chip, ChipHeight - 2));
        }

        AnchorRows = Math.Max(1, chipEnds.Count);
        TextTop = RulerHeight + 2 + AnchorRows * ChipHeight;
        TracksTop = TextTop + TextHeight + 4;

        // 트랙마다 겹치는 막대를 줄로 나눈다 — 시작이 이른 것부터, 들어갈 수 있는 첫 줄에.
        double top = TracksTop;
        _lanes.AddRange(Enumerable.Repeat(0, timeline.Bars.Count));

        foreach (CommandKind kind in tracks)
        {
            List<double> ends = [];

            foreach (int index in Enumerable.Range(0, timeline.Bars.Count)
                         .Where(i => timeline.Bars[i].Kind == kind)
                         .OrderBy(i => timeline.Bars[i].Start).ThenBy(i => i))
            {
                (double left, double right) = Span(timeline.Bars[index]);
                int lane = ends.FindIndex(end => end <= left + 0.5);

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

            int lanes = Math.Max(1, ends.Count);
            _tracks[kind] = (top, lanes);
            top += lanes * LaneHeight + 4;
        }

        Height = top;
    }

    /// <summary>앵커 이름 딱지의 폭 — 글자 수로 어림한다(그림과 같은 셈을 쓴다).</summary>
    public static double ChipWidth(string name)
        => 10 + name.Sum(c => c < 128 ? 6.6 : 11.5);

    /// <summary>앵커 이름 딱지가 차지하는 줄의 수.</summary>
    public int AnchorRows { get; }

    /// <summary>첫 트랙의 위쪽.</summary>
    public double TracksTop { get; }

    /// <summary>앵커(<see cref="LineTimeline.Anchors"/>의 차례)의 이름 딱지 자리.</summary>
    public Rect AnchorChip(int index) => _chips[index];

    public LineTimeline Timeline { get; }

    /// <summary>트랙의 종류 — 위에서부터.</summary>
    public IReadOnlyList<CommandKind> Tracks { get; }

    public double Width { get; }

    public double Height { get; }

    public double PixelsPerSecond { get; }

    /// <summary>대사 줄의 위쪽.</summary>
    public double TextTop { get; }

    /// <summary>시각(초) → 가로 좌표.</summary>
    public double X(float seconds) => LabelWidth + seconds * PixelsPerSecond;

    /// <summary>가로 좌표 → 시각(초). 시간 칸의 왼쪽 밖은 0이다.</summary>
    public float Seconds(double x) => (float)Math.Max(0, (x - LabelWidth) / PixelsPerSecond);

    /// <summary>그 종류의 트랙이 차지하는 세로 자리.</summary>
    public (double Top, double Height) Track(CommandKind kind)
        => _tracks.TryGetValue(kind, out (double Top, int Lanes) track) ? (track.Top, track.Lanes * LaneHeight) : (TracksTop, 0);

    /// <summary>막대의 자리. 길이를 모르면 점의 폭이다. 트랙에 없는 종류면 빈 자리.</summary>
    public Rect BarRect(int index)
    {
        TimelineBar bar = Timeline.Bars[index];

        if (!_tracks.TryGetValue(bar.Kind, out (double Top, int Lanes) track))
        {
            return default;
        }

        (double left, double right) = Span(bar);
        return new Rect(left, track.Top + _lanes[index] * LaneHeight + 2, right - left, LaneHeight - 4);
    }

    /// <summary>
    /// 누른 곳에 무엇이 있는가 — 트랙에서는 막대가 먼저, 그다음 앵커의 이름 딱지(누르면 고른다 — 노란 끝줄과 겹쳐도 딱지가 먼저),
    /// 그다음 노란 끝줄과 앵커의 세로줄(끈다).
    /// </summary>
    public TimelineHit HitTest(Point point)
    {
        if (point.Y >= TracksTop)
        {
            // 뒤에 그린 것(위에 놓인 것)부터 본다.
            for (int i = Timeline.Bars.Count - 1; i >= 0; i--)
            {
                Rect rect = BarRect(i);

                if (rect.Width <= 0 || !rect.Inflate(new Thickness(1, 0)).Contains(point))
                {
                    continue;
                }

                TimelineBar bar = Timeline.Bars[i];
                bool edge = bar.Resizable && bar.Duration is not null && point.X >= rect.Right - EdgeGrip;
                return new TimelineHit(edge ? TimelineHitKind.BarEnd : TimelineHitKind.Bar, i);
            }
        }

        // 뒤의 것(위에 놓인 것)부터.
        for (int i = _chips.Count - 1; i >= 0; i--)
        {
            if (_chips[i].Contains(point))
            {
                return new TimelineHit(TimelineHitKind.AnchorName, i);
            }
        }

        if (Math.Abs(point.X - X(Timeline.Ready)) <= LineGrip)
        {
            return new TimelineHit(TimelineHitKind.Ready, Timeline.Anchors.Count - 1);
        }

        // 첫 앵커는 끌 것이 없다(앞 앵커가 없다). 겹치면 뒤의 것을 잡는다.
        for (int i = Timeline.Anchors.Count - 1; i >= 1; i--)
        {
            if (Math.Abs(point.X - X(Timeline.Anchors[i].Open)) <= LineGrip)
            {
                return new TimelineHit(TimelineHitKind.Anchor, i);
            }
        }

        return TimelineHit.None;
    }

    private (double Left, double Right) Span(TimelineBar bar)
    {
        double left = X(bar.Start);
        return (left, left + Math.Max(PointWidth, (bar.Duration ?? 0f) * PixelsPerSecond));
    }
}
