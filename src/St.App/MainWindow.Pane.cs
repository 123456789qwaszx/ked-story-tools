using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Catalog;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// 속성의 자리와 아래 칸(docs/PLAN.md §2.20 — 세로형 연출 편집기 3단계). 고른 커맨드 · 앵커의 칸(<c>_inspector</c>)은 한 번에 한 자리에만 선다 —
/// 아래(가운데의 타임라인 밑 — 처음 자리) 또는 오른쪽(접히는 옆 칸). 아래 칸은 닫히면 자리를 차지하지 않고, 커맨드를 고르거나 「…에 연출 추가」 ·
/// 새 박자 · 카탈로그의 항목을 누르면 열린다. ✕ · Esc로 닫고, 다른 줄로 가면 닫히며 채우던 것을 버린다.
/// 「…에 연출 추가」는 이 대본에서 자주 쓴 커맨드와 찾기로 연다 — 고르면 그 커맨드 · 카드의 칸만 서고 「넣기」로 넣는다. 종류와 커맨드 · 카드를 먼저 고르지 않는다.
/// </summary>
public partial class MainWindow
{
    // 아래 칸 — 머리(이름 · 자리 바꾸기 · 닫기)와 굴리는 몸.
    private readonly TextBlock _paneTitle = new() { FontSize = 13, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly ScrollViewer _paneScroll = new() { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    private readonly Border _pane = new() { IsVisible = false, BorderBrush = Palette.Line, BorderThickness = new Thickness(0, 1, 0, 0), Background = Palette.Raised };
    private readonly ScrollViewer _rightScroll = new() { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };

    // 타임라인 머리의 「＋ 「손님이」 앞에 연출 추가」.
    private readonly Button _addLink = new() { Padding = new Thickness(6, 1), FontSize = 12, MinHeight = 0, Foreground = Palette.PickedEdge, Background = Brushes.Transparent, BorderThickness = new Thickness(0) };

    // 채우던 것 · 아래 칸이 딸린 줄 — 다른 줄로 가면 버리고 닫는다. 고친 뒤 다시 읽는 동안(_reloading)은 고른 줄이 잠깐 비어도 그대로 둔다.
    private string? _draftLine;
    private bool _reloading;

    // 빠른 추가의 찾는 말 — 칸을 다시 지어도 남는다. 결과만 다시 채운다(적는 칸의 포커스를 잃지 않게).
    private string _addSearch = string.Empty;
    private StackPanel? _addResults;
    private TextBox? _addSearchBox;

    /// <summary>속성(고른 커맨드 · 앵커의 칸)이 지금 아래에 서는가. 아니면 오른쪽 칸. 좁은 창이면 오른쪽에 두기로 했어도 임시로 아래다(§2.21 W2).</summary>
    internal bool InspectorAtBottom { get; private set; } = true;

    // 사람이 정한 자리 — 창의 꼴에 남는다.
    private bool _inspectorPrefersRight;

    /// <summary>속성을 오른쪽에 두기로 했는가(사람이 정한 것).</summary>
    internal bool InspectorPrefersRight => _inspectorPrefersRight;

    /// <summary>아래 칸이 열려 있는가.</summary>
    internal bool PaneOpen => _pane.IsVisible;

    /// <summary>속성의 칸을 쥔 자리 — 아래 칸이나 오른쪽 칸의 굴리는 몸. 시험이 한 자리에만 서는지 본다.</summary>
    internal Control? InspectorHost => _inspector.Parent as Control;

    /// <summary>아래 칸의 머리 글.</summary>
    internal string PaneTitle => _paneTitle.Text ?? string.Empty;

    /// <summary>「…에 연출 추가」의 글. 줄이 없으면 빈 글.</summary>
    internal string AddLinkText => _addLink.IsVisible ? _addLink.Content as string ?? string.Empty : string.Empty;

    /// <summary>「…에 연출 추가」를 누를 수 있는가 — 읽기만인 줄이면 아니다.</summary>
    internal bool AddLinkEnabled => _addLink.IsVisible && _addLink.IsEnabled;

    private Control BuildPane()
    {
        Button dock = new() { Content = "오른쪽으로", Padding = new Thickness(8, 1), FontSize = 11, MinHeight = 0 };
        dock.Click += (_, _) => SetInspectorAtBottom(false);
        ToolTip.SetTip(dock, "속성을 오른쪽 칸에 둔다 — 넓은 창에서. 오른쪽 칸 머리의 「아래로」로 돌아온다");

        Button close = new() { Content = "✕", Padding = new Thickness(8, 1), FontSize = 11, MinHeight = 0 };
        close.Click += (_, _) => ClosePane();
        ToolTip.SetTip(close, "Esc — 아래 칸을 닫는다. 이미 쓴 고침은 그대로다(Ctrl+Z로 되돌린다)");

        DockPanel head = new() { LastChildFill = true, Margin = new Thickness(14, 6, 8, 2) };
        DockPanel.SetDock(close, Dock.Right);
        DockPanel.SetDock(dock, Dock.Right);
        close.Margin = new Thickness(4, 0, 0, 0);
        head.Children.Add(close);
        head.Children.Add(dock);
        head.Children.Add(_paneTitle);
        DockPanel.SetDock(head, Dock.Top);

        _pane.Child = new DockPanel { Children = { head, _paneScroll } };
        _pane.SizeChanged += (_, _) => ApplyTimelineRow();

        // 처음 자리는 아래다 — 오른쪽 칸의 머리에는 「아래로」가 선다.
        _paneScroll.Content = _inspector;
        return _pane;
    }

    // 오른쪽 칸의 몸 — 머리에 「아래로」. 속성이 오른쪽에 설 때만 _inspector를 쥔다.
    private Control BuildRightInspectorBody()
    {
        Button dock = new() { Content = "아래로", Padding = new Thickness(8, 1), FontSize = 11, MinHeight = 0, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 8, 0) };
        dock.Click += (_, _) => SetInspectorAtBottom(true);
        ToolTip.SetTip(dock, "속성을 가운데 아래 칸에 둔다 — 좁은 창에서. 큰 플레이어 · 디렉터 곁에 작게 띄울 때");
        DockPanel.SetDock(dock, Dock.Top);
        return new DockPanel { Children = { dock, _rightScroll } };
    }

    /// <summary>
    /// 속성을 아래(true) 또는 오른쪽(false)에 두기로 한다 — 창의 꼴에 남는다. 오른쪽으로 하면 오른쪽 칸을 편다.
    /// 좁은 창이면 오른쪽에 두기로 해도 지금은 아래에 선다 — 넓히면 오른쪽으로 간다.
    /// </summary>
    internal void SetInspectorAtBottom(bool bottom)
    {
        _inspectorPrefersRight = !bottom;

        if (!bottom)
        {
            _inspectorPanel?.SetOpen(true);
        }

        ApplyCompact();
        ApplyInspectorDock(bottom || _inspectorCompact);
    }

    // 속성을 지금 그 자리에 세운다 — 칸은 한 자리에만. 아래로 가면 오른쪽 칸은 띠도 없이 사라지고, 오른쪽으로 가면 아래 칸이 닫힌다.
    private void ApplyInspectorDock(bool bottom)
    {
        bool changed = InspectorAtBottom != bottom;
        InspectorAtBottom = bottom;

        // 앞의 자리에서 떼고 새 자리에 붙인다 — 한 번에 한 부모.
        _paneScroll.Content = null;
        _rightScroll.Content = null;
        (bottom ? _paneScroll : _rightScroll).Content = _inspector;

        _inspectorPanel?.SetHidden(bottom);

        if (bottom)
        {
            SetPaneOpen(PickedCommand is not null || _picked.Count > 1 || _wordDraft is not null || _addChoice is not null);
        }
        else
        {
            _pane.IsVisible = false;
            ApplyTimelineRow();
        }

        if (changed)
        {
            RefreshInspector();
        }

        RefreshPaneTitle();
    }

    /// <summary>아래 칸을 열거나 닫는다 — 속성이 오른쪽에 서면 열리지 않는다. 닫아도 쓴 고침은 그대로다.</summary>
    internal void SetPaneOpen(bool open)
    {
        open &= InspectorAtBottom && ShownOutline is not null;

        if (_pane.IsVisible != open)
        {
            _revealLine = true;
            _pane.IsVisible = open;

            // 닫으면 채우던 것은 버린다 — 다시 열면 처음부터.
            if (!open)
            {
                DiscardDraft();
                RefreshInspector();
            }
        }

        RefreshPaneTitle();
        ApplyTimelineRow();
    }

    // 지금의 자리에서 속성을 보인다 — 아래면 칸을 열고, 오른쪽이면 그 칸을 편다.
    private void ShowInspectorArea()
    {
        if (InspectorAtBottom)
        {
            SetPaneOpen(true);
        }
        else
        {
            _inspectorPanel?.SetOpen(true);
        }
    }

    // F4 — 지금 자리의 속성을 열고 닫는다.
    private bool ToggleInspectorArea()
    {
        if (InspectorAtBottom)
        {
            SetPaneOpen(!PaneOpen);
        }
        else
        {
            SetInspectorOpen(!InspectorOpen);
        }

        return true;
    }

    // Esc — 아래 칸이 열려 있으면 닫고, 아니면 고른 것을 놓는다.
    private bool CloseOrRelease()
    {
        // 좁은 창의 겹친 칸이 먼저.
        if (CloseDrawer())
        {
            return true;
        }

        if (PaneOpen)
        {
            ClosePane();
            return true;
        }

        // 바늘(미리 보기 · 타이밍 재생)을 걷는다.
        if (TimelinePlayhead is not null)
        {
            StopTimelinePlayback();
            ShowPlayhead(null);
            return true;
        }

        return ReleasePicks();
    }

    private void ClosePane() => SetPaneOpen(false);

    // 채우던 더하기 · 바꾸기를 버린다 — 줄을 바꾸거나 아래 칸을 닫으면. 이미 쓴 고침은 건드리지 않는다.
    private void DiscardDraft()
    {
        _wordDraft = null;
        _pendingFields.Clear();
        _addChoice = null;
        _addPart = 0;
        _addFor = null;
        _addSearch = string.Empty;
        _replacingCard = null;
        Pending.Clear();
        PendingGaps.Clear();
    }

    private void RefreshPaneTitle()
    {
        LineOutline? outline = ShownOutline;
        OutlineCommand? command = PickedCommand is { } address ? outline?.Steps.SelectMany(s => s.Commands).FirstOrDefault(c => c.Address == address) : null;
        OutlineStep? step = PickedAnchor is { } anchor ? outline?.Steps.FirstOrDefault(s => s.Anchor == anchor) : null;

        _paneTitle.Text = _picked.Count > 1 ? $"커맨드 {_picked.Count}개"
            : command is not null ? CommandTitle(command)
            : PickedWord is { } word ? $"「{word}」 앞"
            : step is not null ? WhereOf(step)
            : "속성";
    }

    // 「「손님이」 앞」 · 「대사 시작」 — 앵커가 글의 어디인가. 박자는 그 낱말(§2.24)로 부른다.
    private string WhereOf(OutlineStep step) => step.Kind switch
    {
        LineAnchorKind.Pre => "대사창이 열리기 전",
        LineAnchorKind.Start => "대사 시작",
        LineAnchorKind.Text when AnchorWord(step.Anchor) is { } word && word != "글 끝" => $"「{word}」 앞",
        LineAnchorKind.Text => "글 끝",
        _ => "대사 끝",
    };

    // 「…에 연출 추가」가 드러낼 자리 — 고른 낱말이 있으면 그 낱말, 아니면 더할 앵커. 없으면 null.
    private string? AddLinkTarget()
        => PickedWord is { } word ? $"「{word}」 앞" : AddTarget() is { } step ? WhereOf(step) : null;

    // 타임라인 머리의 추가 링크 — 지금의 앵커(없으면 start)를 글로 드러낸다. 읽기만인 줄이면 누르지 못하고 까닭이 툴팁에.
    private void RefreshAddLink()
    {
        if (ShownOutline is not { } outline || AddLinkTarget() is not { } where)
        {
            _addLink.IsVisible = false;
            return;
        }

        _addLink.IsVisible = true;
        _addLink.Content = $"＋ {where}에 연출 추가";
        _addLink.IsEnabled = outline.Editable;
        ToolTip.SetTip(_addLink, outline.Editable
            ? $"{where}에 커맨드 · 카드를 더한다 — 자주 쓴 것과 찾기에서 고르면 그 칸만 선다"
            : $"읽기만 — {DirectorText.Clean(outline.ReadOnlyReason)}");
    }

    // 더할 앵커 — 지금의 앵커(고른 커맨드의 앵커, 없으면 고른 앵커), 없으면 start, 그것도 없으면 첫 앵커.
    private OutlineStep? AddTarget()
        => ShownOutline is not { } outline ? null
            : outline.Steps.FirstOrDefault(s => s.Anchor == CurrentAnchor)
              ?? outline.Steps.FirstOrDefault(s => s.Anchor == LineBeatSchedule.StartBeat)
              ?? outline.Steps.FirstOrDefault();

    /// <summary>
    /// 「…에 연출 추가」를 누른 것과 같다 — 그 앵커(없으면 지금의 앵커)를 고르고 속성의 자리에 더하기를 연다. 채우던 것은 버린다.
    /// 읽기만인 줄이면 열지 않고 false — 까닭은 칸에 보인다.
    /// </summary>
    internal bool OpenAdd(string? anchor = null) => StartAdd(null, anchor);

    // 링크, 빠른 추가, 카탈로그가 같은 자리를 쓴다. 박자가 없는 낱말을 start로 바꾸지 않는다.
    private bool StartAdd(CatalogEntry? entry, string? anchor = null)
    {
        if (ShownOutline is not { } outline || SelectedLine is not { } line || _session is null)
        {
            return false;
        }

        if (!outline.Editable)
        {
            _editMessage = $"더하지 못한다 — 읽기만인 줄이다: {DirectorText.Clean(outline.ReadOnlyReason)}";
            RefreshInspector();
            return false;
        }

        int? word = anchor is null ? _pickedWord : null;
        var draft = word is { } i ? _session.PrepareBeat(line, ShownWords[i].Position) : null;
        if (word is not null && draft is null)
        {
            _status.Text = "이 낱말 앞에 새 박자를 놓을 수 없다 — 줄 ID와 남은 박자 이름을 확인한다";
            return false;
        }

        string? target = anchor ?? AddTarget()?.Anchor;
        if (draft is null && !outline.Steps.Any(s => s.Anchor == target))
        {
            return false;
        }

        DiscardDraft();
        _wordDraft = draft;
        _editMessage = null;
        if (entry is not null)
        {
            _addKind = entry.Kind;
            _addFromCards = entry.IsCard;
            _addChoice = entry.Id;
        }

        if (draft is not null)
        {
            RefreshInspector();
        }
        else
        {
            PickStep(target!);
        }

        ShowInspectorArea();
        if (entry is null)
        {
            _addSearchBox?.Focus();
        }

        return true;
    }

    /// <summary>
    /// 빠른 추가 · 찾기에서 그 항목(커맨드 이름 · 카드 ID)을 고른 것과 같다 — 카탈로그 칸의 찾는 말 · 종류와 상관없이 찾는다.
    /// 없거나 · 줄이 없거나 · 읽기만이면 false.
    /// </summary>
    internal bool QuickAdd(string id)
    {
        if (ShownOutline is not { Editable: true } || FindEntry(id) is not { } entry)
        {
            return false;
        }

        return StartAdd(entry);
    }

    // 모든 종류의 어휘와 카드에서 그 ID를 찾는다(명세 표 · 카탈로그 — 화면의 칸이 보이는 것과 상관없이).
    private CatalogEntry? FindEntry(string id)
        => AddKinds.SelectMany(k => CatalogIndex.Commands(Specs, k).Concat(CatalogIndex.Cards(_catalog, k))).FirstOrDefault(e => e.Id == id);

    /// <summary>
    /// 빠른 추가에 서는 것 — 이 대본 파일에서 자주 쓴 커맨드(많이 쓴 차례, 여섯까지). 쓴 것이 모자라면 표정 · 포즈 · 모션 · 이모지 · 자리로 채운다.
    /// </summary>
    internal IReadOnlyList<CatalogEntry> QuickEntries()
    {
        if (SelectedLine is not { } line)
        {
            return [];
        }

        Dictionary<string, CatalogEntry> addable = AddKinds.SelectMany(k => CatalogIndex.Commands(Specs, k)).GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.First());
        IEnumerable<string> used = line.File.Read.Lines
            .SelectMany(l => l.Steps.SelectMany(s => s.Commands))
            .Where(c => c.Spec is { Kind: not CommandKind.Time and not CommandKind.Sound })
            .GroupBy(c => c.Name)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key);
        string[] fallback = ["face", "pose", "motion", "emoji", "left", "right"];

        return [.. used.Concat(fallback).Distinct().Where(addable.ContainsKey).Take(6).Select(id => addable[id])];
    }

    /// <summary>빠른 추가의 찾기에 적는다 — 사람이 적은 것과 같다. 결과가 그 차례로 선다.</summary>
    internal IReadOnlyList<CatalogEntry> SearchAdd(string text)
    {
        _addSearch = text;
        FillAddResults();
        return AddResults;
    }

    /// <summary>빠른 추가의 찾기 결과 — 모든 종류의 커맨드가 먼저, 카드가 뒤. 찾는 말이 없으면 빈 것.</summary>
    internal IReadOnlyList<CatalogEntry> AddResults
        => string.IsNullOrWhiteSpace(_addSearch) ? [] : CatalogIndex.Find(Specs, _catalog, _addKind, AddKinds, _addSearch);

    // 더하기의 첫 화면 — 고른 것이 없을 때: 자주 쓴 것 · 찾기 · (접힌) 종류에서 고르기.
    private void BuildQuickAdd(int build)
    {
        WrapPanel quick = new() { Orientation = Orientation.Horizontal, ItemSpacing = 6, LineSpacing = 6 };

        foreach (CatalogEntry entry in QuickEntries())
        {
            quick.Children.Add(EntryButton(entry, build));
        }

        _inspector.Children.Add(FormGrid.Hint("자주 쓴 것", Palette.Faint));
        _inspector.Children.Add(quick);

        TextBox search = new() { Text = _addSearch, PlaceholderText = _catalog is null ? "커맨드 찾기 — 이름 · 설명" : "커맨드 · 카드 찾기 — 이름 · 설명 · ID", FontSize = 12 };
        search.TextChanged += (_, _) =>
        {
            if (build == _inspectorBuild)
            {
                _addSearch = search.Text ?? string.Empty;
                FillAddResults();
            }
        };
        _addSearchBox = search;
        _addResults = new StackPanel { Spacing = 2 };
        _inspector.Children.Add(search);
        _inspector.Children.Add(_addResults);
        FillAddResults();
    }

    private void FillAddResults()
    {
        if (_addResults is not { } results)
        {
            return;
        }

        results.Children.Clear();
        int build = _inspectorBuild;
        IReadOnlyList<CatalogEntry> found = AddResults;

        foreach (CatalogEntry entry in found.Take(12))
        {
            Border row = new()
            {
                Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 3),
                Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
                Child = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Children =
                    {
                        Palette.Dot(entry.Kind, 7),
                        new TextBlock { Text = entry.IsCard ? $"카드 {entry.Id}" : entry.Id, FontFamily = Palette.Mono, FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
                        new TextBlock { Text = entry.IsCard ? entry.Name : entry.Summary, FontSize = 11, Foreground = Palette.Faint, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
                    },
                },
            };
            row.PointerPressed += (_, _) =>
            {
                if (build == _inspectorBuild)
                {
                    StartAdd(entry, PickedAnchor);
                }
            };
            results.Children.Add(row);
        }

        if (!string.IsNullOrWhiteSpace(_addSearch) && found.Count == 0)
        {
            results.Children.Add(FormGrid.Hint("찾은 것이 없다", Palette.Faint));
        }
        else if (found.Count > 12)
        {
            results.Children.Add(FormGrid.Hint($"… {found.Count - 12}개 더 — 낱말을 더 적는다", Palette.Faint));
        }
    }

    private Button EntryButton(CatalogEntry entry, int build)
    {
        Button button = new()
        {
            Padding = new Thickness(8, 3),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                Children = { Palette.Dot(entry.Kind), new TextBlock { Text = entry.Id, FontFamily = Palette.Mono, FontSize = 12 } },
            },
        };
        ToolTip.SetTip(button, $"{CommandKinds.Label(entry.Kind)} — {entry.Summary}");
        button.Click += (_, _) =>
        {
            if (build == _inspectorBuild)
            {
                StartAdd(entry, PickedAnchor);
            }
        };
        return button;
    }
}
