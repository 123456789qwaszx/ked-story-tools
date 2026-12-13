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
/// 끌어 고친 것은 지연 · 길이 · 간격의 조작이 되어 놓을 때 한 번 파일에 쓰인다.
/// </summary>
public partial class MainWindow
{
    private const double ZoomStep = 1.25;
    private const double MaxZoom = 12;

    private readonly TimelineView _timeline = new();
    private readonly ScrollViewer _timelineScroll = new()
    {
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
    };

    /// <summary>타임라인을 가로로 넓힌 배수 — 1이면 가운데의 폭에 꼭 맞는다.</summary>
    internal double TimelineZoom { get; private set; } = 1;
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
    internal const double TimelineMin = 96;

    /// <summary>타임라인을 펼쳐도 위의 대사 칸이 남기는 최소 높이 — 대사가 두 줄은 보인다.</summary>
    internal const double ScriptMin = 96;

    private readonly Button _timelineFold = new() { Padding = new Thickness(6, 1), FontSize = 12, MinHeight = 0, FontWeight = Avalonia.Media.FontWeight.SemiBold };
    private readonly TextBlock _timelineCaption = new() { FontSize = 11, Foreground = Palette.Faint, VerticalAlignment = VerticalAlignment.Center, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
    private readonly TextBox _speed = new() { Width = 52, FontSize = 11, Padding = new Thickness(4, 1), MinHeight = 0, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _speedRow = new() { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(8, 0, 0, 0) };
    private readonly TextBlock _motionCaption = new() { FontSize = 11, Foreground = Palette.Dim, TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(0, 4, 0, 0) };
    private readonly GridSplitter _timelineSplitter = new() { ResizeDirection = GridResizeDirection.Rows, Height = 4, Background = Avalonia.Media.Brushes.Transparent };
    private Grid? _centerGrid;

    // 대사 줄 왼쪽의 앵커 고르기(§2.19) — 줄의 모든 앵커(빈 것도). 고른 커맨드의 앵커, 없으면 고른 앵커를 보인다.
    private readonly ComboBox _anchorPicker = new()
    {
        FontSize = 11,
        MinHeight = 0,
        Height = TimelineLayout.TextHeight - 2,
        Width = TimelineLayout.LabelWidth - 8,
        Padding = new Thickness(5, 0, 0, 0),
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(4, 0, 0, 0),
    };
    private bool _syncingAnchorPicker;

    /// <summary>앵커 고르기의 한 줄 — 이름과 설명(「a · 「다섯」 앞」 · 「b · 「일곱」 앞 · 비어 있음」).</summary>
    internal sealed record AnchorChoice(string Name, string Label, bool Empty)
    {
        public override string ToString() => Label;
    }
    private double _timelineHeight = DefaultTimelineHeight;

    private const string TimelineHelp = "막대를 옆으로 끌면 지연(그 막대만 — Shift를 누르면 뒤의 커맨드도 함께) · 오른쪽 끝을 끌면 길이 · 앵커의 세로줄을 끌면 앞 앵커의 간격 · 노란 줄을 끌면 넘김 전의 머묾 · Ctrl을 누르고 굴리면 넓힌다 · 그냥 굴리면 위아래로";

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

    /// <summary>앵커 고르기에 선 것 — 이름. 없으면 null.</summary>
    internal string? TimelineAnchorChoice => (_anchorPicker.SelectedItem as AnchorChoice)?.Name;

    /// <summary>앵커 고르기의 줄들.</summary>
    internal IReadOnlyList<AnchorChoice> TimelineAnchorChoices => (_anchorPicker.ItemsSource as IReadOnlyList<AnchorChoice>) ?? [];

    /// <summary>앵커 고르기에서 그 앵커를 고른 것과 같다. 없으면 false.</summary>
    internal bool ChooseTimelineAnchor(string name)
    {
        AnchorChoice? choice = TimelineAnchorChoices.FirstOrDefault(c => c.Name == name);
        _anchorPicker.SelectedItem = choice;
        return choice is not null;
    }

    /// <summary>타임라인에 칠해진 앵커.</summary>
    internal string? TimelineAnchorShown => _timeline.CurrentAnchor;

    /// <summary>그 커맨드의 막대 옆에 쓴 글.</summary>
    internal string? TimelineLabelOf(string address)
        => ShownTimeline is { } timeline && CommandAddress.TryParse(address, out CommandAddress parsed, out _)
           && timeline.Bars.FirstOrDefault(b => b.Address == parsed) is { } bar ? _timeline.LabelOf(bar) : null;

    /// <summary>그 앵커의 이름 딱지가 그림 위에 선 자리. 없으면(빈 앵커) null.</summary>
    internal Rect? AnchorChipOf(string name)
    {
        if (ShownTimeline is not { } timeline || _timeline.Layout is not { } layout)
        {
            return null;
        }

        int index = timeline.Anchors.ToList().FindIndex(a => a.Name == name);
        return index < 0 ? null : layout.AnchorChip(index);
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

        Grid grid = new() { RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto,Auto") };
        grid.RowDefinitions[1].MinHeight = ScriptMin;
        Grid.SetRow(bar, 0);
        Grid.SetRow(LineScroll, 1);
        Grid.SetRow(_timelineSplitter, 2);

        Control panel = BuildTimelinePanel();
        Grid.SetRow(panel, 3);

        // 타임라인 밑의 아래 칸 — 속성(고른 커맨드 · 앵커의 칸)과 더하기(§2.20). 닫히면 자리를 차지하지 않는다.
        Control pane = BuildPane();
        Grid.SetRow(pane, 4);
        grid.Children.Add(bar);
        grid.Children.Add(LineScroll);
        grid.Children.Add(_timelineSplitter);
        grid.Children.Add(panel);
        grid.Children.Add(pane);

        // 가름대를 놓으면 그 높이를 기억한다 — 위의 대사 칸은 남은 자리를 받는다.
        _timelineSplitter.DragCompleted += (_, _) =>
        {
            _timelineHeight = Math.Max(TimelineMin, Math.Round(grid.RowDefinitions[3].ActualHeight));
            ApplyTimelineRow();
        };
        grid.SizeChanged += (_, _) =>
        {
            // 아래 칸은 가운데의 절반을 넘지 않는다 — 넘치면 칸 안에서 굴린다.
            _pane.MaxHeight = Math.Max(160, grid.Bounds.Height * 0.45);
            ApplyTimelineRow();
        };

        _centerGrid = grid;
        ApplyTimelineRow();
        return grid;
    }

    // 창마다 한 번 — 컨트롤을 짓고 입력을 잇는다.
    private Control BuildTimelinePanel()
    {
        _timeline.BarPicked += PickCommand;
        _timeline.AnchorPicked += PickStep;
        _timeline.Edited += OnTimelineEdited;
        _timeline.SizeChanged += (_, _) => PlaceAnchorPicker();

        // 앵커 고르기 — 닫힌 칸에는 이름만, 펼치면 설명까지.
        _anchorPicker.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<AnchorChoice>(
            (choice, _) => new TextBlock { Text = choice?.Label, FontSize = 11, Foreground = choice?.Empty == true ? Palette.Faint : null });
        _anchorPicker.SelectionBoxItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<AnchorChoice>(
            (choice, _) => new TextBlock { Text = choice?.Name, FontSize = 11, FontFamily = Palette.Mono });
        _anchorPicker.SelectionChanged += (_, _) =>
        {
            if (!_syncingAnchorPicker && _anchorPicker.SelectedItem is AnchorChoice choice)
            {
                PickStep(choice.Name);
            }
        };
        ToolTip.SetTip(_anchorPicker, "앵커 — 고르면 그 앵커가 골라진다(거기에 더한다). 커맨드를 고르면 그 커맨드의 앵커가 선다. 빈 앵커도 여기서 고른다");

        _timelineScroll.VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;
        _timelineScroll.Content = new StackPanel { Spacing = 2, Children = { new Panel { Children = { _timeline, _anchorPicker } }, _curves } };
        _timelineScroll.SizeChanged += (_, _) => FitTimeline();

        // Ctrl을 누르고 굴리면 넓히고 좁힌다 — 구르는 자리가 먼저 받기 전에 잡는다. 그냥 굴리면 위아래로 간다.
        _timelineScroll.AddHandler(PointerWheelChangedEvent, (_, e) =>
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                SetTimelineZoom(TimelineZoom * Math.Pow(ZoomStep, e.Delta.Y));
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

        TextBlock help = new() { Text = "?", FontSize = 11, Foreground = Palette.Faint, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        ToolTip.SetTip(help, TimelineHelp);
        _speedRow.Children.Add(new TextBlock { Text = "타자기 초당", FontSize = 11, Foreground = Palette.Faint, VerticalAlignment = VerticalAlignment.Center });
        _speedRow.Children.Add(_speed);
        _speedRow.Children.Add(new TextBlock { Text = "자", FontSize = 11, Foreground = Palette.Faint, VerticalAlignment = VerticalAlignment.Center });
        _speedRow.Children.Add(help);

        _timelineFold.Click += (_, _) => SetTimelineCollapsed(!TimelineCollapsed);
        ToolTip.SetTip(_timelineFold, "타임라인을 접고 편다 — 접어도 펼친 높이는 남는다. 위의 가름대를 끌어 높이를 바꾼다");
        ToolTip.SetTip(_timelineCaption, "기준 속도의 보통 재생에서만 참이다 — 점선의 앵커와 그 뒤는 글의 속도로 셈한 어림");

        DockPanel head = new() { LastChildFill = true, Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(_timelineFold, Dock.Left);
        DockPanel.SetDock(_addLink, Dock.Left);
        DockPanel.SetDock(_speedRow, Dock.Right);
        _timelineCaption.Margin = new Thickness(8, 0, 0, 0);
        _addLink.Margin = new Thickness(8, 0, 0, 0);
        _addLink.IsVisible = false;
        _addLink.Click += (_, _) => OpenAdd();
        head.Children.Add(_timelineFold);
        head.Children.Add(_addLink);
        head.Children.Add(_speedRow);
        head.Children.Add(_timelineCaption);
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(_motionCaption, Dock.Bottom);

        RefreshTimelineHead();

        return new Border
        {
            Padding = new Thickness(18, 6, 18, 8),
            BorderBrush = Palette.Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Background = Palette.Panel,
            Child = new DockPanel { Children = { head, _motionCaption, _timelineScroll } },
        };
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
            ShownTimeline = null;
            ShownMotion = null;
            _timeline.Show(null, [], new HashSet<CommandAddress>());
            SyncAnchorPicker();
            _curves.Show(null, 0f, () => null);
            _timeline.IsHitTestVisible = false;
            _motionCaption.IsVisible = false;
            RefreshTimelineHead();
            return;
        }

        string path = line.File.Script.Path;

        if (!_motions.TryGetValue(path, out MotionLibrary? clips))
        {
            _motions[path] = clips = MotionLibrary.Load(path);
        }

        // 트랙은 켜진 종류만 — 종류 필터가 트랙을 접고 편다.
        CommandKind[] tracks = DirectorKinds.Where(Kinds.Contains).ToArray();
        ShownTimeline = LineTimeline.Build(line.Read, Kinds, new TypewriterPacing { UnitsPerSecond = TypewriterSpeed }, clips);
        _timeline.Show(ShownTimeline, tracks, _picked.ToHashSet(), CurrentAnchor, BarLabels());
        SyncAnchorPicker();

        // 고른 것이 모션 하나면 그 커브를 막대 아래에 편다 — 같은 시간의 눈금으로.
        TimelineBar? bar = _picked.Count == 1 ? ShownTimeline.Bars.FirstOrDefault(b => b.Address == _picked[0]) : null;
        OutlineCommand? picked = bar is null ? null : ShownOutline?.Steps.SelectMany(s => s.Commands).FirstOrDefault(c => c.Address == bar.Address);
        ShownMotion = picked is null ? null : clips.Find(picked);

        // 읽기만 하는 커브 — 곡선은 모션 툴에서 고친다(K9).
        _curves.Show(ShownMotion, bar?.Start ?? 0f, () => _timeline.Layout);
        FitTimeline();

        // 읽기만인 줄은 보이기만 한다 — 끌어도 거절될 뿐이라 아예 받지 않는다.
        _timeline.IsHitTestVisible = ShownOutline?.Editable == true;

        _motionCaption.IsVisible = ShownMotion is not null && !TimelineCollapsed;
        _motionCaption.Text = ShownMotion is { } motion ? MotionCaption(motion) : null;
        RefreshTimelineHead();
    }

    /// <summary>
    /// 타임라인의 지금 앵커 — 고른 커맨드가 있으면 그 커맨드의 앵커, 없으면 고른 앵커(§2.19). 둘 다 없으면 null.
    /// 보이기만 맞춘다 — 커맨드를 고른 채로 두려고 <c>PickStep</c>을 부르지 않는다.
    /// </summary>
    internal string? CurrentAnchor
        => PickedCommand is { } command && ShownOutline?.Steps.FirstOrDefault(s => s.Commands.Any(c => c.Address == command)) is { } step
            ? step.Anchor
            : PickedAnchor;

    // 앵커 고르기를 지금의 줄 · 앵커에 맞춘다 — 그 사이에 고른 것이 바뀌었다고 여기지 않는다.
    private void SyncAnchorPicker()
    {
        _syncingAnchorPicker = true;

        try
        {
            List<AnchorChoice> choices = ShownOutline is { } outline ? [.. outline.Steps.Select(ChoiceOf)] : [];
            _anchorPicker.ItemsSource = choices;
            _anchorPicker.SelectedItem = choices.FirstOrDefault(c => c.Name == CurrentAnchor);
            _anchorPicker.IsVisible = choices.Count > 0;
        }
        finally
        {
            _syncingAnchorPicker = false;
        }

        PlaceAnchorPicker();
    }

    // 「a · 「다섯」 앞」 — 시간축에 서지 않는 앵커(커맨드도 간격도 없다)는 「비어 있음」.
    private AnchorChoice ChoiceOf(OutlineStep step)
    {
        bool empty = ShownTimeline?.Anchors.Any(a => a.Name == step.Anchor) != true;

        // 글자 앵커의 자리 — 박자 표시가 선 글자부터(빈 박자는 줄 읽기에 조각이 없어 박자 표시로 센다).
        string after = ShownBeats?.Beats.FirstOrDefault(b => b.Name == step.Anchor) is { } beat && beat.Position < ShownBeats.Body.Length
            ? ShownBeats.Body[beat.Position..]
            : step.Text;

        string where = step.Kind switch
        {
            LineAnchorKind.Pre => "대사창이 열리기 전",
            LineAnchorKind.Start => "대사창이 열리며",
            LineAnchorKind.Text when after.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var first, ..] => $"「{first}」 앞",
            LineAnchorKind.Text => "글 끝",
            _ => "글이 다 보인 뒤",
        };

        return new AnchorChoice(step.Anchor, $"{step.Anchor} · {where}{(empty ? " · 비어 있음" : string.Empty)}", empty);
    }

    // 고르기 칸은 대사 줄의 왼쪽에 선다 — 앵커 딱지가 몇 줄인지에 따라 대사 줄이 내려간다.
    private void PlaceAnchorPicker()
    {
        if (_timeline.Layout is { } layout)
        {
            _anchorPicker.Margin = new Thickness(4, layout.TextTop + 1, 0, 0);
        }
    }

    // 막대 옆에 쓸 핵심 값 — 「dain 04」(슬롯에 선 캐릭터 + 슬롯 · 길이 · 이징 밖의 첫 적힌 값). 슬롯에 누가 섰는지는 그 커맨드 앞에서 셈한다.
    private Dictionary<CommandAddress, string> BarLabels()
    {
        Dictionary<CommandAddress, string> labels = [];

        foreach (OutlineCommand command in ShownOutline?.Steps.SelectMany(s => s.Commands) ?? [])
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
        _timelineFold.Content = TimelineCollapsed ? "▸ 타임라인" : "▾ 타임라인";
        _timelineCaption.Text = ShownTimeline is { } timeline
            ? $"줄의 길이 {TimeText.Format(timeline.Ready)}{(TimelineCollapsed ? string.Empty : " · 기준 속도의 보통 재생 · 점선의 앵커와 그 뒤는 글의 속도로 셈한 어림")}"
            : TimelineCollapsed ? string.Empty : "줄을 고르면 선다";

        if (!_speed.IsFocused)
        {
            _speed.Text = TypewriterSpeed.ToString("0.##", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>타임라인을 접거나 편다 — 접으면 머리(이름 · 펼치기 · 줄의 길이)만 남고 가름대가 숨는다. 펼친 높이는 남는다.</summary>
    internal void SetTimelineCollapsed(bool collapsed)
    {
        TimelineCollapsed = collapsed;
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
        double pane = _pane.IsVisible ? _pane.Bounds.Height : 0;
        double room = total > 0 ? total - grid.RowDefinitions[0].ActualHeight - _timelineSplitter.Height - ScriptMin - pane : double.PositiveInfinity;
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

    /// <summary>타임라인을 가로로 넓힌다(1 = 가운데의 폭에 꼭 맞게). 넓히면 가로로 굴려 본다.</summary>
    internal void SetTimelineZoom(double zoom)
    {
        double clamped = Math.Clamp(zoom, 1, MaxZoom);

        if (Math.Abs(clamped - TimelineZoom) > 0.001)
        {
            TimelineZoom = clamped;
            FitTimeline();
        }
    }

    private void FitTimeline()
    {
        // 세로로 굴리는 막대가 서면 그만큼 좁다 — 보이는 폭(Viewport)을 먼저 본다.
        double viewport = _timelineScroll.Viewport.Width > 0 ? _timelineScroll.Viewport.Width : _timelineScroll.Bounds.Width;

        // 자리를 잡기 전에는(폭 0) 뷰의 기본 폭에 맡긴다.
        _timeline.Width = viewport > 0 ? Math.Floor(viewport * TimelineZoom) : double.NaN;
        _curves.Width = _timeline.Width;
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

    /// <summary>앵커의 세로줄을 끈 것과 같다. <paramref name="anchor"/>가 null이면 줄의 끝(넘김을 받는 때)이다.</summary>
    internal EditOutcome? DragAnchor(string? anchor, float seconds)
    {
        if (ShownTimeline is not { } timeline || _timeline.Layout is not { } layout)
        {
            return null;
        }

        TimelineHit hit = anchor is null
            ? new TimelineHit(TimelineHitKind.Ready, timeline.Anchors.Count - 1)
            : new TimelineHit(TimelineHitKind.Anchor, timeline.Anchors.ToList().FindIndex(a => a.Name == anchor));

        if (hit.Index < 0)
        {
            return null;
        }

        IReadOnlyList<LineEdit> edits = _timeline.Drag(hit, 0, seconds * layout.PixelsPerSecond, together: false);
        return edits.Count == 0 ? null : ApplyEdits(edits, keepStep: false, pick: PickedCommand);
    }
}
