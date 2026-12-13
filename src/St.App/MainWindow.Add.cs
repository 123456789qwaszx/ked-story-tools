using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Catalog;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// 더하기(K4-3) — 고른 앵커에 그 종류의 어휘에서 커맨드 하나를, 또는 카드 한 장을 펼쳐 넣는다(docs/PLAN.md §4.4).
/// 넣기 전에 칸을 채운다 — 카드의 채울 자리(표정 · 인물 …)와 슬롯은 줄마다 다르다.
/// 카드 한 장은 조작 여럿이지만 되돌리기 한 칸이고, 카드에서 온 커맨드는 줄 끝에 출처(<c>// card:ID</c>)를 든다.
/// </summary>
public partial class MainWindow
{
    /// <summary>넣으려고 채우고 있는 커맨드 하나.</summary>
    internal sealed class PendingCommand(StageCommandSpec spec, string anchor)
    {
        public StageCommandSpec Spec { get; } = spec;

        /// <summary>넣을 앵커 — 카드가 적은 앵커가 이 줄에 없으면 고른 앵커다.</summary>
        public string Anchor { get; set; } = anchor;

        /// <summary>칸마다 적을 글. 빈 글이면 적지 않는다.</summary>
        public string[] Values { get; } = new string[spec.Args.Count];

        /// <summary>카드의 채울 자리 이름(표정 · 인물 …) — 채워야 하는 칸에만.</summary>
        public string?[] Placeholders { get; } = new string?[spec.Args.Count];
    }

    private CardCatalog? _catalog;

    // 연 대본의 명세 표 — 열지 않았으면 코어의 것.
    private StageCommandSpecTable Specs => _session?.Specs ?? StageCommandSpecTable.Default;
    private CommandKind _addKind = CommandKind.Acting;
    // 고른 것이 카드인가 — 고를 때(ChooseAdd · 빠른 추가 · 카탈로그) 정해진다.
    private bool _addFromCards;
    private string? _addChoice;
    private int _addPart;
    private string? _addFor;

    /// <summary>넣으려고 채우고 있는 커맨드 — 어휘면 하나, 카드면 그 묶음의 것 전부.</summary>
    internal List<PendingCommand> Pending { get; } = [];

    // 채우고 있는 커맨드마다의 칸 — Pending과 같은 차례. 오른쪽을 다시 지을 때마다 새로 선다.
    private readonly List<FormGrid> _pendingFields = [];

    /// <summary>채우고 있는 커맨드의 그 이름의 슬롯 칸에 보이는 후보 — 자리의 이름과 그 아래 딱지가 적는 글.</summary>
    internal IReadOnlyList<(string Title, IReadOnlyList<string> Keys)> PendingSlotGroups(int command, string label)
        => command < _pendingFields.Count && _pendingFields[command].Cell(label) is { } cell ? ArgField.SlotGroups(cell) : [];

    /// <summary>카드가 함께 두는 간격(앵커 · 길이).</summary>
    internal List<(string Anchor, string Duration)> PendingGaps { get; } = [];

    /// <summary>연 카탈로그. 고르지 않았으면 null.</summary>
    internal CardCatalog? Catalog => _catalog;

    // ── 카탈로그 ────────────────────────────────────────────────────────────

    private async Task PickCatalogAsync()
    {
        IReadOnlyList<IStorageFolder> picked = await StorageProvider.OpenFolderPickerAsync(
            new FolderPickerOpenOptions { Title = "카드 카탈로그 폴더(cards.json · kinds.json이 든 곳)를 고른다", AllowMultiple = false });

        if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } path)
        {
            SetCatalog(path);
        }
    }

    /// <summary>카탈로그 폴더를 열고 이 대본에 기억해 둔다. 읽지 못하면 까닭을 상태에 적고 false.</summary>
    internal bool SetCatalog(string folder)
    {
        try
        {
            _catalog = CardCatalog.Load(folder);
        }
        catch (InvalidDataException exception)
        {
            _status.Text = $"카드를 읽지 못했다 — {exception.Message}";
            return false;
        }

        if (_session is not null)
        {
            _settings.Catalogs[_session.Root] = folder;
            _settings.Save(_settingsPath);
        }

        _status.Text = $"카드 {_catalog.Cards.Count}장을 읽었다 — {folder}";

        // 카드의 이름과 "일부"는 카탈로그로 안다 — 줄을 다시 편다.
        ShowSelectedLine();
        RefreshCatalogColumn();
        return true;
    }

    private void LoadRememberedCatalog()
    {
        _catalog = null;

        if (_session is not null && _settings.Catalogs.TryGetValue(_session.Root, out string? folder) && Directory.Exists(folder))
        {
            try
            {
                _catalog = CardCatalog.Load(folder);
            }
            catch (InvalidDataException)
            {
                // 기억해 둔 폴더가 바뀌었다 — 카드 없이 연다. "카드 폴더…"로 다시 고른다.
            }
        }

        // 대본이 바뀌면 명세 표와 카드가 함께 바뀐다.
        RefreshCatalogColumn();
    }

    // ── 더하기의 칸 ─────────────────────────────────────────────────────────

    private void BuildAddSection(string anchor, string where, bool editable)
    {
        if (!editable)
        {
            return;
        }

        // 다른 앵커로 옮겼으면 채우던 것을 새 앵커에 맞춰 다시 짓는다.
        string target = $"{_shownLine}|{anchor}";

        if (_addFor != target)
        {
            _addFor = target;
            RebuildPending(anchor);
        }

        int build = _inspectorBuild;

        _inspector.Children.Add(new Border
        {
            BorderBrush = Palette.Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Margin = new Thickness(0, 8, 0, 0),
            Padding = new Thickness(0, 10, 0, 0),
            Child = new TextBlock
            {
                Text = _replacingCard is { } old ? $"카드 {old.Tag}를 바꾸기 — {where}에" : $"{where}에 더하기",
                FontWeight = FontWeight.SemiBold,
                FontSize = 13,
            },
        });

        if (_replacingCard is { } replacing)
        {
            _inspector.Children.Add(FormGrid.Hint(
                $"넣으면 {replacing.Tag}의 커맨드 {replacing.Commands.Count}개를 빼고 이 카드를 넣는다 — 되돌리기 한 칸. 슬롯과 앵커는 {replacing.Tag}의 것을 옮겨 적었다 — 옛 카드가 있던 자리에 선다. 간격 · 지연은 건드리지 않는다.",
                Palette.Dim));
        }

        // 고른 것이 없으면 — 자주 쓴 것 · 찾기, 그리고 접힌 「종류에서 고르기」(이름을 모를 때 둘러본다). 고르면 그 칸만 선다(§2.20).
        if (_addChoice is null && _replacingCard is null)
        {
            BuildQuickAdd(build);
            _inspector.Children.Add(new Expander
            {
                Header = new TextBlock { Text = "종류에서 고르기", FontSize = 12, Foreground = Palette.Dim },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Content = BuildKindPickers(build),
            });
            return;
        }

        if (_addChoice is { } chosen && _replacingCard is null)
        {
            Button other = new() { Content = "다른 것", Padding = new Thickness(8, 1), FontSize = 11, MinHeight = 0 };
            other.Click += (_, _) =>
            {
                if (build == _inspectorBuild)
                {
                    _addChoice = null;
                    RebuildPendingForPicked();
                }
            };

            _inspector.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children =
                {
                    Palette.Dot(_addKind),
                    new TextBlock { Text = _addFromCards ? $"카드 {chosen}" : chosen, FontFamily = Palette.Mono, FontSize = 13, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                    other,
                },
            });
        }
        else
        {
            _inspector.Children.Add(BuildKindPickers(build));
        }

        BuildPendingSection(build);
    }

    // 종류 → 그것 — 둘러보며 고르는 칸(접힌 「종류에서 고르기」와 카드 바꾸기에서). 그 종류의 커맨드 뒤에 카드가 한 목록에 선다
    // (§2.27 — 커맨드와 카드를 먼저 가르는 「무엇을」은 걷었다). 카드를 바꾸는 중이면 카드만.
    private FormGrid BuildKindPickers(int build)
    {
        // 종류 — 연출가의 종류.
        ComboBox kinds = new()
        {
            ItemsSource = AddKinds.Select(CommandKinds.Label).ToList(),
            SelectedIndex = Array.IndexOf(AddKinds, _addKind),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        kinds.SelectionChanged += (_, _) =>
        {
            if (build == _inspectorBuild && kinds.SelectedIndex >= 0)
            {
                ChooseAddKind(AddKinds[kinds.SelectedIndex]);
            }
        };

        IReadOnlyList<(string Id, string Label, bool IsCard)> choices = AddChoices();
        ComboBox choice = new()
        {
            ItemsSource = choices.Select(c => c.Label).ToList(),
            SelectedIndex = _addChoice is null ? -1 : choices.ToList().FindIndex(c => c.Id == _addChoice && c.IsCard == _addFromCards),
            PlaceholderText = _replacingCard is not null ? "카드를 고른다" : _catalog is null ? "커맨드를 고른다" : "커맨드나 카드를 고른다",
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        choice.SelectionChanged += (_, _) =>
        {
            if (build == _inspectorBuild && choice.SelectedIndex >= 0)
            {
                ChooseAdd(choices[choice.SelectedIndex].Id);
            }
        };

        FormGrid pickers = new();
        pickers.Add("종류", kinds);
        pickers.Add(_replacingCard is not null ? "카드" : "그것", choice);
        return pickers;
    }

    // 고른 것의 칸 — 카드의 묶음 · 채울 칸 · 간격 · 넣기.
    private void BuildPendingSection(int build)
    {
        if (_addFromCards && PickedCard() is { } card)
        {
            BuildCardNotes(card, build);
        }

        List<string> anchors = ShownOutline!.Steps.Select(s => s.Anchor).ToList();
        if (FreshBeat is { } name)
        {
            anchors.Add(name);
        }
        _pendingFields.Clear();

        for (int i = 0; i < Pending.Count; i++)
        {
            _inspector.Children.Add(BuildPending(Pending[i], anchors, build));
        }

        foreach ((string anchor, string duration) in PendingGaps)
        {
            _inspector.Children.Add(FormGrid.Hint($"간격 — 「{AnchorWord(anchor)}」에 {TimeText.Format(DurationToken.TryParseSeconds(duration, out float seconds) ? seconds : 0f)}", Palette.Dim));
        }

        if (Pending.Count > 0 || PendingGaps.Count > 0)
        {
            Button insert = new() { Content = _replacingCard is not null ? "바꾸기" : _addFromCards ? "이 카드 넣기" : "넣기" };
            insert.Click += (_, _) => InsertPending();

            StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 6, 0, 0), Children = { insert } };

            if (_replacingCard is not null)
            {
                Button cancel = new() { Content = "그만두기" };
                cancel.Click += (_, _) => CancelCardReplace();
                buttons.Children.Add(cancel);
            }

            _inspector.Children.Add(buttons);
        }
    }

    // 카드의 글(의도 · 언제)은 보이지 않는다 — 팀의 위키에 있다(D17 · U10). 위키로 가는 단추와, 넣기에 쓰는 꼴(묶음 · 본보기의 줄)만.
    private void BuildCardNotes(Card card, int build)
    {
        if (WikiButton(card.Id) is { } wiki)
        {
            _inspector.Children.Add(wiki);
        }

        if (card.Parts.Count > 1)
        {
            ComboBox parts = new()
            {
                ItemsSource = card.Parts.Select(p => p.Title).ToList(),
                SelectedIndex = Math.Clamp(_addPart, 0, card.Parts.Count - 1),
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            parts.SelectionChanged += (_, _) =>
            {
                if (build == _inspectorBuild && parts.SelectedIndex >= 0)
                {
                    ChooseCardPart(parts.SelectedIndex);
                }
            };

            FormGrid grid = new();
            grid.Add("묶음", parts);
            _inspector.Children.Add(grid);
        }

        CardPart part = card.Parts[Math.Clamp(_addPart, 0, card.Parts.Count - 1)];

        if (part.Example.Length > 0)
        {
            _inspector.Children.Add(FormGrid.Hint($"본보기의 줄 — {part.Example}", Palette.Faint));
        }
    }

    private Control BuildPending(PendingCommand pending, IReadOnlyList<string> anchors, int build)
    {
        StackPanel head = new()
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                Palette.Dot(pending.Spec.Kind),
                new TextBlock { Text = pending.Spec.Name, FontFamily = Palette.Mono, FontSize = 13, FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = pending.Spec.Summary, FontSize = 11, Foreground = Palette.Faint, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
            },
        };

        FormGrid fields = new();
        _pendingFields.Add(fields);

        var choices = anchors.Select(a => new AnchorChoice(a, AnchorWord(a), false)).ToList();
        ComboBox anchor = new() { ItemsSource = choices, SelectedItem = choices.FirstOrDefault(a => a.Name == pending.Anchor), HorizontalAlignment = HorizontalAlignment.Stretch };
        anchor.SelectionChanged += (_, _) =>
        {
            if (build == _inspectorBuild && anchor.SelectedItem is AnchorChoice { Name: { } picked })
            {
                pending.Anchor = picked;

                // 슬롯의 후보는 넣을 자리에 살아 있는 것이다 — 앵커가 바뀌면 다시 센다.
                if (pending.Spec.Args.Any(a => a.Kind == ArgKind.Slot))
                {
                    RefreshInspector();
                }
            }
        };

        // 넣을 자리 — 그 앵커의 마지막 커맨드 뒤다. 슬롯의 후보와 풀이를 거기서 센다.
        int at = LineAfterAnchor(pending.Anchor);

        // 도감의 표정 · 옷은 같은 커맨드의 다른 칸(캐릭터 · 포즈 · 슬롯)을 본다 — 그 칸을 채우면 다시 세운다.
        List<BookChoices> books = [];

        string? ValueOf(string name)
        {
            for (int a = 0; a < pending.Spec.Args.Count; a++)
            {
                if (pending.Spec.Args[a].Name == name)
                {
                    return pending.Values[a] is { Length: > 0 } written ? written : null;
                }
            }

            return null;
        }

        foreach (int i in Enumerable.Range(0, pending.Spec.Args.Count).OrderBy(i => FieldPriority(pending.Spec.Name, pending.Spec.Args[i])))
        {
            int index = i;
            CommandArgSpec spec = pending.Spec.Args[i];
            BookChoices? book = BookFor(pending.Spec.Name, spec, ValueOf, at);

            if (book is not null)
            {
                books.Add(book);
            }

            // 넣기 전이라 파일은 그대로다 — 적는 대로 채우던 것에 담긴다. 다시 지은 뒤에 오는 옛 칸의 글은 버린다.
            Control editor = ArgField.Create(
                spec, pending.Values[i],
                new ArgFieldOptions(Live: true, Candidates: Candidates(spec), Fill: pending.Placeholders[i], Describe: SlotExplainer(spec, at), Slots: SlotChoicesFor(pending.Spec.Name, spec, at),
                    Book: book),
                value =>
                {
                    if (build == _inspectorBuild)
                    {
                        pending.Values[index] = value ?? string.Empty;

                        if (spec.Name is "character" or "pose" or "slot")
                        {
                            books.ForEach(b => b.Refresh());
                        }
                    }
                });

            fields.Add(spec.Label, editor, spec.Note, spec);
        }

        fields.Add("앵커", anchor);
        return new Border
        {
            Background = Palette.Panel,
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8, 6),
            Child = new StackPanel { Spacing = 4, Children = { head, fields } },
        };
    }

    // ── 고르기 ──────────────────────────────────────────────────────────────

    /// <summary>「종류에서 고르기」의 칸 — 줄의 이름과 마지막 칸에 선 항목(시험 손잡이). 더하기가 서 있지 않으면 빈 것.</summary>
    internal (IReadOnlyList<string> Rows, IReadOnlyList<string> Choices) KindPicker
    {
        get
        {
            FormGrid? grid = _inspector.Children.OfType<Expander>().Select(e => e.Content).Concat(_inspector.Children)
                .OfType<FormGrid>().FirstOrDefault(g => g.Labels.FirstOrDefault() == "종류");
            IEnumerable<string>? items = grid?.Children.OfType<ComboBox>().LastOrDefault()?.ItemsSource as IEnumerable<string>;
            return (grid?.Labels ?? [], items?.ToList() ?? []);
        }
    }

    // 그 종류에서 고를 것 — 커맨드(어휘), 그 뒤에 카드(카드 폴더를 골랐으면). 카드를 바꾸는 중이면 카드만.
    private IReadOnlyList<(string Id, string Label, bool IsCard)> AddChoices()
    {
        IEnumerable<(string, string, bool)> cards = _catalog?.OfKind(_addKind).Select(c => (c.Id, $"카드 {c.Id}  {c.Name}", true)) ?? [];

        return _replacingCard is not null
            ? [.. cards]
            : [.. Specs.OfKind(_addKind).Where(s => !s.Immediate).Select(s => (s.Name, $"{s.Name}  —  {s.Summary}", false)), .. cards];
    }

    private Card? PickedCard() => _addFromCards ? _catalog?.Cards.FirstOrDefault(c => c.Id == _addChoice) : null;

    /// <summary>더할 것의 종류를 고른다 — 그 종류의 어휘와 카드만 보인다.</summary>
    internal void ChooseAddKind(CommandKind kind)
    {
        _addKind = kind;
        _addChoice = null;
        _addPart = 0;
        RebuildPendingForPicked();
    }

    /// <summary>
    /// 커맨드 이름이나 카드 ID를 고른다 — 그 칸이 선다. 그 종류에 없으면(카드는 카드 폴더를 고르지 않았으면) false.
    /// 커맨드 이름과 카드 ID가 같으면 커맨드다(목록의 앞).
    /// </summary>
    internal bool ChooseAdd(string id)
    {
        if (AddChoices().FirstOrDefault(c => c.Id == id) is not { Id: not null } found)
        {
            return false;
        }

        _addChoice = id;
        _addFromCards = found.IsCard;
        _addPart = 0;
        RebuildPendingForPicked();
        return true;
    }

    /// <summary>카드의 묶음을 고른다(줄 머리 · 말이 꺾이는 대목 …).</summary>
    internal void ChooseCardPart(int part)
    {
        _addPart = part;
        RebuildPendingForPicked();
    }

    private void RebuildPendingForPicked()
    {
        if ((FreshBeat ?? PickedAnchor) is { } anchor)
        {
            RebuildPending(anchor);
        }

        RefreshInspector();
    }

    private void RebuildPending(string pickedAnchor)
    {
        Pending.Clear();
        PendingGaps.Clear();

        if (_addChoice is null || ShownOutline is null)
        {
            return;
        }

        HashSet<string> anchors = ShownOutline.Steps.Select(s => s.Anchor).ToHashSet();
        string Place(string anchor) => anchors.Contains(anchor) ? anchor : pickedAnchor;

        if (!_addFromCards)
        {
            if (Specs.TryGet(_addChoice, out StageCommandSpec spec))
            {
                PendingCommand pending = new(spec, pickedAnchor);
                Array.Fill(pending.Values, string.Empty);
                Pending.Add(pending);
            }

            return;
        }

        if (PickedCard() is not { Parts.Count: > 0 } card)
        {
            return;
        }

        CardPart part = card.Parts[Math.Clamp(_addPart, 0, card.Parts.Count - 1)];

        // 다른 카드로 바꾸는 중이면 새 카드의 앵커를 옛 카드의 것으로 옮겨 적는다 — 바꾼 카드는 옛 카드가 있던 자리에 선다(K7-5).
        IReadOnlyDictionary<string, string> anchorMap = _replacingCard is { } replaced
            ? CardSwap.InOrder(CardSwap.Anchors(replaced), part.Commands.Where(c => Specs.TryGet(c.Name, out _)).Select(c => c.Anchor).ToList())
            : new Dictionary<string, string>();
        // 한 시점짜리 카드는 새 낱말에 커맨드와 간격을 함께 붙인다. 여러 시점을 쓴 카드는 원래 배치를 유지한다.
        bool atWord = FreshBeat is not null && part.Commands.Select(c => c.Anchor)
            .Concat(part.Gaps.Select(g => g.Anchor)).Distinct().Take(2).Count() == 1;
        string Moved(string anchor) => atWord ? pickedAnchor : anchorMap.TryGetValue(anchor, out string? to) ? to : Place(anchor);

        foreach (CardCommand command in part.Commands)
        {
            if (!Specs.TryGet(command.Name, out StageCommandSpec spec))
            {
                continue;
            }

            PendingCommand pending = new(spec, Moved(command.Anchor));
            Array.Fill(pending.Values, string.Empty);

            // 카드의 인자를 칸에 맞춘다 — 채울 자리는 비워 두고 이름만 남긴다.
            List<BoundArg> bound = spec.Bind(command.Args.Select(a => a.Text).ToList());

            for (int i = 0; i < bound.Count; i++)
            {
                if (bound[i].Index < 0 || bound[i].Index >= command.Args.Count)
                {
                    continue;
                }

                CardToken token = command.Args[bound[i].Index];

                if (token.Placeholder)
                {
                    pending.Placeholders[i] = token.Text;
                }
                else
                {
                    pending.Values[i] = token.Text;
                }
            }

            Pending.Add(pending);
        }

        foreach (CardGap gap in part.Gaps)
        {
            PendingGaps.Add((Moved(gap.Anchor), gap.Duration));
        }

        // 다른 카드로 바꾸는 중이면 슬롯을 옛 카드의 것으로 옮겨 적는다(K7-5).
        if (_replacingCard is { } old && SelectedLine is { } line)
        {
            List<string> fresh = Pending
                .SelectMany(p => p.Spec.Args.Select((a, i) => (a, i)).Where(x => x.a.Kind == ArgKind.Slot && p.Values[x.i].Length > 0).Select(x => p.Values[x.i]))
                .ToList();
            IReadOnlyDictionary<string, string> map = CardSwap.InOrder(CardSwap.Slots(line.Read, old), fresh);

            foreach (PendingCommand pending in Pending)
            {
                for (int i = 0; i < pending.Spec.Args.Count; i++)
                {
                    if (pending.Spec.Args[i].Kind == ArgKind.Slot && map.TryGetValue(pending.Values[i], out string? slot))
                    {
                        pending.Values[i] = slot;
                    }
                }
            }
        }
    }

    /// <summary>채우고 있는 커맨드의 칸 하나에 적는다(칸의 차례는 명세 표의 것) — 사람이 칸에 적은 것과 같다.</summary>
    internal void FillPending(int command, int arg, string value)
    {
        Pending[command].Values[arg] = value;
        RefreshInspector();
    }

    /// <summary>채우고 있는 커맨드의 그 이름의 칸에 사람이 하듯 적는다 — 다시 짓지 않는다(칸이 제 손으로 알린다). 그런 칸이 없으면 false.</summary>
    internal bool TypePending(int command, string label, string text)
        => command < _pendingFields.Count && _pendingFields[command].Cell(label) is { } cell && ArgField.TrySet(cell, text);

    /// <summary>채우고 있는 커맨드를 넣을 앵커를 바꾼다.</summary>
    internal void PlacePending(int command, string anchor)
    {
        Pending[command].Anchor = anchor;
        RefreshInspector();
    }

    /// <summary>
    /// 채운 것을 넣는다 — 한 덩이로(되돌리기 한 칸). 넣은 뒤에도 앵커를 고른 채다.
    /// 칸이 덜 채워져 조작을 짓지 못하면 null이고 까닭이 <see cref="EditMessage"/>에 남는다.
    /// </summary>
    internal EditOutcome? InsertPending()
    {
        if (ShownOutline is null || SelectedLine is not { } line || (Pending.Count == 0 && PendingGaps.Count == 0))
        {
            return null;
        }

        string lineId = ShownOutline.Line.LineId;
        string? tag = PickedCard() is { } card ? LineEditor.NextCardTag(line.File.Script.Text, line.Read, card.Id) : null;

        // 다른 카드로 바꾸는 중이면 옛 카드를 먼저 뺀다 — 한 덩이(되돌리기 한 칸).
        CardGroup? replacing = _replacingCard;
        List<LineEdit> edits = replacing is null ? [] : [.. CardSwap.Remove(replacing)];

        foreach (PendingCommand pending in Pending)
        {
            if (!LineEditor.TryComposeArguments(pending.Spec, pending.Values, out IReadOnlyList<string> arguments, out string error))
            {
                _editMessage = $"넣지 않았다 — {error}";
                RefreshInspector();
                return null;
            }

            edits.Add(new AddCommand(lineId, pending.Anchor, pending.Spec.Name, arguments, Card: tag));
        }

        foreach ((string anchor, string duration) in PendingGaps)
        {
            edits.Add(new SetGap(lineId, anchor, duration));
        }

        string? created = null;
        if (_wordDraft is { } draft &&
            (Pending.Any(p => p.Anchor == draft.Name) || PendingGaps.Any(g => g.Anchor == draft.Name)))
        {
            if (_pickedWord is not { } i || _session?.PrepareBeat(line, ShownWords[i].Position) != draft)
            {
                _editMessage = "대사가 바뀌었다 — 낱말을 다시 고른다";
                RefreshInspector();
                return null;
            }

            edits.Insert(0, draft.Edit);
            created = draft.Name;
        }

        // 어휘에서 세우기를 넣으면 그 스텝을 펴 둔다 — 세우기는 접힌 채 서서, 넣은 것이 보이지 않게 된다(§2.9 N3).
        // 카드에 든 세우기는 묶음의 일부라 그대로 접혀 있다.
        List<string> opened = !_addFromCards && _addKind == CommandKind.Setup
            ? [.. Pending.Select(p => StepKey(p.Anchor)).OfType<string>().Where(k => !_expandedSteps.Contains(k))]
            : [];

        _expandedSteps.UnionWith(opened);

        EditOutcome? outcome = ApplyEdits(edits, keepStep: true);

        if (outcome is { Ok: true, Changed: true })
        {
            if (opened.Count > 0)
            {
                _status.Text = "세우기를 넣었다 — 그 스텝을 펴 두었다(「접어 둔 것 — 접기」로 접는다) · 되돌리기 Ctrl+Z";
            }

            if (replacing is not null)
            {
                _replacingCard = null;
                _status.Text = $"카드 {replacing.Tag}를 {PickedCard()?.Id ?? "새 카드"}로 바꿨다 — 간격 · 지연은 건드리지 않았다 · 되돌리기 Ctrl+Z";
            }

            if (created is not null)
            {
                PickStep(created);
            }

            // 넣었으면 채우던 것을 비운다 — 같은 것을 또 넣으려면 다시 고른다.
            _addChoice = null;
            Pending.Clear();
            PendingGaps.Clear();
            RefreshInspector();
        }

        return outcome;
    }
}
