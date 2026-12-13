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
    private static readonly Typeface Face = new(FontFamily.Default);
    private static readonly Typeface MonoFace = new(Palette.Mono);

    private LineTimeline? _timeline;
    private IReadOnlyList<CommandKind> _tracks = [];
    private IReadOnlySet<CommandAddress> _picked = new HashSet<CommandAddress>();
    private string? _anchor;
    private IReadOnlyDictionary<CommandAddress, string> _labels = new Dictionary<CommandAddress, string>();
    private (float Seconds, string Label)? _wordPin;

    // 점 옆 글이 길면 이만큼에서 자른다 — 고른 점은 다 보인다. 전체는 마우스를 올리면 툴팁으로.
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

    /// <summary>막대를 눌렀다 — 그 커맨드를 고른다(Ctrl · Shift면 여럿).</summary>
    public event Action<CommandAddress, KeyModifiers>? BarPicked;

    /// <summary>앵커의 이름 딱지를 눌렀다 — 그 앵커를 고른다. 파일은 바뀌지 않는다.</summary>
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
        InvalidateVisual();
    }

    /// <summary>지금의 자리 셈. 보일 줄이 없으면 null.</summary>
    internal TimelineLayout? Layout
        => _timeline is null ? null : new TimelineLayout(_timeline, _tracks, Bounds.Width > 0 ? Bounds.Width : double.IsNaN(Width) ? DefaultWidth : Width, _zoom, _viewStart, _wordPin);

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_timeline is null)
        {
            return default;
        }

        // 폭이 끝없는 자리라면 정한 폭(Width), 없으면 기본 폭. 넓히기는 폭을 늘리지 않는다 — 배수로 셈한다.
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width : double.IsNaN(Width) ? DefaultWidth : Width;
        return new Size(width, new TimelineLayout(_timeline, _tracks, width, _zoom, _viewStart, _wordPin).Height);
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
            InvalidateVisual();
            return;
        }

        TimelineHit hit = Layout?.HitTest(point) ?? TimelineHit.None;
        bool onRuler = point.Y < TimelineLayout.RulerHeight && point.X >= TimelineLayout.LabelWidth;
        Cursor = onRuler ? new Cursor(StandardCursorType.SizeWestEast) : hit.Kind switch
        {
            TimelineHitKind.Bar or TimelineHitKind.AnchorName => new Cursor(StandardCursorType.Hand),
            TimelineHitKind.BarEnd => new Cursor(StandardCursorType.SizeWestEast),
            _ => Cursor.Default,
        };

        // 마우스를 올린 것의 전체 — 점 옆 글이 잘렸어도 여기서 다 본다. 눈금 위면 그 자리의 프레임과 초.
        string? tip = TipOf(hit) ?? WordPinTipAt(point) ?? RulerTipAt(point) ?? RailTipAt(point);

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
                return $"{bar.Name}{value} — {bar.Anchor}에서 {TimeText.Format(bar.Start)}에 시작{length}{(bar.Estimated ? " · 어림" : string.Empty)}";
            }

            case TimelineHitKind.AnchorName:
            {
                TimelineAnchor anchor = timeline.Anchors[hit.Index];
                string text = anchor.Text.Trim().Length > 0 ? $" · 「{anchor.Text.Trim()}」" : string.Empty;
                return $"앵커 {anchor.Name} — {TimeText.Format(anchor.Open)}에 열린다{(anchor.Estimated ? "(글의 속도로 셈한 어림)" : string.Empty)}{text} · 누르면 고른다";
            }

            default:
                return null;
        }
    }

    /// <summary>고른 낱말의 핀 위면 그 설명. 아니면 null.</summary>
    internal string? WordPinTipAt(Point point)
        => Layout is { WordPin: { } pin } layout && layout.WordPinRect.Width > 0 && layout.WordPinRect.Contains(point)
            ? $"「{pin.Label}」 — {TimeText.Format(pin.Seconds)}쯤 드러난다(글의 속도로 셈한 어림) · 「…에 연출 추가」로 여기에 넣는다"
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

        float seconds = TimelineEdits.Snap(layout.Seconds(point.X));
        int frame = (int)Math.Round(seconds * DurationToken.FramesPerSecond);
        return $"{frame}프레임 · {seconds.ToString("0.##", CultureInfo.InvariantCulture)}초 — 눈금은 프레임(초당 {DurationToken.FramesPerSecond:0})";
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
            else if (drag.Kind == TimelineHitKind.AnchorName)
            {
                AnchorPicked?.Invoke(_timeline.Anchors[drag.Index].Name);
            }

            InvalidateVisual();
            return;
        }

        IReadOnlyList<LineEdit> edits = Drag(drag, _dragFrom, _dragTo, _dragTogether);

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
        float seconds = Math.Min(TimelineEdits.Snap(layout.Seconds(x)), layout.Span);
        _playhead = seconds;
        InvalidateVisual();
        Scrubbed?.Invoke(seconds);
    }

    /// <summary>
    /// 잡은 것을 가로로 끌었을 때의 조작 — 놓을 때 이것이 고쳐진다. 바뀌는 것이 없으면 빈 목록.
    /// <paramref name="together"/>이면 막대를 옮길 때 뒤의 커맨드가 함께 움직인다(Shift).
    /// </summary>
    internal IReadOnlyList<LineEdit> Drag(TimelineHit hit, double fromX, double toX, bool together)
    {
        if (_timeline is not { } timeline || Layout is not { } layout)
        {
            return [];
        }

        float delta = (float)((toX - fromX) / layout.PixelsPerSecond);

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
        foreach (CommandKind kind in layout.Tracks)
        {
            (double top, double height) = layout.Track(kind);
            context.DrawEllipse(Palette.Of(kind), null, new Point(10, top + height / 2), 3.5, 3.5);
            Text(context, CommandKinds.Label(kind), new Point(20, top + height / 2 - 8), 11, Ink);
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

            // 앵커의 세로줄 — 글에 걸린 것(어림)은 점선이다. 지금의 앵커는 밝게. 보이기만 한다(§2.22 R1).
            foreach (TimelineAnchor anchor in timeline.Anchors)
            {
                double x = layout.X(anchor.Open);
                bool current = anchor.Name == _anchor;
                Pen pen = new(current ? Palette.PickedEdge : Rule, current ? 1.5 : 1, anchor.Estimated ? DashStyle.Dash : null);
                context.DrawLine(pen, new Point(x, 0), new Point(x, layout.Height));
            }

            DrawAnchorChips(context, layout);
            DrawWordPin(context, layout);

            // 줄의 끝 — 넘김을 받는 때.
            double ready = layout.X(timeline.Ready);
            context.DrawLine(new Pen(Palette.Warning, 1.5), new Point(ready, 0), new Point(ready, layout.Height));

            float dragDelta = (float)((_dragTo - _dragFrom) / layout.PixelsPerSecond);

            for (int i = 0; i < timeline.Bars.Count; i++)
            {
                DrawBar(context, layout, i, dragDelta);
            }

            DrawPlayhead(context, layout);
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

        Rect chip = layout.WordPinRect;
        context.DrawRectangle(Palette.PickedEdge, new Pen(Palette.PickedEdge, 1), chip, 4, 4);
        Text(context, pin.Label, new Point(chip.Left + 5, chip.Top + 2), 11, Palette.Strong, MonoFace);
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
        int step = RulerStep(framePixels);
        int first = (int)Math.Floor(layout.ViewStart * DurationToken.FramesPerSecond);
        int last = (int)Math.Ceiling(layout.Seconds(Bounds.Width) * DurationToken.FramesPerSecond);

        // 숫자 사이의 잔 눈금 — 프레임마다(촘촘하면 숫자 간격의 다섯째마다).
        int minor = framePixels >= 4 ? 1 : step % 5 == 0 && step / 5 * framePixels >= 4 ? step / 5 : step;

        for (int frame = first - first % minor; frame <= last; frame += minor)
        {
            double x = layout.X(frame / DurationToken.FramesPerSecond);
            bool major = frame % step == 0;
            context.DrawLine(new Pen(Rule, 1), new Point(x, TimelineLayout.RulerHeight - (major ? 5 : 2)), new Point(x, TimelineLayout.RulerHeight));

            if (major)
            {
                Text(context, frame.ToString(CultureInfo.InvariantCulture), new Point(x + 2, TimelineLayout.RulerHeight - 12), 9, Palette.Faint, MonoFace);
            }
        }
    }

    /// <summary>눈금 숫자의 간격(프레임) — 숫자가 44 DIP 이상 떨어지는 것 가운데 가장 촘촘한 것.</summary>
    internal static int RulerStep(double framePixels)
    {
        int[] steps = [1, 2, 5, 10, 15, 30, 60, 150, 300];
        return steps.FirstOrDefault(s => s * framePixels >= 44, steps[^1]);
    }

    // 레일의 핀 — 누르면 그 앵커를 고른다. 지금의 앵커는 칠한다. 보이는 자리 밖의 핀은 서지 않는다.
    private void DrawAnchorChips(DrawingContext context, TimelineLayout layout)
    {
        for (int i = 0; i < layout.Timeline.Anchors.Count; i++)
        {
            TimelineAnchor anchor = layout.Timeline.Anchors[i];
            Rect chip = layout.AnchorChip(i);

            if (chip.Width <= 0)
            {
                continue;
            }
            bool current = anchor.Name == _anchor;

            context.DrawRectangle(current ? Palette.PickedEdge : Palette.Raised, new Pen(current ? Palette.PickedEdge : Rule, 1), chip, 4, 4);
            Text(context, TimelineLayout.PinLabel(anchor), new Point(chip.Left + 5, chip.Top + 2), 11, current ? Palette.Strong : Ink, MonoFace);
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

        // 끄는 동안 — 몸을 끌면 통째로, 끝을 끌면 폭만 따라온다. 더 앞선 기다림보다 앞으로는 가지 않는다.
        if (_drag.Index == index && _drag.Kind == TimelineHitKind.Bar)
        {
            double shift = Math.Max(dragDelta, bar.Floor - bar.Delay) * layout.PixelsPerSecond;
            rect = rect.Translate(new Vector(shift, 0));
        }
        else if (_drag.Index == index && _drag.Kind == TimelineHitKind.BarEnd)
        {
            rect = rect.WithWidth(Math.Max(TimelineLayout.PointWidth, rect.Width + dragDelta * layout.PixelsPerSecond));
        }

        IBrush color = Palette.Of(bar.Kind);
        bool picked = _picked.Contains(bar.Address);
        Pen? outline = picked ? new Pen(Palette.Strong, 1.5) : null;

        if (bar.Duration is null)
        {
            // 길이를 모른다 — 점(마름모)으로.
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

            // 점 옆에 핵심 값(「dain 04」) — 길면 자른다. 고른 점은 다 보인다. 길이를 모르니 막대처럼 늘리지 않는다.
            double labelLeft = rect.Left + 2 * half + 3;
            Rect room = new(labelLeft, rect.Top - 1, picked ? Bounds.Width : PointLabelMax, rect.Height + 2);

            using (context.PushClip(room))
            {
                Text(context, LabelOf(bar), new Point(labelLeft, rect.Top), 10, picked ? Palette.Strong : Ink, MonoFace);
            }

            return;
        }

        context.DrawRectangle(color, outline, rect, 3, 3);

        using (context.PushClip(rect))
        {
            string value = _labels.TryGetValue(bar.Address, out string? label) && label != bar.Name ? $"{bar.Name} {label}" : bar.Name;
            Text(context, value, new Point(rect.Left + 4, rect.Top), 10, Palette.OnColor, MonoFace);
        }
    }

    /// <summary>막대 옆에 쓸 글 — 핵심 값이 있으면 그것, 없으면 커맨드 이름.</summary>
    internal string LabelOf(TimelineBar bar) => _labels.TryGetValue(bar.Address, out string? label) ? label : bar.Name;

    /// <summary>지금 칠해진 앵커.</summary>
    internal string? CurrentAnchor => _anchor;

    private static void Text(DrawingContext context, string text, Point origin, double size, IBrush brush, Typeface? face = null)
        => context.DrawText(
            new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face ?? Face, size, brush), origin);
}
