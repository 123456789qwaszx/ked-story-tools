using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Catalog;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// F2로 명세 왼쪽에 카탈로그를 열면 고른 종류의 커맨드와 카드가 보인다.
/// 항목을 누르면 고른 줄의 더하기 칸이 그것으로 선다(K7-2) — 넣는 길은 더하기(K4-3)의 것 그대로다.
/// 커맨드를 하나 고른 채면 커맨드마다 "바꾸기"가 선다(K7-3) — 제자리에서 바꾸고(<see cref="ReplaceCommand"/>) 슬롯 · 길이 · 이징을 옮겨 적는다.
/// 무엇을 보일지는 도메인 <see cref="CatalogIndex"/>가 셈한다.
/// </summary>
public partial class MainWindow
{
    private const double DefaultCatalogWidth = 280;

    // 좁은 본문에서도 종류와 검색창을 사용할 최소 폭.
    private const double CatalogMin = 156;

    private readonly StackPanel _catalogList = new() { Spacing = 2 };
    private readonly TextBox _catalogQuery = new() { PlaceholderText = "커맨드 · 카드 찾기 — 이름 · 설명", FontSize = 12 };
    private readonly Dictionary<CommandKind, ToggleButton> _catalogKindButtons = [];
    private (string Id, bool Card)? _catalogSelection;
    internal Border? HighlightedCatalogRow { get; private set; }
    private CommandKind _catalogKind = CommandKind.Acting;
    private double _catalogWidth = DefaultCatalogWidth;
    private IReadOnlyList<CatalogEntry> _catalogShown = [];

    // 두 묶음의 접힘 — 제목을 눌러 접고 편다. 찾는 중에는 접힘을 따지지 않는다(찾은 것은 다 보인다).
    private bool _foldCommands;
    private bool _foldCards;
    private readonly List<string> _catalogRows = [];

    // 바꾸기 — 고른 커맨드와, 꼭 적는 칸이 비어 바로 바꾸지 못해 채우고 있는 새 커맨드.
    private CommandAddress? _replaceTarget;
    private PendingCommand? _replaceWith;

    // 명세의 대상이 변경될 때만 해당 행으로 스크롤한다.
    private string? _catalogReplaceKey;

    /// <summary>바꾸려고 채우고 있는 새 커맨드. 없으면 null.</summary>
    internal PendingCommand? ReplacePending => _replaceWith;

    /// <summary>바꿀 수 있는 커맨드 — 고칠 수 있는 줄에서 하나만 골랐을 때 그것.</summary>
    private OutlineCommand? ReplaceableCommand
        => _picked.Count == 1 && ShownOutline is { Editable: true } outline
            ? outline.Steps.SelectMany(s => s.Commands).FirstOrDefault(c => c.Address == _picked[0])
            : null;

    /// <summary>카탈로그 칸이 펴져 있는가.</summary>
    internal bool CatalogOpen => ConsoleOpen;

    /// <summary>카탈로그 칸이 보이는 종류.</summary>
    internal CommandKind CatalogKind => _catalogKind;

    /// <summary>카탈로그 칸에 지금 보이는 항목 — 커맨드가 먼저, 카드가 뒤.</summary>
    internal IReadOnlyList<CatalogEntry> CatalogShown => _catalogShown;

    /// <summary>카탈로그 칸에 지금 줄로 선 항목의 ID — 접은 묶음의 것은 빠진다.</summary>
    internal IReadOnlyList<string> CatalogRows => _catalogRows;

    /// <summary>"커맨드" · "카드" 묶음의 접힘.</summary>
    internal (bool Commands, bool Cards) CatalogFolds => (_foldCommands, _foldCards);

    /// <summary>"커맨드"(true)나 "카드"(false) 묶음을 접거나 편다 — 제목을 누른 것과 같다. 창의 꼴과 함께 기억한다.</summary>
    internal void SetCatalogFold(bool commands, bool folded)
    {
        if (commands)
        {
            _foldCommands = folded;
        }
        else
        {
            _foldCards = folded;
        }

        RefreshCatalogColumn();
    }

    /// <summary>카탈로그 칸의 폭 — 접어 두었으면 편 때의 폭.</summary>
    internal double CatalogWidth => _catalogWidth;

    private Control BuildCatalogPanel()
    {
        WrapPanel kinds = new() { Orientation = Orientation.Horizontal, ItemSpacing = 4, LineSpacing = 4 };
        foreach (CommandKind kind in AddKinds)
        {
            ToggleButton button = new()
            {
                IsChecked = kind == _catalogKind,
                Classes = { "compact" },
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 5,
                    Children = { Palette.Dot(kind), new TextBlock { Text = CommandKinds.Label(kind), FontSize = 12 } },
                },
            };
            button.Click += (_, _) =>
            {
                _catalogQuery.Clear();
                ChooseCatalogKind(kind);
            };
            _catalogKindButtons.Add(kind, button);
            kinds.Children.Add(button);
        }

        _catalogQuery.PlaceholderText = "커맨드 · 카드 찾기";
        _catalogQuery.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
                e.Handled = CloseOrRelease();
        };
        _catalogQuery.TextChanged += (_, _) => RefreshCatalogColumn();
        StackPanel head = new()
        {
            Spacing = 4, Margin = new Thickness(8, 6),
            Children = { kinds, _catalogQuery },
        };
        DockPanel.SetDock(head, Dock.Top);

        DockPanel panel = new()
        {
            Children =
            {
                head,
                new ScrollViewer
                {
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Content = new Border { Padding = new Thickness(10, 0, 10, 10), Child = _catalogList },
                },
            },
        };

        RefreshCatalogColumn();
        return panel;
    }

    /// <summary>카탈로그 칸이 보일 종류를 고른다.</summary>
    internal void ChooseCatalogKind(CommandKind kind)
    {
        _catalogKind = kind;

        foreach ((CommandKind each, ToggleButton button) in _catalogKindButtons)
        {
            button.IsChecked = each == kind;
        }

        RefreshCatalogColumn();
    }

    // TextChanged는 디스패처를 한 번 돈 뒤에 온다 — 테스트가 바로 읽을 수 있게 여기서 채운다(줄 찾기의 SearchFor와 같다).
    /// <summary>
    /// 카탈로그의 항목(커맨드 이름이나 카드 ID)을 누른 것과 같다 — 고른 줄의 더하기 칸이 그것으로 선다(K7-2).
    /// 넣을 앵커는 <b>고른 커맨드의 앵커 → 고른 앵커 → <c>start</c></b> 차례로 미리 고른다 — 칸에서 바꿀 수 있다.
    /// 칸에 보이지 않는 항목, 고른 줄이 없거나 읽기만인 줄이면 세우지 않고 false — 까닭은 상태 줄이나 오른쪽에 보인다.
    /// </summary>
    internal bool AddFromCatalog(string id)
    {
        if (_catalogShown.FirstOrDefault(e => e.Id == id) is not { } entry)
        {
            return false;
        }

        if (ShownOutline is not { } outline)
        {
            _status.Text = $"줄을 먼저 고른다 — {entry.Id}를 넣을 줄이 없다";
            return false;
        }

        if (!outline.Editable)
        {
            _editMessage = $"{entry.Id}를 넣지 못한다 — 읽기만인 줄이다: {DirectorText.Clean(outline.ReadOnlyReason)}";
            RefreshInspector();
            return false;
        }

        if ((_addChoice == entry.Id && _addFromCards == entry.IsCard && HasDraft && PickedCommand == null)
            || (!entry.IsCard && (ReplaceableCommand?.Name == id || _replaceWith?.Spec.Name == id)))
        {
            SetConsoleOpen(true);
            return true;
        }

        // 빠른 추가와 같은 길 — 그 항목의 칸이 속성 창에 선다(닫혀 있으면 연다).
        return StartAdd(entry);
    }

    // ── 바꾸기(K7-3) ────────────────────────────────────────────────────────

    /// <summary>
    /// 고른 커맨드를 카탈로그의 그 커맨드로 바꾼다 — "바꾸기"를 누른 것과 같다. 슬롯 · 길이 · 이징을 옮겨 적고(<see cref="CommandSwap"/>),
    /// 꼭 적는 칸이 다 차 있으면 바로 바꾼다(되돌리기 한 칸). 비어 있으면 속성 창에 채울 칸이 서고 null이다 — 채워서 <see cref="CommitReplace"/>.
    /// 하나만 고르지 않았거나 · 읽기만인 줄이거나 · 칸에 보이지 않거나 · 같은 커맨드면 아무것도 하지 않고 null.
    /// </summary>
    internal EditOutcome? ReplaceFromCatalog(string name)
    {
        if (ReplaceableCommand is not { } command
            || name == command.Name
            || _catalogShown.All(e => e.IsCard || e.Id != name)
            || !Specs.TryGet(name, out StageCommandSpec spec))
        {
            return null;
        }

        PendingCommand pending = new(spec, command.Address.Anchor);
        CommandSwap.Carry(command.Args, spec).CopyTo(pending.Values, 0);

        _replaceTarget = command.Address;
        _replaceWith = pending;
        _editMessage = null;

        if (Complete(pending))
        {
            return CommitReplace();
        }

        RefreshInspector();
        SetConsoleOpen(true);
        return null;
    }

    /// <summary>채운 새 커맨드로 바꾼다 — 거절되면 채우던 칸이 그대로 남고 까닭이 오른쪽에 뜬다.</summary>
    internal EditOutcome? CommitReplace()
    {
        if (_replaceTarget is not { } target || _replaceWith is not { } pending)
        {
            return null;
        }

        if (!LineEditor.TryComposeArguments(pending.Spec, pending.Values, out IReadOnlyList<string> arguments, out string error))
        {
            _editMessage = $"바꾸지 않았다 — {error}";
            RefreshInspector();
            return null;
        }

        EditOutcome? outcome = ApplyEdit(new ReplaceCommand(target, pending.Spec.Name, arguments));

        if (outcome is { Ok: true })
        {
            CancelReplace();
        }

        return outcome;
    }

    /// <summary>채우던 바꾸기를 그만둔다.</summary>
    internal void CancelReplace()
    {
        _replaceTarget = null;
        _replaceWith = null;
        RefreshInspector();
    }

    // 꼭 적는 칸이 모두 찼는가.
    private static bool Complete(PendingCommand pending)
        => pending.Spec.Args.Select((arg, i) => arg.Optional || pending.Values[i].Length > 0).All(filled => filled);

    // 고른 것이 바뀌면 채우던 바꾸기는 버린다.
    private void ForgetStaleReplace()
    {
        if (_replaceTarget is { } target && (_picked.Count != 1 || _picked[0] != target))
        {
            _replaceTarget = null;
            _replaceWith = null;
        }
    }

    // 명세를 바꿀 때만 목록을 따라간다. 입력 중에는 사용자가 둘러보는 분류와 검색어를 유지한다.
    private void SyncCatalogReplace()
    {
        OutlineCommand? command = _picked.Count == 1 && PickedCommand is { } address
            ? ShownOutline?.Steps.SelectMany(s => s.Commands).FirstOrDefault(c => c.Address == address)
            : null;
        CardGroup? card = PickedCardGroup;
        (string Id, bool Card)? selection = _replaceWith is { } replacement ? (replacement.Spec.Name, false)
            : command is not null ? (command.Name, false)
            : card is not null ? (card.CardId, true)
            : _picked.Count == 0 && (PickedAnchor is not null || _wordDraft is not null) && _addChoice is { } choice
                ? (choice, _addFromCards) : null;
        string key = $"{command?.Address}|{command?.Name}|{card?.Tag}|{selection}|{ShownOutline?.Editable}";
        if (_catalogReplaceKey == key) return;

        _catalogReplaceKey = key;
        _catalogSelection = selection;
        RevealCatalogSelection();
        _consoleScroll.Offset = default;
    }

    private void RevealCatalogSelection()
    {
        if (_catalogSelection is { } selected && FindEntry(selected.Id) is { } entry)
        {
            if (!_catalogShown.Any(e => e.Id == selected.Id && e.IsCard == selected.Card))
                _catalogQuery.Clear();
            if (selected.Card) _foldCards = false;
            else _foldCommands = false;
            ChooseCatalogKind(entry.Kind);
        }
        else
        {
            RefreshCatalogColumn();
        }
    }

    private void BuildReplaceSection(OutlineCommand command, int build)
    {
        if (_replaceTarget != command.Address || _replaceWith is not { } pending)
        {
            return;
        }

        _inspector.Children.Add(new Border
        {
            BorderBrush = Palette.Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Margin = new Thickness(0, 8, 0, 0),
            Padding = new Thickness(0, 10, 0, 0),
            Child = new TextBlock { Text = $"{command.Name} → {pending.Spec.Name}로 바꾸기", FontWeight = FontWeight.SemiBold, FontSize = 13 },
        });
        _inspector.Children.Add(FormGrid.Hint("슬롯 · 길이 · 이징은 옮겨 적었다. 앵커와 지연은 그대로다. 꼭 적는 칸을 채워 \"바꾸기\".", Palette.Faint));
        _inspector.Children.Add(BuildPending(pending, [pending.Anchor], build));

        Button replace = new() { Content = "바꾸기" };
        replace.Click += (_, _) => CommitReplace();

        Button cancel = new() { Content = "그만두기" };
        cancel.Click += (_, _) => CancelReplace();

        _inspector.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 6, 0, 0), Children = { replace, cancel } });
    }

    /// <summary>카탈로그 칸의 찾기 칸에 적는다 — 사람이 적은 것과 같다.</summary>
    internal void FindInCatalog(string text)
    {
        _catalogQuery.Text = text;
        RefreshCatalogColumn();
    }

    internal void SetCatalogOpen(bool open) => SetConsoleOpen(open);

    internal void SetCatalogWidth(double width)
    {
        if (width < CatalogMin) return;
        _catalogWidth = width;
        _catalogPane.Width = width;
    }

    /// <summary>카탈로그 칸을 다시 짓는다 — 종류 · 찾는 낱말 · 연 대본(명세 표) · 연 카드가 바뀌면.</summary>
    private void RefreshCatalogColumn()
    {
        string query = _catalogQuery.Text ?? string.Empty;
        bool finding = !string.IsNullOrWhiteSpace(query);

        _catalogShown = CatalogIndex.Find(Specs, _catalog, _catalogKind, AddKinds, query);
        _catalogList.Children.Clear();
        _catalogRows.Clear();
        HighlightedCatalogRow = null;

        List<CatalogEntry> commands = _catalogShown.Where(e => !e.IsCard).ToList();
        List<CatalogEntry> cards = _catalogShown.Where(e => e.IsCard).ToList();

        if (finding && _catalogShown.Count == 0)
            _catalogList.Children.Add(FormGrid.Hint("검색 결과가 없습니다.", Palette.Faint));

        OutlineCommand? replaceable = ReplaceableCommand;
        CardGroup? replaceableCard = ShownOutline is { Editable: true } ? PickedCardGroup : null;

        bool showCommands = finding || !_foldCommands;
        _catalogList.Children.Add(SectionTitle(finding ? "커맨드" : $"{CommandKinds.Label(_catalogKind)}의 커맨드 {commands.Count}", finding ? null : showCommands, commands: true));

        if (showCommands)
        {
            foreach (CatalogEntry entry in commands)
            {
                _catalogList.Children.Add(Pressable(CommandRow(entry, finding, replaceable?.Name), entry));
                _catalogRows.Add(entry.Id);
            }
        }

        bool showCards = finding || !_foldCards;
        _catalogList.Children.Add(SectionTitle(finding ? "카드" : $"카드 {cards.Count}", finding ? null : showCards, commands: false));

        if (!showCards)
        {
            return;
        }

        if (_catalog is null)
        {
            _catalogList.Children.Add(FormGrid.Hint("☰의 \"카드 폴더…\"로 카탈로그를 고르면 이 종류의 카드가 여기 선다.", Palette.Faint));
        }
        else if (cards.Count == 0 && !finding)
        {
            _catalogList.Children.Add(FormGrid.Hint("이 종류의 카드는 없다.", Palette.Faint));
        }

        foreach (CatalogEntry entry in cards)
        {
            _catalogList.Children.Add(Pressable(CardRow(entry, finding, replaceableCard), entry));
            _catalogRows.Add(entry.Id);
        }
    }

    // 누르면 넣을 칸이 선다. 투명한 바탕이 있어야 빈 곳을 눌러도 잡힌다.
    private Control Pressable(Border row, CatalogEntry entry)
    {
        bool selected = _catalogSelection == (entry.Id, entry.IsCard);
        row.Background = selected ? Palette.Picked : Brushes.Transparent;
        row.BorderThickness = new Thickness(1);
        row.BorderBrush = selected ? Palette.PickedEdge : Brushes.Transparent;
        row.Cursor = new Cursor(StandardCursorType.Hand);
        row.PointerPressed += (_, _) => AddFromCatalog(entry.Id);
        if (selected)
        {
            HighlightedCatalogRow = row;
            row.AttachedToVisualTree += (_, _) =>
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (HighlightedCatalogRow == row && CatalogOpen) row.BringIntoView();
                }, Avalonia.Threading.DispatcherPriority.Loaded);
        }
        else
        {
            row.PointerEntered += (_, _) => row.Background = Palette.Raised;
            row.PointerExited += (_, _) => row.Background = Brushes.Transparent;
        }
        return row;
    }

    // 묶음의 제목 — open이 null이면(찾는 중) 접을 수 없는 글이고, 아니면 눌러 접고 편다.
    private Control SectionTitle(string text, bool? open, bool commands)
    {
        TextBlock title = new()
        {
            Text = open is null ? text : $"{(open.Value ? "▾" : "▸")} {text}",
            FontSize = 11,
            FontWeight = FontWeight.SemiBold,
            Foreground = Palette.Dim,
        };

        if (open is not { } isOpen)
        {
            title.Margin = new Thickness(0, 10, 0, 2);
            return title;
        }

        Border pressable = new()
        {
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand),
            Margin = new Thickness(0, 10, 0, 2),
            Child = title,
        };
        pressable.PointerPressed += (_, _) => SetCatalogFold(commands, isOpen);
        ToolTip.SetTip(pressable, isOpen ? "접는다" : "편다");
        return pressable;
    }

    private Border CommandRow(CatalogEntry entry, bool showKind, string? replacing)
    {
        WrapPanel head = new() { ItemSpacing = 6, LineSpacing = 2 };

        // 고른 커맨드를 이것으로 바꾼다 — 단추가 누르기를 받아 줄의 누르기(넣기)는 일어나지 않는다.
        if (replacing is not null && replacing != entry.Id)
        {
            Button replace = new() { Content = "바꾸기", Classes = { "small" }, VerticalAlignment = VerticalAlignment.Center };
            replace.Click += (_, _) => ReplaceFromCatalog(entry.Id);
            ToolTip.SetTip(replace, $"고른 {replacing}를 {entry.Id}로 바꾼다 — 되돌리기 한 칸");
            head.Children.Add(replace);
        }

        if (showKind)
        {
            head.Children.Add(Palette.Dot(entry.Kind));
        }

        head.Children.Add(new TextBlock { Text = entry.Name switch { "face" => "표정 바꾸기 · face", "face_swap" => "표정 전환 · face_swap", _ => entry.Name }, FontFamily = Palette.Mono, FontSize = 12, FontWeight = FontWeight.SemiBold });

        StackPanel body = new() { Spacing = 1, Children = { head } };

        if (SelectedSlot is { } slot && CharacterCommands.TakesSlot(entry.Id))
        {
            var chip = Palette.Chip(slot);
            ToolTip.SetTip(chip, "이 시점에 대상이 존재하면 새 명령의 슬롯 칸에 자동으로 입력합니다.");
            head.Children.Add(chip);
        }

        if (entry.Summary.Length > 0)
        {
            body.Children.Add(new TextBlock { Text = entry.Summary, FontSize = 11, Foreground = Palette.Dim, TextWrapping = TextWrapping.Wrap });
        }

        if (entry.Fields.Count > 0)
        {
            body.Children.Add(new TextBlock { Text = string.Join(" · ", entry.Fields), FontSize = 11, Foreground = Palette.Faint, TextWrapping = TextWrapping.Wrap });
        }

        return new Border { Padding = new Thickness(6, 4), CornerRadius = new CornerRadius(4), Child = body };
    }

    private Border CardRow(CatalogEntry entry, bool showKind, CardGroup? replacing)
    {
        WrapPanel head = new() { ItemSpacing = 6, LineSpacing = 2 };

        // 고른 카드를 이 카드로 바꾼다(K7-5) — 단추가 누르기를 받아 줄의 누르기(넣기)는 일어나지 않는다.
        if (replacing is not null && replacing.CardId != entry.Id)
        {
            Button replace = new() { Content = "바꾸기", Classes = { "small" }, VerticalAlignment = VerticalAlignment.Center };
            replace.Click += (_, _) => ReplaceCardFromCatalog(entry.Id);
            ToolTip.SetTip(replace, $"고른 카드 {replacing.Tag}를 {entry.Id}로 바꾼다 — 칸을 채워 넣으면 되돌리기 한 칸");
            head.Children.Add(replace);
        }

        if (showKind)
        {
            head.Children.Add(Palette.Dot(entry.Kind));
        }

        head.Children.Add(Palette.Chip(entry.Id, font: Palette.Mono));
        head.Children.Add(new TextBlock { Text = entry.Name, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });

        if (WikiButton(entry.Id) is { } wiki)
        {
            head.Children.Add(wiki);
        }

        StackPanel body = new() { Spacing = 2, Children = { head } };

        if (entry.Fields.Count > 0)
        {
            body.Children.Add(new TextBlock { Text = string.Join(" · ", entry.Fields), FontSize = 11, FontFamily = Palette.Mono, Foreground = Palette.Faint, TextWrapping = TextWrapping.Wrap });
        }

        return new Border { Padding = new Thickness(6, 4), CornerRadius = new CornerRadius(4), Child = body };
    }
}
