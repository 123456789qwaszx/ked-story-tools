using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Ked.Presentation.Core;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.App.Views;

/// <summary>
/// 줄 하나의 타임라인(docs/PLAN.md §4.6) — 가로가 시간(프레임), 세로가 종류의 트랙이다.
/// 그리기와 입력뿐이다: 자리 셈은 <see cref="TimelineLayout"/>, 끌어 고친 것을 조작으로 바꾸는 일은 <see cref="TimelineEdits"/>가 한다.
///
///   막대를 옆으로 끌면 지연 — 그 막대만 옮긴다. Shift를 누르고 끌면 같은 앵커의 뒤 커맨드가 함께 움직인다.
///   막대의 오른쪽 끝을 끌면 길이. 앵커의 세로줄과 노란 끝줄(넘김을 받는 때)은 보이기만 한다 — 간격은 대사를 멈추는 것이라
///   타임라인에서 끌지 않는다(docs/PLAN.md §2.22 R1 — 속성 칸과 st로 고친다).
///   끄는 동안에는 그림만 따라오고, 놓을 때 한 번 고친다 — 끄는 내내 파일에 쓰지 않는다.
///   넓힌 배수와 보이는 왼쪽 끝(<see cref="Zoom"/> · <see cref="ViewStart"/>)은 창이 정한다 — 이름 칸은 늘 제자리다.
///   눈금을 누르고 끌면 바늘이 따른다(<see cref="Scrubbed"/> — §2.22 R3). 바늘은 파일에 쓰지 않는다.
/// </summary>
internal sealed class TimelineView : Control
{
    // 이만큼도 움직이지 않고 놓으면 누른 것이다(끈 것이 아니다).
    private const double ClickSlop = 3;

    // 아직 자리를 잡지 못했을 때의 폭.
    private const double DefaultWidth = 800;

    private static readonly IBrush Back = Palette.Canvas;
    private static readonly IBrush Lane = Palette.CanvasLane;
    private static readonly IBrush Rule = Palette.CanvasRule;
    private static readonly IBrush Ink = Palette.CanvasInk;
    private static readonly Typeface Face = new(Palette.UiFont);
    private static readonly Typeface MonoFace = new(Palette.Mono);

    private LineTimeline? _timeline;
    private IReadOnlyList<CommandKind> _tracks = [];
    private IReadOnlySet<CommandAddress> _picked = new HashSet<CommandAddress>();
    private string? _anchor;
    private IReadOnlyDictionary<CommandAddress, string> _labels = new Dictionary<CommandAddress, string>();
    private (float Seconds, string Label)? _wordPin;

    private readonly HashSet<CommandKind> _grouped = [];
    private readonly Dictionary<CommandAddress, double> _labelWidths = [];
    // 점 옆의 글은 그리는 폭만큼만 클릭할 수 있다. 전체 값은 툴팁에도 보인다.
    private const double PointLabelMax = 120;
    private KeyModifiers _pressedWith;

    private double _zoom = 1;
    private float _viewStart;

    private float? _playhead;
    private bool _scrubbing;

    private TimelineHit _drag = TimelineHit.None;
    private double _dragFrom;
    private double _dragTo;
    private bool _dragTogether;
    private bool _bypassSnap;
    private bool DragCopy => _pressedWith.HasFlag(KeyModifiers.Alt);

    public enum RulerUnit { Seconds, Frames, Both }
    public RulerUnit Unit { get; set; }
    public bool SnapToEdges { get; set; } = true;
    public event Action<CommandAddress, float>? DuplicateRequested;

    /// <summary>막대를 눌렀다 — 그 커맨드를 고른다(Ctrl · Shift면 여럿).</summary>
    public event Action<CommandAddress, KeyModifiers>? BarPicked;

    /// <summary>앵커의 핀을 눌렀다 — 그 앵커를 고른다. 파일은 바뀌지 않는다.</summary>
    public event Action<string>? AnchorPicked;

    /// <summary>눈금을 누르거나 끌었다 — 그 시각(초 — 프레임에 맞춘다). 끄는 동안 이어 온다.</summary>
    public event Action<float>? Scrubbed;

    /// <summary>바늘의 시각(초). 없으면 null.</summary>
    public float? Playhead => _playhead;

    /// <summary>바늘을 놓거나 걷는다 — 그림만 바뀐다.</summary>
    public void SetPlayhead(float? seconds)
    {
        _playhead = seconds;
        InvalidateVisual();
    }

    /// <summary>끌어서 고쳤다 — 조작들과, 끈 막대의 주소(막대가 아니면 null).</summary>
    public event Action<IReadOnlyList<LineEdit>, CommandAddress?>? Edited;

    /// <summary>
    /// 보일 줄 · 트랙의 종류 · 고른 커맨드들 · 지금의 앵커(고른 커맨드의 앵커, 없으면 고른 앵커) · 막대 옆에 쓸 핵심 값(「dain 04」)을 넣는다.
    /// </summary>
    public void Show(
        LineTimeline? timeline,
        IReadOnlyList<CommandKind> tracks,
        IReadOnlySet<CommandAddress> picked,
        string? anchor = null,
        IReadOnlyDictionary<CommandAddress, string>? labels = null,
        (float Seconds, string Label)? wordPin = null)
    {
        _wordPin = wordPin;
        _timeline = timeline;
        _tracks = tracks;
        _picked = picked;
        _anchor = anchor;
        _labels = labels ?? new Dictionary<CommandAddress, string>();
        _labelWidths.Clear();
        foreach (TimelineBar point in timeline?.Bars.Where(TimelineLayout.IsPoint) ?? [])
        {
            _labelWidths[point.Address] = Math.Min(PointLabelMax, MeasureLabel(PointText(point)));
        }

        _drag = TimelineHit.None;
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>넓힌 배수(1 = 줄 전체가 폭에 맞는다).</summary>
    public double Zoom => _zoom;

    /// <summary>시간 칸의 왼쪽 끝에 오는 시각(초) — 맞추기 전의 값. 실제로 보이는 끝은 <see cref="Layout"/>의 것.</summary>
    public float ViewStart => _viewStart;

    /// <summary>넓힌 배수와 왼쪽 끝을 정한다 — 그림만 바뀐다.</summary>
    public void SetView(double zoom, float viewStart)
    {
        _zoom = Math.Clamp(double.IsFinite(zoom) ? zoom : 1, 1, TimelineLayout.MaxZoom);
        _viewStart = Math.Max(0f, viewStart);
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>지금의 자리 셈. 보일 줄이 없으면 null.</summary>
    internal TimelineLayout? Layout
        => _timeline is null ? null : new TimelineLayout(_timeline, _tracks, Bounds.Width > 0 ? Bounds.Width : double.IsNaN(Width) ? DefaultWidth : Width, _zoom, _viewStart, _wordPin, _grouped, _labelWidths);

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_timeline is null)
        {
            return default;
        }

        // 폭이 끝없는 자리라면 정한 폭(Width), 없으면 기본 폭. 넓히기는 폭을 늘리지 않는다 — 배수로 셈한다.
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width : double.IsNaN(Width) ? DefaultWidth : Width;
        return new Size(width, new TimelineLayout(_timeline, _tracks, width, _zoom, _viewStart, _wordPin, _grouped, _labelWidths).Height);
    }

    // ── 입력 ────────────────────────────────────────────────────────────────

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (Layout is not { } layout)
        {
            return;
        }

        Point point = e.GetPosition(this);

        if (layout.GroupAt(point) is { } kind)
        {
            if (!_grouped.Remove(kind))
            {
                _grouped.Add(kind);
            }

            InvalidateMeasure();
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        // 눈금 — 바늘을 그 자리로, 끄는 동안 따른다.
        if (point.Y < TimelineLayout.RulerHeight && point.X >= TimelineLayout.LabelWidth)
        {
            _scrubbing = true;
            e.Pointer.Capture(this);
            e.Handled = true;
            Scrub(layout, point.X);
            return;
        }

        _drag = layout.HitTest(point);
        _dragFrom = _dragTo = point.X;
        _dragTogether = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        _bypassSnap = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt) && _drag.Kind == TimelineHitKind.BarEnd)
        {
            _drag = new TimelineHit(TimelineHitKind.Bar, _drag.Index);
        }
        _pressedWith = e.KeyModifiers;

        if (_drag.Kind != TimelineHitKind.None)
        {
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Point point = e.GetPosition(this);

        if (_scrubbing)
        {
            if (Layout is { } scrubbing)
            {
                Scrub(scrubbing, point.X);
            }

            return;
        }

        if (_drag.Kind != TimelineHitKind.None)
        {
            _dragTo = point.X;
            _bypassSnap = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            InvalidateVisual();
            return;
        }

        TimelineLayout? layout = Layout;
        TimelineHit hit = layout?.HitTest(point) ?? TimelineHit.None;
        CommandKind? group = layout?.GroupAt(point);
        bool onRuler = point.Y < TimelineLayout.RulerHeight && point.X >= TimelineLayout.LabelWidth;
        Cursor = onRuler ? new Cursor(StandardCursorType.SizeWestEast) : group is not null ? new Cursor(StandardCursorType.Hand) : hit.Kind switch
        {
            TimelineHitKind.Bar or TimelineHitKind.AnchorPin => new Cursor(StandardCursorType.Hand),
            TimelineHitKind.BarEnd => new Cursor(StandardCursorType.SizeWestEast),
            _ => Cursor.Default,
        };

        // 마우스를 올린 것의 전체 — 점 옆 글이 잘렸어도 여기서 다 본다. 눈금 위면 그 자리의 프레임과 초.
        string? tip = group is { } kind ? $"{CommandKinds.Label(kind)} · 누르면 {(_grouped.Contains(kind) ? "동작별로 펼친다" : "종류별로 묶는다")}"
            : TipOf(hit) ?? WordPinTipAt(point) ?? RulerTipAt(point) ?? RailTipAt(point);

        if (!Equals(ToolTip.GetTip(this), tip))
        {
            ToolTip.SetTip(this, tip);
        }
    }

    /// <summary>그 자리의 전체 설명 — 막대는 이름 · 핵심 값 · 앵커 · 시작, 앵커는 이름 · 열리는 때. 없으면 null.</summary>
    internal string? TipOf(TimelineHit hit)
    {
        if (_timeline is not { } timeline)
        {
            return null;
        }

        switch (hit.Kind)
        {
            case TimelineHitKind.Bar or TimelineHitKind.BarEnd:
            {
                TimelineBar bar = timeline.Bars[hit.Index];
                string value = _labels.TryGetValue(bar.Address, out string? label) ? $" {label}" : string.Empty;
                string length = bar.Duration is { } duration ? $" · 길이 {TimeText.Format(duration)}" : " · 길이를 모른다";
                string phase = IsBefore(bar) ? "열리기 전" : bar.Anchor;
                return $"{bar.Name}{value} — {phase} · 시작 {timeline.DisplayTime(bar.Start)}{length}{(bar.Estimated ? " · 어림" : string.Empty)}";
            }

            case TimelineHitKind.AnchorPin:
            {
                TimelineAnchor anchor = timeline.Anchors[hit.Index];
                string text = anchor.Text.Trim().Length > 0 ? $" · 「{anchor.Text.Trim()}」" : string.Empty;
                return $"앵커 {anchor.Name} — {timeline.DisplayTime(anchor.Open)}에 열린다{(anchor.Estimated ? "(글의 속도로 셈한 어림)" : string.Empty)}{text} · 누르면 고른다";
            }

            default:
                return null;
        }
    }

    /// <summary>고른 낱말의 핀 위면 그 설명. 아니면 null.</summary>
    internal string? WordPinTipAt(Point point)
        => Layout is { WordPin: { } pin } layout && layout.WordPinRect.Width > 0 && layout.WordPinRect.Contains(point)
            ? $"「{pin.Label}」 — {layout.Timeline.DisplayTime(pin.Seconds)}쯤 드러난다(글의 속도로 셈한 어림) · 「…에 연출 추가」로 여기에 넣는다"
            : null;

    /// <summary>레일 위의 그 자리에서 쳐지는 대사 조각 — 「「손님이 물으면…」 — a 뒤의 글」. 레일 밖이거나 글이 쳐지지 않는 때면 null.</summary>
    internal string? RailTipAt(Point point)
    {
        if (Layout is not { } layout || point.X < TimelineLayout.LabelWidth || point.Y < layout.RailTop || point.Y >= layout.RailTop + layout.RailHeight)
        {
            return null;
        }

        float seconds = layout.Seconds(point.X);
        LineTimeline timeline = layout.Timeline;

        if (seconds < timeline.TypingStart || seconds >= timeline.TypingEnd)
        {
            return null;
        }

        // 그 때에 쳐지는 조각 — 그 앞에서 열린 마지막 앵커 가운데 글이 있는 것.
        TimelineAnchor? typing = timeline.Anchors.LastOrDefault(a => a.Open <= seconds && a.Text.Trim().Length > 0);
        return typing is null ? null : $"「{typing.Text.Trim()}」 — {TimelineLayout.PinLabel(typing)} 뒤의 글이 쳐진다";
    }

    /// <summary>눈금 위의 그 자리 — 「12프레임 · 0.4초」. 눈금 밖이면 null.</summary>
    internal string? RulerTipAt(Point point)
    {
        if (Layout is not { } layout || point.Y >= TimelineLayout.RulerHeight || point.X < TimelineLayout.LabelWidth)
        {
            return null;
        }

        float seconds = layout.Timeline.FromDialogueStart(layout.ScrubTime(point.X));
        int frame = (int)Math.Round(seconds * DurationToken.FramesPerSecond);
        return $"{frame}프레임 · {seconds.ToString("0.##", CultureInfo.InvariantCulture)}초 — 초당 {DurationToken.FramesPerSecond:0}프레임";
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        TimelineHit drag = _drag;
        _drag = TimelineHit.None;
        e.Pointer.Capture(null);

        if (_scrubbing)
        {
            _scrubbing = false;
            // 마지막 이동 이벤트가 생략되어도 버튼을 놓은 자리가 최종 시각이다.
            if (Layout is { } releaseLayout)
            {
                Scrub(releaseLayout, e.GetPosition(this).X);
            }

            return;
        }

        if (drag.Kind == TimelineHitKind.None || _timeline is null)
        {
            return;
        }

        CommandAddress? bar = drag.Kind is TimelineHitKind.Bar or TimelineHitKind.BarEnd ? _timeline.Bars[drag.Index].Address : null;

        if (Math.Abs(_dragTo - _dragFrom) < ClickSlop)
        {
            if (bar is { } address)
            {
                BarPicked?.Invoke(address, _pressedWith);
            }
            else if (drag.Kind == TimelineHitKind.AnchorPin)
            {
                AnchorPicked?.Invoke(_timeline.Anchors[drag.Index].Name);
            }

            InvalidateVisual();
            return;
        }

        if (drag.Kind == TimelineHitKind.Bar && DragCopy && Layout is { } layout)
        {
            TimelineBar original = _timeline.Bars[drag.Index];
            DuplicateRequested?.Invoke(original.Address, original.Delay + DragDelta(layout, drag, _dragTo - _dragFrom, true, _bypassSnap));
            InvalidateVisual();
            return;
        }

        IReadOnlyList<LineEdit> edits = Drag(drag, _dragFrom, _dragTo, _dragTogether, _bypassSnap);

        if (edits.Count > 0)
        {
            Edited?.Invoke(edits, bar);
        }
        else
        {
            InvalidateVisual();
        }
    }

    // 바늘을 x의 시각으로 — 프레임에 맞추고 시간축 안으로.
    private void Scrub(TimelineLayout layout, double x)
    {
        float seconds = layout.ScrubTime(x);
        _playhead = seconds;
        InvalidateVisual();
        Scrubbed?.Invoke(seconds);
    }

    /// <summary>
    /// 잡은 것을 가로로 끌었을 때의 조작 — 놓을 때 이것이 고쳐진다. 바뀌는 것이 없으면 빈 목록.
    /// <paramref name="together"/>이면 막대를 옮길 때 뒤의 커맨드가 함께 움직인다(Shift).
    /// </summary>
    internal IReadOnlyList<LineEdit> Drag(TimelineHit hit, double fromX, double toX, bool together, bool bypass = true)
    {
        if (_timeline is not { } timeline || Layout is not { } layout)
        {
            return [];
        }

        float delta = DragDelta(layout, hit, toX - fromX, false, bypass);

        switch (hit.Kind)
        {
            case TimelineHitKind.Bar:
            {
                TimelineBar bar = timeline.Bars[hit.Index];
                return TimelineEdits.MoveBar(timeline.Line, bar.Address, bar.Delay + delta, alone: !together);
            }

            case TimelineHitKind.BarEnd:
            {
                TimelineBar bar = timeline.Bars[hit.Index];
                return TimelineEdits.ResizeBar(timeline.Line, bar.Address, (bar.Duration ?? 0f) + delta) is { } resize ? [resize] : [];
            }

            default:
                return [];
        }
    }

    // 그리는 값과 놓을 때 기록할 값은 같은 계산을 쓴다. 근접 판정은 확대와 관계없이 6 DIP.
    internal float DragDelta(TimelineLayout layout, TimelineHit hit, double dx, bool duplicate, bool bypass)
    {
        if (hit.Kind is not (TimelineHitKind.Bar or TimelineHitKind.BarEnd) || dx == 0)
        {
            return 0;
        }

        TimelineBar bar = layout.Timeline.Bars[hit.Index];
        bool resize = hit.Kind == TimelineHitKind.BarEnd;
        float length = bar.Duration ?? 0;
        float basis = resize ? length : bar.Delay;
        float floor = resize || duplicate ? 0 : bar.Floor;
        float raw = (float)(dx / layout.PixelsPerSecond);
        float delta = raw;
        if (SnapToEdges && !bypass)
        {
            double nearest = 6 / layout.PixelsPerSecond;
            void Consider(float time)
            {
                void Match(float edge)
                {
                    float shift = time - edge;
                    float distance = Math.Abs(shift - raw);
                    if (distance < nearest && basis + shift >= floor - 0.0001f)
                    {
                        nearest = distance;
                        delta = shift;
                    }
                }

                if (!resize)
                {
                    Match(bar.Start);
                }
                Match(bar.Start + length);
            }

            foreach (var anchor in layout.Timeline.Anchors)
            {
                Consider(anchor.Open);
            }
            foreach (var other in layout.Timeline.Bars)
            {
                if (other.Address != bar.Address && _tracks.Contains(other.Kind))
                {
                    Consider(other.Start);
                    Consider(other.Start + (other.Duration ?? 0));
                }
            }
        }
        return TimelineEdits.Snap(Math.Max(floor, basis + delta)) - basis;
    }

    private void DrawDragTime(DrawingContext context, TimelineLayout layout, float delta)
    {
        if (_drag.Kind is not (TimelineHitKind.Bar or TimelineHitKind.BarEnd) || Math.Abs(_dragTo - _dragFrom) < ClickSlop)
        {
            return;
        }
        var bar = layout.Timeline.Bars[_drag.Index];
        float start = bar.Start + (_drag.Kind == TimelineHitKind.Bar ? delta : 0);
        string label = (DragCopy ? "복제 · " : "") + layout.Timeline.DisplayTime(start);
        if (bar.Duration is { } duration)
        {
            label += $" → {layout.Timeline.DisplayTime(bar.Start + duration + delta)}";
        }
        FormattedText text = new(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, 12, Palette.OnAccent);
        double x = Math.Clamp(_dragTo - text.Width / 2, TimelineLayout.LabelWidth, Math.Max(TimelineLayout.LabelWidth, Bounds.Width - text.Width - 12));
        double y = Math.Max(0, layout.BarRect(_drag.Index).Top - 22);
        context.DrawRectangle(Palette.PickedEdge, null, new Rect(x, y, text.Width + 12, 21), 3, 3);
        context.DrawText(text, new Point(x + 6, y + 2));
    }

    // ── 그리기 ──────────────────────────────────────────────────────────────

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        if (Layout is not { } layout)
        {
            return;
        }

        LineTimeline timeline = layout.Timeline;
        context.DrawRectangle(Back, null, new Rect(0, 0, Bounds.Width, layout.Height), 4, 4);

        // 왼쪽 이름 칸 — 넓혀서 굴려도 제자리다.
        foreach ((CommandKind kind, string name, double top) in layout.Rows)
        {
            bool grouped = _grouped.Contains(kind);
            string title = grouped ? CommandKinds.Label(kind) : TrackName(name);
            Text(context, grouped ? "▸" : "▾", new Point(4, top + 2), 12, Palette.Of(kind));
            using (context.PushClip(new Rect(17, top, TimelineLayout.LabelWidth - 19, TimelineLayout.LaneHeight)))
            {
                Text(context, title, new Point(17, top + 2), 12, Ink);
            }
        }

        // 시간 칸 — 보이는 자리 밖으로 넘친 것은 이름 칸에 그리지 않는다.
        using (context.PushClip(new Rect(TimelineLayout.LabelWidth, 0, Math.Max(0, Bounds.Width - TimelineLayout.LabelWidth), layout.Height)))
        {
            DrawRuler(context, layout);

            foreach (CommandKind kind in layout.Tracks)
            {
                (double top, double height) = layout.Track(kind);
                context.DrawRectangle(Lane, null, new Rect(TimelineLayout.LabelWidth, top, Bounds.Width - TimelineLayout.LabelWidth, height));
            }

            DrawRail(context, layout);

            // 앞 구간도 같은 축척이다. 기다림이 없으면 별도 시간을 만들지 않는다.
            if (timeline.DialogueStart > 0f)
            {
                double origin = Math.Min(layout.X(timeline.DialogueStart), Bounds.Width);
                if (origin > TimelineLayout.LabelWidth)
                {
                    using (context.PushOpacity(0.07))
                    {
                        context.DrawRectangle(Palette.PickedEdge, null, new Rect(TimelineLayout.LabelWidth, 0,
                            origin - TimelineLayout.LabelWidth, layout.Height));
                    }
                }
            }

            // 앵커의 세로줄 — 글에 걸린 것(어림)은 점선이다. 지금의 앵커는 밝게. 보이기만 한다(§2.22 R1).
            foreach (TimelineAnchor anchor in timeline.Anchors)
            {
                double x = layout.X(anchor.Open);
                bool current = anchor.Name == _anchor;
                bool origin = timeline.DialogueStart > 0f && anchor.Kind == LineAnchorKind.Start;
                Pen pen = new(current || origin ? Palette.PickedEdge : Rule, current || origin ? 1.5 : 1, anchor.Estimated ? DashStyle.Dash : null);
                context.DrawLine(pen, new Point(x, 0), new Point(x, layout.Height));
            }

            DrawAnchorPins(context, layout);
            DrawWordPin(context, layout);

            // 줄의 끝 — 넘김을 받는 때.
            double ready = layout.X(timeline.Ready);
            context.DrawLine(new Pen(Palette.Warning, 1.5), new Point(ready, 0), new Point(ready, layout.Height));

            float dragDelta = DragDelta(layout, _drag, _dragTo - _dragFrom, DragCopy, _bypassSnap);

            for (int i = 0; i < timeline.Bars.Count; i++)
            {
                DrawBar(context, layout, i, dragDelta);
            }

            DrawPlayhead(context, layout);
            DrawDragTime(context, layout, dragDelta);
        }
    }

    // 고른 낱말의 핀(§2.25) — 아직 앵커가 없어 점선으로 내리긋고, 핀은 칠한다(지금 고른 자리).
    private static void DrawWordPin(DrawingContext context, TimelineLayout layout)
    {
        if (layout.WordPin is not { } pin || layout.WordPinRect.Width <= 0)
        {
            return;
        }

        double x = layout.X(pin.Seconds);
        context.DrawLine(new Pen(Palette.PickedEdge, 1, DashStyle.Dash), new Point(x, 0), new Point(x, layout.Height));

        Rect box = layout.WordPinRect;
        context.DrawRectangle(Palette.PickedEdge, new Pen(Palette.PickedEdge, 1), box, 4, 4);
        Text(context, pin.Label, new Point(box.Left + 5, box.Top + 2), 12, Palette.OnAccent, Face);
    }

    // 바늘 — 눈금의 머리(아래로 향한 세모)와 끝까지 내리긋는 줄.
    private void DrawPlayhead(DrawingContext context, TimelineLayout layout)
    {
        if (_playhead is not { } seconds)
        {
            return;
        }

        double x = layout.X(seconds);
        context.DrawLine(new Pen(Palette.Playhead, 1.5), new Point(x, TimelineLayout.RulerHeight - 8), new Point(x, layout.Height));

        StreamGeometry head = new();

        using (StreamGeometryContext path = head.Open())
        {
            path.BeginFigure(new Point(x - 5, TimelineLayout.RulerHeight - 12), isFilled: true);
            path.LineTo(new Point(x + 5, TimelineLayout.RulerHeight - 12));
            path.LineTo(new Point(x, TimelineLayout.RulerHeight - 5));
            path.EndFigure(isClosed: true);
        }

        context.DrawGeometry(Palette.Playhead, null, head);
    }

    private void DrawRuler(DrawingContext context, TimelineLayout layout)
    {
        // 숫자의 간격 — 글자가 겹치지 않을 만큼 넓은 것 가운데 가장 촘촘한 것(프레임). 넓힐수록 촘촘해져 끝내 한 프레임마다 선다.
        double framePixels = layout.PixelsPerSecond / DurationToken.FramesPerSecond;
        int step = RulerStep(Unit == RulerUnit.Both ? framePixels / 2.2 : framePixels);
        if (Unit != RulerUnit.Frames && step is 5 or 10)
        {
            step = step == 5 ? 6 : 15;
        }
        while (step * framePixels < (Unit == RulerUnit.Both ? 100 : 44) && step < 10000000)
        {
            step *= 2;
        }
        var timeline = layout.Timeline;
        int first = (int)Math.Floor(timeline.FromDialogueStart(layout.ViewStart) * DurationToken.FramesPerSecond);
        int last = (int)Math.Ceiling(timeline.FromDialogueStart(layout.Seconds(Bounds.Width)) * DurationToken.FramesPerSecond);

        // 숫자 사이의 잔 눈금 — 프레임마다(촘촘하면 숫자 간격의 다섯째마다).
        int minor = framePixels >= 4 ? 1 : step % 5 == 0 && step / 5 * framePixels >= 4 ? step / 5 : step;

        for (int frame = first - first % minor; frame <= last; frame += minor)
        {
            double x = layout.X(timeline.DialogueStart + frame / DurationToken.FramesPerSecond);
            bool major = frame % step == 0;
            context.DrawLine(new Pen(Rule, 1), new Point(x, TimelineLayout.RulerHeight - (major ? 5 : 2)), new Point(x, TimelineLayout.RulerHeight));

            if (major)
            {
                string label = TickLabel(frame);
                FormattedText number = new(label, CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight, MonoFace, 10, frame == 0 ? Palette.PickedEdge : Palette.Faint);
                if (x >= TimelineLayout.LabelWidth && x + 2 + number.Width <= Bounds.Width)
                {
                    context.DrawText(number, new Point(x + 2, TimelineLayout.RulerHeight - 12));
                }
            }
        }
    }

    internal string TickLabel(int frame)
    {
        string seconds = (frame / DurationToken.FramesPerSecond).ToString("0.##", CultureInfo.InvariantCulture);
        return Unit switch
        {
            RulerUnit.Frames => frame.ToString(CultureInfo.InvariantCulture),
            RulerUnit.Both => $"{seconds}s ({frame}f)",
            _ => $"{seconds}s",
        };
    }

    /// <summary>눈금 숫자의 간격(프레임) — 숫자가 44 DIP 이상 떨어지는 것 가운데 가장 촘촘한 것.</summary>
    internal static int RulerStep(double framePixels)
    {
        int[] steps = [1, 2, 5, 10, 15, 30, 60, 150, 300];
        return steps.FirstOrDefault(s => s * framePixels >= 44, steps[^1]);
    }

    // 레일의 핀 — 누르면 그 앵커를 고른다. 지금의 앵커는 칠한다. 보이는 자리 밖의 핀은 서지 않는다.
    private void DrawAnchorPins(DrawingContext context, TimelineLayout layout)
    {
        for (int i = 0; i < layout.Timeline.Anchors.Count; i++)
        {
            TimelineAnchor anchor = layout.Timeline.Anchors[i];
            Rect box = layout.AnchorPin(i);

            if (box.Width <= 0)
            {
                continue;
            }
            bool current = anchor.Name == _anchor;

            context.DrawRectangle(current ? Palette.PickedEdge : Palette.Raised, new Pen(current ? Palette.PickedEdge : Rule, 1), box, 4, 4);
            Text(context, TimelineLayout.PinLabel(anchor), new Point(box.Left + 5, box.Top + 2), 12, current ? Palette.OnAccent : Ink, Face);
        }
    }

    // 레일 — 대사가 쳐지는 줄. 바탕과, 타자기가 치는 동안(첫 글자 ~ 끝)의 가는 띠. 대사 조각은 마우스를 올리면 뜬다(RailTipAt).
    private void DrawRail(DrawingContext context, TimelineLayout layout)
    {
        LineTimeline timeline = layout.Timeline;
        context.DrawRectangle(Lane, null, new Rect(TimelineLayout.LabelWidth, layout.RailTop, Math.Max(0, Bounds.Width - TimelineLayout.LabelWidth), layout.RailHeight), 3, 3);

        if (timeline.TypingEnd > timeline.TypingStart)
        {
            double y = layout.RailTop + layout.RailHeight / 2;
            context.DrawLine(new Pen(Palette.Faint, 3, lineCap: PenLineCap.Round), new Point(layout.X(timeline.TypingStart), y), new Point(layout.X(timeline.TypingEnd), y));
        }
    }

    private void DrawBar(DrawingContext context, TimelineLayout layout, int index, float dragDelta)
    {
        TimelineBar bar = layout.Timeline.Bars[index];
        Rect rect = layout.BarRect(index);

        if (rect.Width <= 0)
        {
            return;
        }

        float? shownDuration = bar.Duration;

        // 끄는 동안 — 몸을 끌면 통째로, 끝을 끌면 폭만 따라온다. 더 앞선 기다림보다 앞으로는 가지 않는다.
        if (_drag.Index == index && _drag.Kind == TimelineHitKind.Bar)
        {
            if (DragCopy)
            {
                context.DrawRectangle(Palette.Fill(bar.Kind), new Pen(Palette.Of(bar.Kind), 1), rect, 3, 3);
            }
            double shift = dragDelta * layout.PixelsPerSecond;
            rect = rect.Translate(new Vector(shift, 0));
        }
        else if (_drag.Index == index && _drag.Kind == TimelineHitKind.BarEnd)
        {
            shownDuration = Math.Max(0, (bar.Duration ?? 0) + dragDelta);
            rect = rect.WithWidth(shownDuration > 0 ? Math.Max(1, shownDuration.Value * layout.PixelsPerSecond) : TimelineLayout.PointWidth);
        }

        IBrush color = Palette.Of(bar.Kind);
        bool picked = _picked.Contains(bar.Address);
        bool muted = layout.Timeline.ObjectBars is { } targets && !targets.Contains(bar.Address);
        using var emphasis = context.PushOpacity(muted && !picked ? 0.32 : 1);
        Pen? outline = picked ? new Pen(Palette.PickedEdge, 1.5) : null;

        if (shownDuration is null or 0f)
        {
            // 즉시 실행하는 연출도 고정 폭으로 그린다. 오른쪽 끝으로 길이를 늘릴 수 있다.
            Point center = rect.Center;
            double half = rect.Height / 2;
            StreamGeometry diamond = new();

            using (StreamGeometryContext path = diamond.Open())
            {
                path.BeginFigure(new Point(rect.Left, center.Y), isFilled: true);
                path.LineTo(new Point(rect.Left + half, rect.Top));
                path.LineTo(new Point(rect.Left + 2 * half, center.Y));
                path.LineTo(new Point(rect.Left + half, rect.Bottom));
                path.EndFigure(isClosed: true);
            }

            context.DrawGeometry(color, outline, diamond);

            Rect room = layout.PointLabelRect(index).Translate(new Vector(rect.Left - layout.BarRect(index).Left, 0));
            double labelLeft = room.Left;

            using (context.PushClip(room))
            {
                Text(context, PointText(bar), new Point(labelLeft, rect.Top), 11, picked ? Palette.PickedEdge : color, Face);
            }

            return;
        }

        context.DrawRectangle(Palette.Fill(bar.Kind), outline, rect, 3, 3);
        context.DrawRectangle(color, null, new Rect(rect.Left, rect.Top, Math.Min(3, rect.Width), rect.Height), 1, 1);

        using (context.PushClip(rect))
        {
            string label = LabelOf(bar);
            string value = label == bar.Name ? TrackName(bar.Name) : label;
            string length = TimeText.Format(shownDuration.Value);
            string[] choices = label == bar.Name
                ? [$"{value} · {length}", value, length]
                : [$"{TrackName(bar.Name)} · {value} · {length}", $"{value} · {length}", value, value.Split(' ')[0]];
            if (IsBefore(bar) && bar.Start >= layout.Timeline.DialogueStart)
            {
                choices = [$"열리기 전 · {value} · {length}", $"열리기 전 · {value}", "열리기 전", .. choices];
            }
            double left = Math.Max(rect.Left, TimelineLayout.LabelWidth) + 4;
            double available = Math.Min(rect.Right, Bounds.Width) - left - 3;
            if (available > 6 && choices.FirstOrDefault(c => MeasureLabel(c) <= available) is { } caption)
            {
                Text(context, caption, new Point(left, rect.Top), 11, color, Face);
            }
        }
    }

    private static double MeasureLabel(string value)
        => Math.Ceiling(new FormattedText(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, 11, Ink).Width);

    private bool IsBefore(TimelineBar bar)
        => _timeline?.Anchors.Any(a => a.Kind == LineAnchorKind.Pre && a.Name == bar.Anchor) == true;

    private string PointText(TimelineBar bar)
    {
        string label = LabelOf(bar);
        string value = label == bar.Name ? TrackName(bar.Name) : label;
        return IsBefore(bar) ? $"열리기 전 · {value}" : value;
    }

    internal static string TrackName(string name) => name switch
    {
        "shot_dolly" => "돌리", "shot_track" => "트랙", "shot_zoom" => "줌", "shot_pan" => "팬",
        "shot_focus" => "초점", "shot_roll" => "롤", "shot_shake" => "흔들기",
        "shot_reset" => "샷 초기화", "shot_reset_all" => "전체 초기화",
        "face" => "표정 변경", "face_swap" => "표정 전환", "motion" => "모션", "pose" => "포즈",
        "left" => "왼쪽 배치", "right" => "오른쪽 배치", "up" => "위로", "down" => "아래로",
        "place" => "배치", "depth" => "깊이", "mirror" => "뒤집기",
        "fade_in" => "등장", "fade_out" => "퇴장", "fade" => "투명도",
        "char_move_to" => "이동", "char_scale_to" => "크기 변경", "char_rotate_to" => "회전",
        "char_visual_clear" => "효과 해제", "bg_sprite" => "배경 변경", "bg_move" => "배경 이동",
        "bg_fade_in" => "배경 등장", "bg_fade_out" => "배경 퇴장", "bg_scale" => "배경 확대",
        "screen_cover" => "화면 덮기", "screen_cover_clear" => "덮기 해제",
        "screen_bars" => "화면 띠", "screen_bars_clear" => "띠 해제",
        "screen_flash" => "섬광", "screen_flash_clear" => "섬광 해제",
        "emoji" => "이모지", "emoji_off" => "이모지 끄기",
        _ => name,
    };

    /// <summary>막대 옆에 쓸 글 — 핵심 값이 있으면 그것, 없으면 커맨드 이름.</summary>
    internal string LabelOf(TimelineBar bar) => _labels.TryGetValue(bar.Address, out string? label) ? label : bar.Name;

    /// <summary>지금 칠해진 앵커.</summary>
    internal string? CurrentAnchor => _anchor;

    private static void Text(DrawingContext context, string text, Point origin, double size, IBrush brush, Typeface? face = null)
        => context.DrawText(
            new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face ?? Face, size, brush), origin);
}
