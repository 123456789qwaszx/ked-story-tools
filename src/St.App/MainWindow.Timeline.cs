using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// 타임라인(K4-4) — 고른 줄을 가로로 편다. 계산해서 보여 주는 면이다(docs/PLAN.md §4.6 · §6):
/// 기준 속도의 보통 재생에서만 참이고, 글이 있는 구간은 타자기 속도로 셈한 어림이다.
/// 끌어 고친 것은 지연 · 길이의 조작이 되어 놓을 때 한 번 파일에 쓰인다. 간격은 끌지 않는다(§2.22 R1).
/// 넓히고 좁히기는 영상 편집 툴처럼(§2.22 R2) — 보이는 −/＋ · 맞춤, Ctrl+휠은 마우스 자리를 기준으로, Shift+휠과 아래 막대로 가로로 굴린다.
/// </summary>
public partial class MainWindow
{
    // Ctrl+휠 한 칸 · −/＋ 한 번에 넓히는 배수.
    private const double ZoomStep = 1.25;
    private const double ButtonZoomStep = 1.5;

    private readonly TimelineView _timeline = new();

    // 세로로만 굴린다 — 가로는 넓힌 배수와 아래의 막대(_timelinePan)로 본다. 그래야 이름 칸 · 앵커 고르기가 제자리에 남는다.
    private readonly ScrollViewer _timelineScroll = new()
    {
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
    };

    private readonly Avalonia.Controls.Primitives.ScrollBar _timelinePan = new()
    {
        Orientation = Orientation.Horizontal,
        Visibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
        Margin = new Thickness(TimelineLayout.LabelWidth, 2, TimelineLayout.RightMargin, 0),
        AllowAutoHide = false,
    };
    private bool _syncingPan;

    // 눈금 왼쪽의 넓히기 단추 — 이름 칸 위라 굴려도 제자리다.
    private readonly Button _zoomOut = new() { Content = "−" };
    private readonly Button _zoomIn = new() { Content = "＋" };
    private readonly Button _zoomFit = new() { Content = "맞춤" };

    // 넓힌 채로 줄을 바꾸면 처음(0초)부터 보인다 — 어느 줄을 보고 있었는지.
    private string? _viewLine;

    /// <summary>타임라인을 가로로 넓힌 배수 — 1이면 가운데의 폭에 꼭 맞는다.</summary>
    internal double TimelineZoom => _timeline.Zoom;

    /// <summary>타임라인의 시간 칸 왼쪽 끝에 보이는 시각(초).</summary>
    internal float TimelineViewStart => _timeline.Layout?.ViewStart ?? 0f;

    /// <summary>가로로 굴리는 막대가 보이는가 — 넓혔을 때만.</summary>
    internal bool TimelinePanShown => _timelinePan.IsVisible;

    /// <summary>넓히기 단추 — 시험이 누른다.</summary>
    internal Button ZoomInButton => _zoomIn;

    internal Button ZoomOutButton => _zoomOut;

    internal Button ZoomFitButton => _zoomFit;
    private readonly MotionCurveView _curves = new();
    private readonly Dictionary<string, MotionLibrary> _motions = new(StringComparer.Ordinal);

    /// <summary>타임라인 아래에 커브를 펴 보인 모션 — 고른 커맨드가 아는 모션을 가리킬 때. 아니면 null.</summary>
    internal MotionEntry? ShownMotion { get; private set; }

    /// <summary>가운데에 펴 보인 줄의 타임라인. 고른 줄이 없으면 null.</summary>
    internal LineTimeline? ShownTimeline { get; private set; }

    /// <summary>타임라인이 쓰는 타자기의 속도(초당 글자 수) — 이 대본의 것.</summary>
    internal float TypewriterSpeed => _session is null ? St.Authoring.Settings.ToolSettings.DefaultTypewriterSpeed : _settings.TypewriterSpeedFor(_session.Root);

    // ── 가운데 아래에 고정된 타임라인(구현안 1단계) ─────────────────────────────
    // 대사를 굴려도 시간축이 시야에 남는다. 컨트롤과 입력의 이음은 창마다 한 번만 짓고(BuildTimelinePanel),
    // 줄을 바꾸거나 커맨드를 골라도 다른 부모에 다시 붙이지 않는다 — 데이터만 갈아 넣는다(RefreshTimeline).

    /// <summary>처음 펼친 높이(DIP).</summary>
    internal const double DefaultTimelineHeight = 220;

    /// <summary>펼친 타임라인의 최소 높이 — 머리와 눈금 · 트랙 한둘.</summary>
    internal const double TimelineMin = 132;

    /// <summary>타임라인을 펼쳐도 위의 대사 칸이 남기는 최소 높이 — 대사가 두 줄은 보인다.</summary>
    internal const double ScriptMin = 96;

    private readonly Button _timelineFold = new() { Classes = { "small" }, FontWeight = Avalonia.Media.FontWeight.SemiBold };
    private readonly TextBlock _timelineCaption = new() { FontSize = 11, Foreground = Palette.Faint, VerticalAlignment = VerticalAlignment.Center, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
    private readonly TextBox _speed = new() { Width = 48, FontSize = 12, Padding = new Thickness(4, 1), MinWidth = 0, MinHeight = 24, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _speedRow = new() { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(8, 0, 0, 0) };
    private readonly TextBlock _motionCaption = new() { FontSize = 11, Foreground = Palette.Dim, TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(0, 4, 0, 0) };
    private readonly GridSplitter _timelineSplitter = new() { ResizeDirection = GridResizeDirection.Rows, Height = 4, Background = Avalonia.Media.Brushes.Transparent };
    private Grid? _centerGrid;

    // 대사 줄 왼쪽의 앵커 고르기(§2.19) — 줄의 모든 앵커(빈 것도). 고른 커맨드의 앵커, 없으면 고른 앵커를 보인다.
    private readonly ComboBox _anchorPicker = new()
    {
        Classes = { "anchor" },
        FontSize = 11,
        MinHeight = 0,
        Height = TimelineLayout.PinHeight - 2,
        Width = TimelineLayout.LabelWidth - 8,
        Padding = new Thickness(5, 0, 0, 0),
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(4, 0, 0, 0),
    };
    private bool _syncingAnchorPicker;

    /// <summary>
    /// 앵커 고르기의 한 줄(§2.24) — 낱말로 부른다: 「시작」 · 「손님이」 · 「끝」. <paramref name="Name"/>은 그 앵커(없는 낱말이면 null),
    /// <paramref name="Word"/>는 아직 연출이 없는 낱말의 차례(앵커면 null). <paramref name="Empty"/>면 연출이 없다(흐리게).
    /// </summary>
    internal sealed record AnchorChoice(string? Name, string Label, bool Empty, int? Word = null)
    {
        public override string ToString() => Label;
    }
    private double _timelineHeight = DefaultTimelineHeight;

    private const string TimelineHelp = "Alt+끌기 복제 · Ctrl을 누르는 동안 자동 맞춤 해제 · ←/→ 한 프레임 이동 · 왼쪽 트랙 이름을 누르면 종류별로 묶거나 동작별로 펼친다 · 막대를 옆으로 끌면 지연(그 막대만 — Shift를 누르면 뒤의 커맨드도 함께) · 오른쪽 끝을 끌면 길이 · 간격(세로줄 · 노란 줄)은 끌지 않는다 — 앵커를 골라 속성 창에서 · −/＋/맞춤 또는 Ctrl+굴리기로 넓히고 좁힌다(마우스 자리를 기준으로) · Shift+굴리기와 아래 막대로 가로로 · 그냥 굴리면 위아래로";

    /// <summary>타임라인을 접어 두었는가 — 머리(이름 · 펼치기)만 남는다.</summary>
    internal bool TimelineCollapsed { get; private set; }

    /// <summary>마지막으로 펼친 높이 — 접어 두어도 남는다. 창이 낮으면 그보다 낮게 보일 수 있다.</summary>
    internal double TimelineHeight => _timelineHeight;

    /// <summary>타임라인 칸이 실제로 그려진 높이.</summary>
    internal double TimelineShownHeight => _centerGrid?.RowDefinitions[3].ActualHeight ?? 0;

    /// <summary>타임라인 칸 — 시험이 그 자리와 부모를 본다.</summary>
    internal Control TimelineHost => _timelineScroll;

    /// <summary>가운데의 대사 칸(굴리는 자리) — 시험이 굴린다.</summary>
    internal ScrollViewer LineScroll { get; } = new() { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };

    /// <summary>고친 횟수(되돌리기도 센다) — 시험이 파일에 몇 번 썼는지 본다.</summary>
    internal int EditRevision => _session?.Revision ?? 0;

    /// <summary>앵커 고르기에 선 것 — 이름(「시작」 · 「손님이」). 없으면 null.</summary>
    internal string? TimelineAnchorChoice => (_anchorPicker.SelectedItem as AnchorChoice)?.Label;

    /// <summary>앵커 고르기의 줄들.</summary>
    internal IReadOnlyList<AnchorChoice> TimelineAnchorChoices => (_anchorPicker.ItemsSource as IReadOnlyList<AnchorChoice>) ?? [];

    /// <summary>앵커 고르기에서 그 줄(이름 「손님이」, 또는 앵커 「a」)을 고른 것과 같다. 없으면 false.</summary>
    internal bool ChooseTimelineAnchor(string name)
    {
        AnchorChoice? choice = TimelineAnchorChoices.FirstOrDefault(c => c.Label == name) ?? TimelineAnchorChoices.FirstOrDefault(c => c.Name == name);
        _anchorPicker.SelectedItem = choice;
        return choice is not null;
    }

    /// <summary>타임라인에 선 트랙 — 위에서부터.</summary>
    internal IReadOnlyList<CommandKind> TimelineTracks => _timeline.Layout?.Tracks ?? [];

    /// <summary>타임라인에 칠해진 앵커.</summary>
    internal string? TimelineAnchorShown => _timeline.CurrentAnchor;

    /// <summary>그 커맨드의 막대 옆에 쓴 글.</summary>
    internal string? TimelineLabelOf(string address)
        => ShownTimeline is { } timeline && CommandAddress.TryParse(address, out CommandAddress parsed, out _)
           && timeline.Bars.FirstOrDefault(b => b.Address == parsed) is { } bar ? _timeline.LabelOf(bar) : null;

    /// <summary>그 앵커의 핀이 레일 위에 선 자리. 없으면(빈 앵커) null.</summary>
    internal Rect? AnchorPinOf(string name)
    {
        if (ShownTimeline is not { } timeline || _timeline.Layout is not { } layout)
        {
            return null;
        }

        int index = timeline.Anchors.ToList().FindIndex(a => a.Name == name);
        return index < 0 ? null : layout.AnchorPin(index);
    }

    /// <summary>타임라인 위의 가름대 — 시험이 끈다.</summary>
    internal GridSplitter TimelineSplitter => _timelineSplitter;

    /// <summary>타임라인의 그림 — 시험이 그 위를 누르고 끈다.</summary>
    internal Control TimelineCanvas => _timeline;

    /// <summary>그 커맨드의 막대가 그림 위에 선 자리. 없으면 null.</summary>
    internal Rect? BarRectOf(string address)
    {
        if (ShownTimeline is not { } timeline || _timeline.Layout is not { } layout || !CommandAddress.TryParse(address, out CommandAddress parsed, out _))
        {
            return null;
        }

        int index = timeline.Bars.ToList().FindIndex(b => b.Address == parsed);
        return index < 0 ? null : layout.BarRect(index);
    }

    /// <summary>가운데 칸 — 머리 · 대사 칸 · 가름대 · 타임라인을 위에서부터 쌓는다.</summary>
    private Grid BuildCenter(Control bar)
    {
        LineScroll.Content = _lineHost;

        Grid grid = new() { RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto") };
        grid.RowDefinitions[1].MinHeight = ScriptMin;
        Grid.SetRow(bar, 0);
        var fields = BuildLineAndFields();
        Grid.SetRow(fields, 1);
        Grid.SetRow(_timelineSplitter, 2);

        Control panel = BuildBottomDock(BuildTimelinePanel());
        Grid.SetRow(panel, 3);
        grid.Children.Add(bar);
        grid.Children.Add(fields);
        grid.Children.Add(_timelineSplitter);
        grid.Children.Add(panel);

        // 가름대를 놓으면 그 높이를 기억한다 — 위의 대사 칸은 남은 자리를 받는다.
        _timelineSplitter.DragCompleted += (_, _) =>
        {
            _timelineHeight = Math.Max(TimelineMin, Math.Round(grid.RowDefinitions[3].ActualHeight));
            ApplyTimelineRow();
        };
        grid.SizeChanged += (_, _) => ApplyTimelineRow();

        _centerGrid = grid;
        ApplyTimelineRow();
        return grid;
    }

    // 창마다 한 번 — 컨트롤을 짓고 입력을 잇는다.
    private Control BuildTimelinePanel()
    {
        _timeline.BarPicked += PickCommand;
        _timeline.DuplicateRequested += (address, delay) => DuplicatePicked(address, delay);
        _timeline.AnchorPicked += OpenStep;
        _timeline.Edited += OnTimelineEdited;
        BuildPlayhead();
        _timeline.SizeChanged += (_, _) => PlaceAnchorPicker();

        // 앵커 고르기 — 대사의 낱말(§2.24). 연출이 없는 낱말은 흐리다.
        _anchorPicker.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<AnchorChoice>(
            (choice, _) => new TextBlock { Text = choice?.Label, FontSize = 11, Foreground = choice?.Empty == true ? Palette.Faint : Palette.Strong });
        _anchorPicker.SelectionBoxItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<AnchorChoice>(
            (choice, _) => new TextBlock { Text = choice?.Label, FontSize = 11, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis });
        _anchorPicker.SelectionChanged += (_, _) =>
        {
            if (_syncingAnchorPicker || _anchorPicker.SelectedItem is not AnchorChoice choice)
            {
                return;
            }

            if (choice.Name is { } name)
            {
                PickStep(name);
            }
            else if (choice.Word is { } word)
            {
                PickWord(word);
            }
        };
        ToolTip.SetTip(_anchorPicker, "앵커 — 대사의 낱말. 고르면 거기에 연출을 더한다(「…에 연출 추가」). 커맨드를 고르면 그 커맨드의 앵커가 선다. 흐린 것은 아직 연출이 없다");

        StackPanel zoomBar = new()
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(3, 6, 0, 0),
        };

        foreach (Button button in new[] { _zoomOut, _zoomIn, _zoomFit })
        {
            button.Classes.Add("zoom");
            button.MinWidth = 28;
            button.MinHeight = 26;
            zoomBar.Children.Add(button);
        }

        _zoomOut.Click += (_, _) => ZoomTimelineCenter(TimelineZoom / ButtonZoomStep);
        _zoomIn.Click += (_, _) => ZoomTimelineCenter(TimelineZoom * ButtonZoomStep);
        _zoomFit.Click += (_, _) => SetTimelineView(1, 0f);
        Avalonia.Automation.AutomationProperties.SetName(_zoomOut, "타임라인 축소");
        Avalonia.Automation.AutomationProperties.SetName(_zoomIn, "타임라인 확대");
        ToolTip.SetTip(_zoomOut, "좁힌다 — Ctrl을 누르고 아래로 굴려도 된다");
        ToolTip.SetTip(_zoomIn, "넓힌다(가운데를 기준으로) — Ctrl을 누르고 굴리면 마우스 자리를 기준으로. 넓힐수록 프레임 눈금이 촘촘해진다");
        ToolTip.SetTip(_zoomFit, "줄 전체를 폭에 맞춘다");

        _timelinePan.PropertyChanged += (_, e) =>
        {
            if (e.Property == Avalonia.Controls.Primitives.RangeBase.ValueProperty && !_syncingPan)
            {
                PanTimelineTo((float)_timelinePan.Value);
            }
        };

        _timelineScroll.Content = new StackPanel { Spacing = 2, Children = { new Panel { Children = { _timeline, _anchorPicker, zoomBar } }, _curves } };
        _timelineScroll.SizeChanged += (_, _) =>
        {
            SyncTimelinePan();
            _revealTrack = true;
        };
        _timelineScroll.LayoutUpdated += (_, _) => RevealPickedTrack();

        // Ctrl을 누르고 굴리면 마우스 자리를 기준으로 넓히고 좁힌다, Shift를 누르거나 옆으로 굴리면 가로로 —
        // 구르는 자리가 먼저 받기 전에 잡는다. 그냥 굴리면 위아래로 간다.
        _timelineScroll.AddHandler(PointerWheelChangedEvent, (_, e) =>
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                ZoomTimelineAt(TimelineZoom * Math.Pow(ZoomStep, e.Delta.Y), e.GetPosition(_timeline).X);
                e.Handled = true;
            }
            else if (TimelineZoom > 1 && (e.KeyModifiers.HasFlag(KeyModifiers.Shift) || Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y)))
            {
                double delta = Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y) ? e.Delta.X : e.Delta.Y;
                PanTimelineTo(TimelineViewStart - (float)(delta * (_timeline.Layout?.VisibleSeconds ?? 0f) * 0.1));
                e.Handled = true;
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        _speed.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && float.TryParse(_speed.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value))
            {
                SetTypewriterSpeed(value);
                e.Handled = true;
            }
        };
        ToolTip.SetTip(_speed, "타자기의 기준 속도(초당 글자 수) — 글이 쳐지는 구간의 어림에 쓴다. 적고 Enter. 이 대본에 기억해 둔다");

        Button help = BuildTimingOptions();
        ToolTip.SetTip(help, "대사 시작이 0입니다. 음수는 대사창이 열리기 전입니다.\n눈금 단위 · 스냅 설정\n" + TimelineHelp);
        // 좁은 창에서도 넘치지 않게 짧게 — 「[20] 자/초」. 뜻은 칸의 툴팁에(§2.21 W3).
        _speedRow.Children.Add(_speed);
        _speedRow.Children.Add(new TextBlock { Text = "자/초", FontSize = 11, Foreground = Palette.Faint, VerticalAlignment = VerticalAlignment.Center });
        _speedRow.Children.Add(help);

        _timelineFold.Click += (_, _) => SetTimelineCollapsed(!TimelineCollapsed);
        ToolTip.SetTip(_timelineCaption, "기준 속도의 보통 재생에서만 참이다 — 점선의 앵커와 그 뒤는 글의 속도로 셈한 어림");

        DockPanel head = new() { LastChildFill = true, Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(_timingPlay, Dock.Left);
        DockPanel.SetDock(_liveButton, Dock.Left);
        DockPanel.SetDock(_addLink, Dock.Left);
        DockPanel.SetDock(_speedRow, Dock.Right);
        _timelineCaption.Margin = new Thickness(8, 0, 0, 0);
        _addLink.Margin = new Thickness(8, 0, 0, 0);
        _addLink.IsVisible = false;
        _addLink.Click += (_, _) => OpenAdd();
        _bodyAddLink.Click += (_, _) => OpenAdd();
        head.Children.Add(_timingPlay);
        head.Children.Add(_liveButton);
        // 고른 낱말이 길어도 속도 입력 칸의 폭을 먼저 확보한다.
        head.Children.Add(_speedRow);
        head.Children.Add(_addLink);
        // 남은 폭이 좁으면 잘린 설명 대신 타임라인 단추의 풍선 글에서 본다.
        Border captionSlot = new() { Child = _timelineCaption };
        captionSlot.SizeChanged += (_, e) => _timelineCaption.IsVisible = e.NewSize.Width >= 110;
        head.Children.Add(captionSlot);
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(_liveNote, Dock.Top);
        DockPanel.SetDock(_motionCaption, Dock.Bottom);
        DockPanel.SetDock(_timelinePan, Dock.Bottom);

        RefreshTimelineHead();

        return new Border
        {
            Padding = new Thickness(16, 2, 16, 6),
            Background = Palette.Panel,
            Child = new DockPanel { Children = { head, _liveNote, _motionCaption, _timelinePan, _timelineScroll } },
        };
    }

    private Button BuildTimingOptions()
    {
        Button button = new() { Classes = { "small" }, Margin = new Thickness(4, 0, 0, 0) };
        _timeline.SnapToEdges = _settings.SnapToEdges;
        void Choose(TimelineView.RulerUnit unit)
        {
            _timeline.Unit = unit;
            button.Content = unit switch
            {
                TimelineView.RulerUnit.Frames => "f ▾",
                TimelineView.RulerUnit.Both => "s/f ▾",
                _ => "초 ▾",
            };
            _timeline.InvalidateVisual();
        }

        Choose(Enum.TryParse<TimelineView.RulerUnit>(_settings.TimelineUnit, out var initial) ? initial : default);
        MenuFlyout menu = new();
        foreach (var unit in Enum.GetValues<TimelineView.RulerUnit>())
        {
            MenuItem item = new() { Header = unit switch
            {
                TimelineView.RulerUnit.Frames => "프레임",
                TimelineView.RulerUnit.Both => "초 + 프레임",
                _ => "초",
            } };
            item.Click += (_, _) =>
            {
                Choose(unit);
                _settings.TimelineUnit = unit.ToString();
                _settings.Save(_settingsPath);
            };
            menu.Items.Add(item);
        }
        MenuItem snap = new()
        {
            Header = "앵커와 막대에 맞추기",
            ToggleType = MenuItemToggleType.CheckBox, IsChecked = _settings.SnapToEdges,
        };
        snap.Click += (_, _) =>
        {
            _settings.SnapToEdges = _timeline.SnapToEdges = snap.IsChecked;
            _settings.Save(_settingsPath);
        };
        menu.Items.Add(snap);
        button.Flyout = menu;
        return button;
    }

    internal bool NudgeBar(int direction)
    {
        if (_picked.Count != 1 || ShownOutline is not { Editable: true } ||
            ShownTimeline is not { } timeline || timeline.Bars.FirstOrDefault(b => b.Address == _picked[0]) is not { } bar)
        {
            return false;
        }
        var edits = TimelineEdits.MoveBar(timeline.Line, bar.Address, bar.Delay + direction / DurationToken.FramesPerSecond, alone: true);
        return edits.Count > 0 && ApplyEdits(edits, keepStep: false, pick: bar.Address)?.Ok == true;
    }

    // 끌어서 고쳤다 — 놓을 때 한 번 온다. 이음이 둘이면 여기가 두 번 불린다(시험이 센다).
    private void OnTimelineEdited(IReadOnlyList<LineEdit> edits, CommandAddress? bar)
    {
        TimelineEditCalls++;
        ApplyEdits(edits, keepStep: false, pick: bar ?? PickedCommand);
    }

    /// <summary>타임라인에서 끌어 고친 것을 받은 횟수 — 이음이 창마다 하나인지 시험이 본다.</summary>
    internal int TimelineEditCalls { get; private set; }

    /// <summary>
    /// 고른 줄(없으면 null)을 타임라인에 갈아 넣는다 — 컨트롤은 그대로, 데이터만. 줄이 없으면 막대 · 커브 · 펴 보인 모션 · 끌던 것을 모두 비운다.
    /// </summary>
    private void RefreshTimeline(LibraryLine? line)
    {
        if (line is null)
        {
            // 고친 뒤 다시 읽는 동안 고른 줄이 잠깐 빈다 — 그때는 바늘을 남긴다(§2.20 B5의 _reloading).
            if (!_reloading)
            {
                ForgetObject();
                ForgetPlayhead();
            }

            ShownTimeline = null;
            ShownMotion = null;
            _timeline.Show(null, [], new HashSet<CommandAddress>());
            SyncAnchorPicker();
            _curves.Show(null, 0f, () => null);
            _timeline.IsHitTestVisible = false;
            _motionCaption.IsVisible = false;
            RefreshTimelineHead();
            RefreshTimingPlay();
            return;
        }

        string path = line.File.Script.Path;

        if (!_motions.TryGetValue(path, out MotionLibrary? clips))
        {
            _motions[path] = clips = MotionLibrary.Load(path);
        }

        // 넓힌 배수는 줄을 바꿔도 남고, 보는 자리는 새 줄의 처음부터.
        string viewLine = $"{path}#{line.Read.LineId}";

        if (viewLine != _viewLine)
        {
            _viewLine = viewLine;
            _timeline.SetView(TimelineZoom, 0f);
            ForgetPlayhead();
        }

        // 트랙은 켜진 종류 가운데 이 줄에 연출이 있는 것만(§2.22 R7) — 종류 필터가 트랙을 접고 펴고, 빈 트랙은 서지 않는다.
        // 더할 때는 속성 창에서 종류를 고르니 빈 트랙이 없어도 된다.
        ShownTimeline = LineTimeline.Build(line.Read, Kinds, new TypewriterPacing { UnitsPerSecond = TypewriterSpeed }, clips);
        ApplyObjectView(line);
        CommandKind[] tracks = DirectorKinds.Where(k => Kinds.Contains(k) && ShownTimeline.Bars.Any(b => b.Kind == k)).ToArray();
        _timeline.Show(ShownTimeline, tracks, _picked.ToHashSet(), CurrentAnchor, BarLabels(), WordPin());
        SyncAnchorPicker();

        // 고른 것이 모션 하나면 그 커브를 막대 아래에 편다 — 같은 시간의 눈금으로.
        TimelineBar? bar = _picked.Count == 1 ? ShownTimeline.Bars.FirstOrDefault(b => b.Address == _picked[0]) : null;
        OutlineCommand? picked = bar is null ? null : ShownOutline?.Steps.SelectMany(s => s.Commands).FirstOrDefault(c => c.Address == bar.Address);
        ShownMotion = picked is null ? null : clips.Find(picked);

        // 공유 모션의 커브는 읽기 전용이다.
        _curves.Show(ShownMotion, bar?.Start ?? 0f, () => _timeline.Layout);
        SyncTimelinePan();

        // 읽기만인 줄은 보이기만 한다 — 끌어도 거절될 뿐이라 아예 받지 않는다.
        _timeline.IsHitTestVisible = ShownOutline?.Editable == true;

        _motionCaption.IsVisible = ShownMotion is not null && !TimelineCollapsed;
        _motionCaption.Text = ShownMotion is { } motion ? MotionCaption(motion) : null;
        ApplyBodyReveal();
        RefreshTimelineHead();
        RefreshTimingPlay();
        SendLivePlayhead();
    }

    /// <summary>
    /// 고른 낱말(아직 앵커가 없다)이 타임라인의 어디인가(§2.25) — 그 낱말의 첫 글자가 드러나는 때와 이름. 고른 낱말이 없거나,
    /// 타임라인의 글과 대사의 글이 다르면(다시 볼 줄의 새 글) null.
    /// </summary>
    private (float Seconds, string Label)? WordPin()
        => _pickedWord is { } index && index < ShownWords.Count && ShownTimeline is { } timeline && timeline.Line.Body == _bodyString
           && timeline.RevealTimeOf(ShownWords[index].Position) is { } seconds
            ? (seconds, ShownWords[index].Label)
            : null;

    /// <summary>타임라인에 선 고른 낱말의 핀 — 때와 이름. 없으면 null(시험 손잡이).</summary>
    internal (float Seconds, string Label)? TimelineWordPin => _timeline.Layout?.WordPin;

    /// <summary>
    /// 타임라인의 지금 앵커 — 고른 커맨드가 있으면 그 커맨드의 앵커, 없으면 고른 앵커(§2.19). 둘 다 없으면 null.
    /// 보이기만 맞춘다 — 커맨드를 고른 채로 두려고 <c>PickStep</c>을 부르지 않는다.
    /// </summary>
    internal string? CurrentAnchor
        => PickedCommand is { } command && ShownOutline?.Steps.FirstOrDefault(s => s.Commands.Any(c => c.Address == command)) is { } step
            ? step.Anchor
            : PickedAnchor;

    // 앵커 고르기를 지금의 줄 · 앵커 · 고른 낱말에 맞춘다 — 그 사이에 고른 것이 바뀌었다고 여기지 않는다.
    private void SyncAnchorPicker()
    {
        _syncingAnchorPicker = true;

        try
        {
            List<AnchorChoice> choices = AnchorChoices();
            _anchorPicker.ItemsSource = choices;
            // 실제로 고르기 전에도 추가 대상은 보인다. 시작을 직접 고르면 간격을 편집할 수 있어야 한다.
            string? target = AddTarget()?.Anchor;
            _anchorPicker.PlaceholderText = choices.FirstOrDefault(c => c.Name == target)?.Label ?? "앵커";
            _anchorPicker.PlaceholderForeground = Palette.Strong;
            _anchorPicker.SelectedItem = choices.FirstOrDefault(c => c.Name is not null && c.Name == CurrentAnchor)
                                         ?? choices.FirstOrDefault(c => c.Word is not null && c.Word == _pickedWord);
            _anchorPicker.IsVisible = choices.Count > 0;
        }
        finally
        {
            _syncingAnchorPicker = false;
        }

        PlaceAnchorPicker();
    }

    /// <summary>
    /// 앵커 고르기의 줄 — 대사의 낱말로(§2.24): 「열리기 전」(앞 앵커가 있으면) · 「시작」 · 둘째 낱말부터 낱말마다 · 「글 끝」(밀린 박자가 있으면) · 「끝」.
    /// 연출이 걸린 낱말은 그 앵커, 없는 낱말은 그 차례를 든다.
    /// </summary>
    private List<AnchorChoice> AnchorChoices()
    {
        if (ShownOutline is not { } outline)
        {
            return [];
        }

        bool Empty(string anchor) => ShownTimeline?.Anchors.Any(a => a.Name == anchor) != true;
        List<AnchorChoice> choices = [];

        foreach (OutlineStep step in outline.Steps.Where(s => s.Kind == LineAnchorKind.Pre))
        {
            choices.Add(new AnchorChoice(step.Anchor, AnchorWord(step.Anchor), Empty(step.Anchor)));
        }

        if (outline.Steps.Any(s => s.Anchor == LineBeatSchedule.StartBeat))
        {
            choices.Add(new AnchorChoice(LineBeatSchedule.StartBeat, "시작", Empty(LineBeatSchedule.StartBeat)));
        }

        foreach (St.Authoring.Composing.WordSpot word in ShownWords.Skip(1))
        {
            choices.Add(BeatOfWord(word.Index) is { } beat
                ? new AnchorChoice(beat.Name, word.Label, Empty(beat.Name))
                : new AnchorChoice(null, word.Label, true, word.Index));
        }

        foreach (OutlineStep step in outline.Steps.Where(s => s.Kind == LineAnchorKind.Text && AnchorWord(s.Anchor) == "글 끝"))
        {
            choices.Add(new AnchorChoice(step.Anchor, "글 끝", Empty(step.Anchor)));
        }

        if (outline.Steps.Any(s => s.Anchor == LineBeatSchedule.EndBeat))
        {
            choices.Add(new AnchorChoice(LineBeatSchedule.EndBeat, "끝", Empty(LineBeatSchedule.EndBeat)));
        }

        return choices;
    }

    // 고르기 칸은 레일의 왼쪽(이름 칸)에 선다.
    private void PlaceAnchorPicker()
    {
        if (_timeline.Layout is { } layout)
        {
            _anchorPicker.Margin = new Thickness(4, layout.RailTop + 1, 0, 0);
        }
    }

    // 막대 옆에 쓸 핵심 값 — 「dain 04」(슬롯에 선 캐릭터 + 슬롯 · 길이 · 이징 밖의 첫 적힌 값). 슬롯에 누가 섰는지는 그 커맨드 앞에서 셈한다.
    private Dictionary<CommandAddress, string> BarLabels()
    {
        Dictionary<CommandAddress, string> labels = [];

        foreach (OutlineCommand command in ShownOutline?.Steps.SelectMany(s => s.Commands.Concat(s.Folded)).DistinctBy(c => c.Address) ?? [])
        {
            OutlineArg? slot = command.Args.FirstOrDefault(a => a.Kind == ArgKind.Slot && a.Value.Length > 0);
            string? who = slot is null ? null : CastBefore(command.Source).TryGetValue(slot.Value, out CastInfo? cast) && !cast.Background ? cast.Character : slot.Value;
            string? value = command.Args.FirstOrDefault(a => a.Written && a.Value.Length > 0 && a.Kind is not (ArgKind.Slot or ArgKind.Duration or ArgKind.Ease))?.Value;
            string label = string.Join(' ', new[] { who, value }.OfType<string>());

            if (label.Length > 0)
            {
                labels[command.Address] = label;
            }
        }

        return labels;
    }

    private void RefreshTimelineHead()
    {
        _timelineFold.Content = TimelineCollapsed ? "▸" : "▾";
        string needle = TimelinePlayhead is { } at && ShownTimeline is { } current
            ? $"바늘 {current.DisplayTime(at)} · " : string.Empty;
        _timelineCaption.Text = ShownTimeline is { } timeline
            ? $"{needle}줄의 길이 {TimeText.Format(timeline.Ready)}{(TimelineCollapsed ? string.Empty : " · 기준 속도의 보통 재생 · 점선의 앵커와 그 뒤는 글의 속도로 셈한 어림")}"
            : TimelineCollapsed ? string.Empty : "줄을 고르면 선다";

        ToolTip.SetTip(_timelineFold, $"하단 패널을 접고 편다 — 위의 가름대를 끌어 높이를 바꾼다.\n{_timelineCaption.Text}");

        if (!_speed.IsFocused)
        {
            _speed.Text = TypewriterSpeed.ToString("0.##", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>타임라인을 접거나 편다 — 접으면 머리(이름 · 펼치기 · 줄의 길이)만 남고 가름대가 숨는다. 펼친 높이는 남는다.</summary>
    internal void SetTimelineCollapsed(bool collapsed)
    {
        TimelineCollapsed = collapsed;
        _dockBody.IsVisible = !collapsed;
        _objectTools.IsVisible = !collapsed && SelectedSlot != null;
        _timelineScroll.IsVisible = !collapsed;
        _speedRow.IsVisible = !collapsed;
        _motionCaption.IsVisible = !collapsed && ShownMotion is not null;
        _timelineSplitter.IsVisible = !collapsed;
        RefreshTimelineHead();
        ApplyTimelineRow();
    }

    /// <summary>펼친 높이를 정한다 — 최소보다 낮으면 최소로. 창이 낮으면 대사 칸의 최소를 남기는 만큼만 보인다.</summary>
    internal void SetTimelineHeight(double height)
    {
        if (double.IsFinite(height) && height > 0)
        {
            _timelineHeight = Math.Max(TimelineMin, height);
            ApplyTimelineRow();
        }
    }

    // 타임라인 줄의 높이를 놓는다 — 접었으면 머리만큼(Auto), 폈으면 기억한 높이를 위의 대사 칸이 두 줄은 남게 줄여서.
    private void ApplyTimelineRow()
    {
        if (_centerGrid is not { } grid)
        {
            return;
        }

        RowDefinition row = grid.RowDefinitions[3];
        grid.RowDefinitions[1].Height = new GridLength(1, GridUnitType.Star);

        if (TimelineCollapsed)
        {
            row.MinHeight = 0;
            row.Height = GridLength.Auto;
            return;
        }

        double total = grid.Bounds.Height;
        double room = total > 0 ? total - grid.RowDefinitions[0].ActualHeight - _timelineSplitter.Height - (InlineOpen ? 280 : ScriptMin) : double.PositiveInfinity;
        row.MinHeight = TimelineMin;
        row.Height = new GridLength(Math.Max(TimelineMin, Math.Min(_timelineHeight, room)));
    }

    // 펴 보인 모션이 무엇인가 — 어디서 왔고(프리셋 · 이 편의 것) 얼마나 길고 끝나면 어떻게 되는가.
    private static string MotionCaption(MotionEntry motion)
    {
        string source = motion.Source == MotionSource.Shared ? "프리셋" : "이 편의 것";
        string end = motion.Clip.End == MotionEnd.Restore ? "끝나면 제자리로 돌아온다" : "끝난 자리에 남는다";
        int keys = motion.Curves.Sum(c => c.Keys.Length);
        return $"모션 {motion.Clip.Name} — {source}({Path.GetFileName(motion.Path)}) · 길이 {TimeText.Format(motion.Clip.Duration)} · {end} · 커브 {motion.Curves.Count}개 · 키 {keys}개 · 점선은 움직이지 않을 때의 값";
    }

    /// <summary>펴 보인 모션의 설명 글 — 없으면 null.</summary>
    internal string? MotionCaptionText => _motionCaption.IsVisible ? _motionCaption.Text : null;

    /// <summary>모션 파일을 다시 읽게 한다 — 바깥에서 바뀌었을 수 있다.</summary>
    private void ForgetMotions() => _motions.Clear();

    /// <summary>타임라인을 가로로 넓힌다(1 = 가운데의 폭에 꼭 맞게) — 시간 칸의 가운데를 기준으로. 넓히면 아래 막대 · Shift+굴리기로 가로로 본다.</summary>
    internal void SetTimelineZoom(double zoom) => ZoomTimelineCenter(zoom);

    /// <summary>넓히고 좁힌다 — 타임라인 그림의 가로 좌표 <paramref name="x"/> 아래의 시각이 그 자리에 남는다(Ctrl+휠).</summary>
    internal void ZoomTimelineAt(double zoom, double x)
    {
        if (_timeline.Layout is not { } layout)
        {
            SetTimelineView(zoom, 0f);
            return;
        }

        (double clamped, float start) = layout.ZoomAt(zoom, x);
        SetTimelineView(clamped, start);
    }

    private void ZoomTimelineCenter(double zoom)
    {
        double width = _timeline.Layout?.Width ?? 0;
        ZoomTimelineAt(zoom, TimelineLayout.LabelWidth + (width - TimelineLayout.LabelWidth - TimelineLayout.RightMargin) / 2);
    }

    /// <summary>가로로 굴린다 — 시간 칸의 왼쪽 끝을 그 시각에(보이는 자리 안으로 맞춘다).</summary>
    internal void PanTimelineTo(float viewStart)
    {
        float max = _timeline.Layout?.MaxViewStart ?? 0f;
        SetTimelineView(TimelineZoom, Math.Clamp(viewStart, 0f, max));
    }

    private bool _revealTrack;

    // 속성을 열어 세로 공간이 줄어도 방금 고른 막대를 놓치지 않는다.
    private void RevealPickedTrack()
    {
        if (!_revealTrack || _timelineScroll.Viewport.Height <= 0)
        {
            return;
        }

        _revealTrack = false;
        if (PickedCommand is not { } picked || BarRectOf(picked.ToString()) is not { } bar)
        {
            return;
        }

        double height = _timelineScroll.Viewport.Height;
        double offset = _timelineScroll.Offset.Y;
        if (bar.Top < offset || bar.Bottom > offset + height)
        {
            _timelineScroll.Offset = new Vector(0, Math.Max(0, bar.Top < offset ? bar.Top : bar.Bottom - height + 2));
        }
    }

    // 사용자가 직접 고른 시점이 화면 밖일 때만 여백을 두고 따라간다. 확대 배율은 유지한다.
    private void RevealTime(float seconds)
    {
        if (_timeline.Layout is not { Zoom: > 1 } layout)
        {
            return;
        }

        float span = layout.VisibleSeconds;
        if (seconds < layout.ViewStart || seconds > layout.ViewStart + span)
        {
            PanTimelineTo(seconds - span * (seconds < layout.ViewStart ? 0.12f : 0.88f));
        }
    }

    private void SetTimelineView(double zoom, float viewStart)
    {
        _timeline.SetView(zoom, viewStart);
        _curves.InvalidateVisual();
        SyncTimelinePan();
    }

    // 아래 막대를 지금의 넓힘에 맞춘다 — 넓히지 않았으면 숨는다. 폭이 바뀌면 왼쪽 끝을 다시 맞춘다.
    private void SyncTimelinePan()
    {
        TimelineLayout? layout = _timeline.Layout;

        if (layout is not null && Math.Abs(layout.ViewStart - _timeline.ViewStart) > 0.0001f)
        {
            _timeline.SetView(layout.Zoom, layout.ViewStart);
            _curves.InvalidateVisual();
        }

        _syncingPan = true;

        try
        {
            // 막대는 제 보임을 범위로 다시 정한다 — IsVisible이 아니라 Visibility로 숨긴다.
            bool zoomed = layout is not null && layout.Zoom > 1.001 && layout.MaxViewStart > 0f;
            _timelinePan.Visibility = zoomed ? Avalonia.Controls.Primitives.ScrollBarVisibility.Visible : Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden;

            if (layout is not null)
            {
                _timelinePan.Minimum = 0;
                _timelinePan.Maximum = layout.MaxViewStart;
                _timelinePan.ViewportSize = layout.VisibleSeconds;
                _timelinePan.SmallChange = layout.VisibleSeconds * 0.1;
                _timelinePan.LargeChange = layout.VisibleSeconds * 0.9;
                _timelinePan.Value = layout.ViewStart;
            }
        }
        finally
        {
            _syncingPan = false;
        }

        _zoomOut.IsEnabled = TimelineZoom > 1.001;
        _zoomIn.IsEnabled = TimelineZoom < TimelineLayout.MaxZoom - 0.001;
        _zoomFit.IsEnabled = TimelineZoom > 1.001;
    }

    /// <summary>타자기의 속도를 바꾸고 이 대본에 기억해 둔다 — 글에 걸린 앵커의 어림이 따라 바뀐다.</summary>
    internal void SetTypewriterSpeed(float unitsPerSecond)
    {
        if (_session is null || unitsPerSecond <= 0f)
        {
            return;
        }

        _settings.TypewriterSpeeds[_session.Root] = unitsPerSecond;
        _settings.Save(_settingsPath);
        ShowSelectedLine();
    }

    // ── 테스트 손잡이 ───────────────────────────────────────────────────────

    /// <summary>타임라인에서 그 커맨드의 막대를 가로로 끈 것과 같다 — 초만큼. 놓을 때의 조작이 고쳐진다.</summary>
    internal EditOutcome? DragBar(string address, float seconds, bool together = false, bool end = false)
    {
        if (ShownTimeline is not { } timeline || _timeline.Layout is not { } layout
            || !CommandAddress.TryParse(address, out CommandAddress parsed, out _))
        {
            return null;
        }

        int index = timeline.Bars.ToList().FindIndex(b => b.Address == parsed);

        if (index < 0)
        {
            return null;
        }

        TimelineHit hit = new(end ? TimelineHitKind.BarEnd : TimelineHitKind.Bar, index);
        IReadOnlyList<LineEdit> edits = _timeline.Drag(hit, 0, seconds * layout.PixelsPerSecond, together);
        return edits.Count == 0 ? null : ApplyEdits(edits, keepStep: false, pick: parsed);
    }
}
