using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// 가운데 — 고른 줄의 머리 · 타임라인 · 스텝 목록. 커맨드와 앵커를 여기서 고른다.
/// 커맨드는 여럿을 고를 수 있다(Ctrl로 하나씩, Shift로 사이를) — 마지막에 누른 것이 오른쪽에 칸으로 선다.
/// </summary>
public partial class MainWindow
{
    private readonly StackPanel _lineHost = new() { Margin = new Thickness(18, 14), Spacing = 10 };
    private readonly List<CommandAddress> _picked = [];

    private string? _shownLine;
    private bool _comparing;

    /// <summary>가운데에 펴 보인 줄. 고른 줄이 없으면 null.</summary>
    internal LineOutline? ShownOutline { get; private set; }

    /// <summary>가운데에서 고른 커맨드 — 여럿이면 마지막에 누른 것. 오른쪽에서 그 칸을 고친다.</summary>
    internal CommandAddress? PickedCommand => _picked.Count > 0 ? _picked[^1] : null;

    /// <summary>고른 커맨드 전부 — 누른 차례.</summary>
    internal IReadOnlyList<CommandAddress> PickedCommands => _picked;

    /// <summary>가운데에서 고른 스텝(앵커) — 오른쪽에서 그 간격을 고치고 거기에 더한다. 커맨드를 고르면 null이다. 바꾸면 고른 낱말(§2.24)은 풀린다.</summary>
    internal string? PickedAnchor
    {
        get => _pickedAnchor;
        private set
        {
            if (_wordDraft is not null)
            {
                DiscardDraft();
            }

            _pickedAnchor = value;
            _pickedWord = null;
        }
    }

    private string? _pickedAnchor;

    /// <summary>가운데 아래에 "문제"로 선 줄 읽기의 알림 — 빈 박자의 알림은 대사의 흐린 딱지가 보이므로 빠진다(I8 · §2.22 R5).</summary>
    internal IReadOnlyList<string> ShownProblems { get; private set; } = [];

    // 빈 박자의 알림 — 코어가 그 박자에 at이 없다고 적은 것(LineBeatSchedule). 코어의 문구가 바뀌면 다시 보일 뿐이다(숨기지 못해도 해는 없다).
    private bool IsEmptyBeatNote(string problem)
        => ShownEmptyBeats.Any(name => problem == $"[beat={name}/]에 <<at {name} …>>가 없다 — 무시한다");

    /// <summary>고치기 전과 맞대어 보고 있는가.</summary>
    internal bool Comparing => _comparing;

    /// <summary>고른 줄의 머리에 선 글의 모양(자막 · 판 없는 대사 …) — 꼬리표가 고르지 않았으면 null.</summary>
    internal string? ShownBox { get; private set; }

    // 꼬리표가 고른 대사창의 종류(docs/PLAN.md §2.11) — 대사 쪽(디렉터)이 다는 것이라 여기서는 보이기만 한다.
    private static string? BoxLabel(LibraryLine line) => line.Read.Box is { } box ? LineBoxes.Label(box) : null;

    private static string BoxTip(LibraryLine line)
        => $"글의 모양 — 줄 태그 #{line.Read.Tags.FirstOrDefault(t => LineBoxes.TryParse(t, out _))}. 꼬리표는 대사 쪽(디렉터)에서 고친다";

    /// <summary>맞대어 보는 중이면 그 달라진 것. 아니면 빈 목록.</summary>
    internal IReadOnlyList<LineChange> ShownChanges { get; private set; } = [];

    // 가운데 머리 — 종류 단추(§2.17 L4) · 연속 보기. 줄을 굴려도 늘 보인다. 자리는 위쪽의 자리 막대에 있다(§2.23).
    private readonly WrapPanel _lineBar = new() { Orientation = Orientation.Horizontal, ItemSpacing = 6, LineSpacing = 6 };

    private Control BuildLinePanel()
    {
        _lineBar.Children.Add(_kindBar);
        _lineBar.Children.Add(_kindPicker);
        LineScroll.SizeChanged += (_, _) =>
        {
            UpdateNeighborSummaries();
            _revealLine = true;
        };
        LineScroll.LayoutUpdated += (_, _) => RevealEditingLine();
        BuildContinuousToggle();

        Border bar = new()
        {
            Padding = new Thickness(18, 8),
            BorderBrush = Palette.Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = _lineBar,
        };

        // 위에서부터 머리 · 대사 칸(굴린다) · 가름대 · 타임라인(고정 — 구현안 1단계).
        return new Border { Background = Palette.Panel, Child = BuildCenter(bar) };
    }

    /// <summary>고른 줄을 종류 필터로 걸러 가운데에 편다.</summary>
    private void ShowSelectedLine()
    {
        _editingHeader = null;
        _lineHost.Children.Clear();
        ShownOutline = null;
        ShownStage = [];
        ShownChanges = [];
        ShownReview = null;
        ShownBeats = null;
        ShownNewBeat = null;
        ShownEmptyBeats = new HashSet<string>();
        ShownProblems = [];
        ShownChecks = [];

        if (SelectedLine is not { } line)
        {
            _shownLine = null;
            _picked.Clear();
            PickedAnchor = null;
            ShownNeighbors = [];
            RefreshCounts();
            RefreshTimeline(null);
            RefreshAddLink();

            // 고친 뒤 다시 읽는 동안 고른 줄이 잠깐 빈다 — 그때는 채우던 것을 그대로 둔다(곧 같은 줄이 다시 골라진다).
            if (!_reloading)
            {
                HideTransientConsole();
                _draftLine = null;
                DiscardDraft();
                RefreshInspector();
                RefreshConsoleTitle();
            }


            _lineHost.Children.Add(new TextBlock
            {
                Text = Library is null ? "☰에서 대본 폴더를 열면 위에 챕터 · 장면 · 에피소드가 선다." : Episode is { Missing: true } ? "이 에피소드는 대본에 없다 — 위에서 다른 에피소드를 고른다." : "이 에피소드에 대사가 없습니다.",
                Foreground = Palette.Dim,
                Margin = new Thickness(0, 40, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            RefreshInspector();
            return;
        }

        LineOutline outline = ExpandSteps(LineOutline.Build(line.File.Script.Text, line.Read, Kinds, folding: true));
        ShownOutline = outline;

        // 다른 줄로 옮겼으면 고른 것을 놓는다. 같은 줄이면(고친 뒤 다시 읽었다) 그대로 쥔다 —
        // 다만 사라졌거나 필터에 가려진 것은 놓는다.
        string key = $"{line.File.Script.Path}|{line.Read.LineId}";

        bool otherLine = key != _shownLine;

        if (otherLine)
        {
            if (!_reloading)
            {
                HideTransientConsole();
            }
            _picked.Clear();
            PickedAnchor = null;
            _comparing = false;
        }

        // 다른 줄로 왔다 — 앞 줄에서 채우던 것을 이 줄에 넣지 않게 버린다(§2.20 B5). 고친 뒤 같은 줄을 다시 연 것은 다른 줄이 아니다.
        if (key != _draftLine)
        {
            _draftLine = key;
            DiscardDraft();
        }

        _shownLine = key;
        ReadCards(line, otherLine);

        HashSet<CommandAddress> shown = outline.Steps.SelectMany(s => s.Commands).Select(c => c.Address).ToHashSet();
        _picked.RemoveAll(address => !shown.Contains(address));

        if (PickedAnchor is { } anchor && outline.Steps.All(s => s.Anchor != anchor))
        {
            PickedAnchor = null;
        }

        bool edited = _session?.IsEdited(line) == true;
        ReadBeats(line);
        if (_wordDraft is { } draft && (_pickedWord is not { } i || i >= ShownWords.Count ||
            _session?.PrepareBeat(line, ShownWords[i].Position) != draft))
        {
            DiscardDraft();
        }
        _revealLine |= otherLine || _lastWord != _pickedWord || _lastAnchor != CurrentAnchor;
        _lastWord = _pickedWord;
        _lastAnchor = CurrentAnchor;
        Control header = BuildLineHeader(line, outline, edited);
        if (ContinuousView)
        {
            header = new Border
            {
                Child = header,
                Margin = new Thickness(-10, 0),
                Padding = new Thickness(7, 8, 10, 8),
                Background = Palette.CurrentLine,
                BorderBrush = Palette.PickedEdge,
                BorderThickness = new Thickness(3, 0, 0, 0),
                CornerRadius = new CornerRadius(3),
            };
        }

        _editingHeader = header;
        _lineHost.Children.Add(header);

        if (BuildReview(line) is { } review)
        {
            _lineHost.Children.Add(review);
        }

        if (_comparing && edited && _session?.Original(line) is { } original)
        {
            ShownChanges = LineDiff.Compare(original.Line, line.Read);
            _lineHost.Children.Add(BuildChanges(ShownChanges));
        }

        // 앵커별 상세 목록 — 처음은 접혀 있다(§2.22 ⑤). 접힌 커맨드 · 세우기 · 카드로 보기처럼 목록에만 있는 것은 펴서 본다.
        if (!ContinuousView)
        {
            _lineHost.Children.Add(new WrapPanel
            {
                ItemSpacing = 6,
                Children = { BuildStepListToggle(outline), StageToggle() },
            });
        }
        if (_settings.StageSummaryOpen)
        {
            _lineHost.Children.Add(StagePanel(line));
        }
        ShownStepRows = 0;

        if (StepListOpen)
        {
            foreach (OutlineStep step in outline.Steps)
            {
                _lineHost.Children.Add(BuildStep(step));
                ShownStepRows++;
            }
        }

        ShownProblems = line.Read.Problems.Where(p => !IsEmptyBeatNote(p)).ToList();

        foreach (string problem in ShownProblems)
        {
            _lineHost.Children.Add(new TextBlock { Text = $"문제 — {DirectorText.Clean(problem)}", Foreground = Palette.Warning, FontSize = 12, TextWrapping = TextWrapping.Wrap });
        }

        AddShownChecks(line);
        RefreshCounts();

        if (BuildShelf() is { } shelf)
        {
            _lineHost.Children.Add(shelf);
        }

        AddNeighbors();

        // 고르기 · 필터 · 접힘을 다 정리한 뒤에 타임라인을 갈아 넣는다.
        RefreshTimeline(line);
        RefreshInspector();
        RefreshAddLink();
        RefreshConsoleTitle();
        ApplyTimelineRow();
    }

    /// <summary>가운데에 선 스텝의 수 — 상세 목록을 접었으면 0.</summary>
    internal int ShownStepRows { get; private set; }

    /// <summary>상세 목록을 펴고 접는 단추의 글.</summary>
    internal string StepListLabel { get; private set; } = string.Empty;

    /// <summary>앵커별 상세 목록을 펴 두었는가 — 설정에 남는다.</summary>
    internal bool StepListOpen => _settings.StepListOpen;

    /// <summary>앵커별 상세 목록을 펴고 접는다 — 설정에 남는다.</summary>
    internal void SetStepListOpen(bool open)
    {
        if (_settings.StepListOpen != open)
        {
            _settings.StepListOpen = open;
            _settings.Save(_settingsPath);
            ShowSelectedLine();
        }
    }

    // 「▸ 상세 목록 · 앵커 4 · 커맨드 7 · 접어 둔 것 2」 — 누르면 펴고 접는다.
    private Button BuildStepListToggle(LineOutline outline)
    {
        int commands = outline.Steps.SelectMany(s => s.Commands.Concat(s.Folded)).Select(c => c.Address).Distinct().Count();
        int folded = outline.Steps.Sum(s => s.Folded.Count);
        Button toggle = new()
        {
            Content = $"{(StepListOpen ? "▾" : "▸")} 상세 목록 · 앵커 {outline.Steps.Count} · 커맨드 {commands}{(folded > 0 ? $" · 접어 둔 것 {folded}" : string.Empty)}",
            Classes = { "compact" },
            Margin = new Thickness(0, 6, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        StepListLabel = (string)toggle.Content;
        ToolTip.SetTip(toggle, "앵커별로 커맨드를 늘어놓은 목록 — 접힌 커맨드 · 세우기 · 카드로 보기 · 앞 앵커와 간격만 있는 앵커도 여기서 본다. 고치는 것은 대사의 낱말 · 타임라인 · 속성 창으로도 된다. 펴고 접은 것은 다음에도 그대로");
        toggle.Click += (_, _) => SetStepListOpen(!StepListOpen);
        return toggle;
    }

    // 줄·낱말이 바뀌거나 편집 영역의 크기가 달라진 직후에만 위치를 보정한다.
    // 속성 값을 바꿔 같은 줄을 다시 그릴 때와 손으로 스크롤할 때는 따라가지 않는다.
    private Control? _editingHeader;
    private bool _revealLine;
    private int? _lastWord;
    private string? _lastAnchor;

    private void RevealEditingLine()
    {
        if (!_revealLine || _editingHeader is not { } header || LineScroll.Viewport.Height <= 0 ||
            header.TranslatePoint(default, LineScroll) is not { } top)
        {
            return;
        }

        _revealLine = false;
        double height = LineScroll.Viewport.Height;
        double start = top.Y;
        double end = _wordSpots.LastOrDefault() is { } last && last.TranslatePoint(default, LineScroll) is { } bottom
            ? bottom.Y + last.Bounds.Height : start + header.Bounds.Height;

        if (end - start > height)
        {
            int word = _pickedWord ?? (ShownBeats?.Beats.FirstOrDefault(b => b.Name == CurrentAnchor) is { } beat
                ? St.Authoring.Composing.BeatWords.WordAt(ShownWords, beat.Position)?.Index ?? 0 : 0);
            if (word > 0 && word < _wordSpots.Count && _wordSpots[word].TranslatePoint(default, LineScroll) is { } point)
            {
                start = point.Y;
                end = start + _wordSpots[word].Bounds.Height;
            }
            else
            {
                end = start + height;
            }
        }

        double shift = ContinuousView
            ? start < 0 ? start : Math.Max(0, end - height)
            : (start + end - height) / 2;
        if (Math.Abs(shift) > 1)
        {
            LineScroll.Offset = new Vector(0, Math.Max(0, LineScroll.Offset.Y + shift));
        }
    }

    private Control BuildLineHeader(LibraryLine line, LineOutline outline, bool edited)
    {
        StackPanel header = new() { Spacing = 4 };

        if (_settings.ShowDialogueSpeaker && line.Read.Speaker.Length > 0)
        {
            header.Children.Add(new TextBlock { Text = line.Read.Speaker, Foreground = Palette.PickedEdge, FontWeight = FontWeight.SemiBold, FontSize = 14 });
        }

        header.Children.Add(BuildBody(line, outline));

        if (DirectionSummary(line) is { } summary)
        {
            header.Children.Add(summary);
        }

        RefreshBodyAddLink();
        (_bodyAddLink.Parent as Panel)?.Children.Remove(_bodyAddLink);
        if (ContinuousView)
        {
            Button details = BuildStepListToggle(outline);
            details.Content = StepListOpen ? "▾ 상세" : "▸ 상세";
            details.Margin = default;
            ToolTip.SetTip(details, StepListLabel);
            header.Children.Add(new WrapPanel { ItemSpacing = 8, Children = { _bodyAddLink, details, StageToggle() } });
        }
        else
        {
            header.Children.Add(_bodyAddLink);
        }

        WrapPanel meta = new() { ItemSpacing = 8, LineSpacing = 4 };
        if (_settings.ShowLineSource)
        {
            meta.Children.Add(new TextBlock
            {
                Text = $"{line.Id ?? "LineId 없음"} · {line.Read.NodeName} · {Path.GetFileName(line.File.Script.Path)} {line.Read.Line}행",
                FontFamily = Palette.Mono,
                FontSize = 11,
                Foreground = Palette.Faint,
                TextWrapping = TextWrapping.Wrap,
            });
        }

        ShownBox = BoxLabel(line);

        if (ShownBox is { } box)
        {
            Border chip = Palette.Chip(box, Palette.Dim);
            chip.VerticalAlignment = VerticalAlignment.Center;
            ToolTip.SetTip(chip, BoxTip(line));
            meta.Children.Add(chip);
        }

        if (edited)
        {
            meta.Children.Add(new TextBlock { Text = "● 고침", FontSize = 11, Foreground = Palette.Edited, VerticalAlignment = VerticalAlignment.Center });

            Button compare = new()
            {
                Content = _comparing ? "맞대기 닫기" : "처음과 맞대기",
                Classes = { "small" },
            };
            compare.Click += (_, _) => SetComparing(!_comparing);
            ToolTip.SetTip(compare, "이 대본을 연 뒤로 이 줄에서 빠진 것과 더해진 것을 본다");
            meta.Children.Add(compare);
        }

        if (CardViewToggle() is { } cards)
        {
            meta.Children.Add(cards);
        }

        if (meta.Children.Count > 0)
        {
            header.Children.Add(meta);
        }

        if (!outline.Editable)
        {
            header.Children.Add(new Border
            {
                Background = Palette.WarningSoft,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8, 4),
                Margin = new Thickness(0, 4, 0, 0),
                Child = new TextBlock { Text = $"읽기만 — {DirectorText.Clean(outline.ReadOnlyReason)}", Foreground = Palette.Warning, FontSize = 12, TextWrapping = TextWrapping.Wrap },
            });
        }

        return CurrentPlace is { } place ? NumberedRow(place, header, current: true) : header;
    }

    // 고치기 전과 뒤 — 앵커마다 빠진 것(−)과 더해진 것(+).
    private static Control BuildChanges(IReadOnlyList<LineChange> changes)
    {
        StackPanel rows = new() { Spacing = 2 };
        rows.Children.Add(new TextBlock { Text = "처음과 달라진 것 — 빠진 것(−)과 더해진 것(+). 값만 바뀐 커맨드는 둘로 보인다.", FontSize = 11, Foreground = Palette.Faint });

        foreach (LineChange change in changes)
        {
            rows.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = change.Added ? "+" : "−", Width = 10, FontFamily = Palette.Mono, FontSize = 13, Foreground = change.Added ? Palette.Edited : Palette.Warning },
                    Palette.Chip(change.Anchor, Palette.Dim, font: Palette.Mono),
                    new TextBlock { Text = change.Text, FontFamily = Palette.Mono, FontSize = 12, Foreground = change.Added ? Palette.Edited : Palette.Warning, VerticalAlignment = VerticalAlignment.Center },
                },
            });
        }

        return new Border { Background = Palette.Raised, CornerRadius = new CornerRadius(4), Padding = new Thickness(10, 8), Child = rows };
    }

    private Control BuildStep(OutlineStep step)
    {
        // 앵커 · 갈래 · 간격은 그대로, 대사 조각은 남은 폭에 줄여 선다 — 좁은 창에서 넘치지 않게(§2.21 W3). 전체는 툴팁.
        DockPanel head = new() { LastChildFill = true };
        StackPanel lead = new() { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 8, 0) };
        lead.Children.Add(Palette.Chip(AnchorWord(step.Anchor)));
        lead.Children.Add(new TextBlock { Text = AnchorLabel(step.Kind), FontSize = 11, Foreground = Palette.Faint, VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(lead, Dock.Left);
        head.Children.Add(lead);

        if (step.Gap is { } gap)
        {
            Border chip = Palette.Chip($"간격 {TimeText.Format(gap)}", Palette.Dim);
            chip.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(chip, Dock.Right);
            head.Children.Add(chip);
        }

        if (step.Text.Length > 0)
        {
            TextBlock quote = new() { Text = $"“{step.Text.Trim()}”", FontSize = 13, Foreground = Palette.Dim, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            ToolTip.SetTip(quote, step.Text.Trim());
            head.Children.Add(quote);
        }

        StackPanel block = new() { Spacing = 3 };
        block.Children.Add(Pickable(head, _picked.Count == 0 && PickedAnchor == step.Anchor, _ => OpenStep(step.Anchor)));

        foreach (Control row in _cardView ? CardViewRows(step) : step.Commands.Select(BuildCommand))
        {
            block.Children.Add(row);
        }

        if (step.Others.Count > 0 || step.Unknown.Count > 0 || step.Folded.Count > 0)
        {
            // 접어 둔 것은 누르면 이 스텝만 펴지는 딱지로 따로 선다(§2.9 N4).
            List<string> parts = step.Others
                .OrderBy(o => o.Key)
                .Select(o => $"{CommandKinds.Label(o.Key)} {o.Value}")
                .Concat(step.Unknown.Count > 0 ? [$"커맨드 표에 없는 것 {step.Unknown.Count}({string.Join(" · ", step.Unknown.Distinct())})"] : [])
                .ToList();

            WrapPanel hidden = new() { Margin = new Thickness(26, 0, 0, 0), ItemSpacing = 6 };

            if (parts.Count > 0)
            {
                hidden.Children.Add(new TextBlock
                {
                    Text = $"보이지 않는 것 — {string.Join(" · ", parts)}",
                    FontSize = 11,
                    Foreground = Palette.Faint,
                    VerticalAlignment = VerticalAlignment.Center,
                });
            }

            if (step.Folded.Count > 0)
            {
                hidden.Children.Add(FoldedChip(step));
            }

            block.Children.Add(hidden);
        }

        return new Border
        {
            BorderBrush = Palette.Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 8, 0, 0),
            Child = block,
        };
    }

    private Control BuildCommand(OutlineCommand command)
    {
        // 색 띠 · 지연 · 이름은 왼쪽에 줄을 맞춰 서고, 칸 딱지는 남은 폭에서 줄을 넘긴다 — 좁은 창에서 잘리지 않게(§2.21 W3).
        StackPanel lead = new() { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 8, 0) };
        WrapPanel row = new() { Orientation = Orientation.Horizontal, ItemSpacing = 6, LineSpacing = 3 };

        lead.Children.Add(new Border { Width = 3, Background = Palette.Of(command.Kind), CornerRadius = new CornerRadius(1.5) });
        lead.Children.Add(new TextBlock
        {
            Text = command.Delay > 0f ? $"+{TimeText.Format(command.Delay)}" : "+0",
            Width = 84,
            FontFamily = Palette.Mono,
            FontSize = 12,
            Foreground = command.Delay > 0f ? Palette.Dim : Palette.Faint,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        lead.Children.Add(new TextBlock { Text = command.Name, Width = 112, FontFamily = Palette.Mono, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        DockPanel.SetDock(lead, Dock.Left);
        DockPanel line = new() { LastChildFill = true, Margin = new Thickness(10, 0, 0, 0), Children = { lead, row } };

        // 카드에서 온 커맨드 — 카드로 보는 중이면 카드 줄이 이미 말하므로 달지 않는다.
        if (!_cardView && CardOf(command.Address) is { } card)
        {
            row.Children.Add(CardChip(card));
        }

        foreach (OutlineArg arg in command.Args.Where(a => a.Value.Length > 0))
        {
            // 슬롯이면 누구 · 어디를 앞세운다(§2.8 M2) — 폴드가 모르는 슬롯은 아래의 글 딱지 그대로다.
            // 적지 않아 생략값으로 가는 칸은 흐리게 — 값은 같지만 대본에는 없다.
            Border chip = SlotBadgeOf(arg.Spec, command.Source, arg.Value) is { } badge
                ? Palette.SlotChip(arg.Label, badge)
                : Palette.Chip($"{arg.Label} {arg.Value}", arg.Written ? null : Palette.Faint, arg.Written ? null : Brushes.Transparent);

            // 슬롯이면 거기 누가 서 있는지 — 이 커맨드 앞에서 셈한다.
            if (SlotExplainer(arg.Spec, command.Source) is { } explain && explain(arg.Value) is { } who)
            {
                ToolTip.SetTip(chip, who);
            }

            row.Children.Add(chip);
        }

        // 점검에 걸린 커맨드 — 끝에 경고 딱지(§2.8 M3).
        if (CheckChip(command.Source) is { } check)
        {
            row.Children.Add(check);
        }

        // 편 스텝에 선 접힌 커맨드 — 흐리게, 「접힘」(§2.9 N4).
        if (ShownFolded(command))
        {
            line.Opacity = 0.6;
            row.Children.Add(Palette.Chip("접힘", Palette.Faint, Brushes.Transparent));
        }

        Control pickable = Pickable(line, _picked.Contains(command.Address), modifiers => PickCommand(command.Address, modifiers));
        ToolTip.SetTip(pickable, command.Summary);
        return pickable;
    }

    /// <summary>눌러 고르는 줄 — 고른 것은 바탕이 칠해진다.</summary>
    private static Control Pickable(Control content, bool picked, Action<KeyModifiers> pick)
    {
        Border border = new()
        {
            // 투명한 바탕이 있어야 빈 곳을 눌러도 잡힌다.
            Background = picked ? Palette.Picked : Brushes.Transparent,
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(4, 2),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = content,
        };

        border.PointerPressed += (_, e) => pick(e.KeyModifiers);
        return border;
    }

    /// <summary>
    /// 커맨드를 고른다 — 그냥 누르면 그것 하나, Ctrl이면 고른 것에 더하거나 빼고, Shift면 마지막에 고른 것부터 여기까지.
    /// </summary>
    internal void PickCommand(CommandAddress address, KeyModifiers modifiers = KeyModifiers.None)
    {
        _revealTrack = true;
        // 타임라인은 접힌 커맨드도 보여 준다. 대본의 fold 표시는 유지하고 이 스텝만 화면에서 편다.
        if (ShownOutline?.Steps.Any(s => s.Folded.Any(c => c.Address == address)) == true
            && StepKey(address.Anchor) is { } key)
        {
            _expandedSteps.Add(key);
        }

        if (modifiers.HasFlag(KeyModifiers.Control))
        {
            if (!_picked.Remove(address))
            {
                _picked.Add(address);
            }
        }
        else if (modifiers.HasFlag(KeyModifiers.Shift) && PickedCommand is { } last && ShownOutline is { } outline)
        {
            List<CommandAddress> order = outline.Steps.SelectMany(s => s.Commands).Select(c => c.Address).ToList();
            int from = order.IndexOf(last);
            int to = order.IndexOf(address);

            if (from >= 0 && to >= 0)
            {
                foreach (CommandAddress between in order.Skip(Math.Min(from, to)).Take(Math.Abs(to - from) + 1))
                {
                    _picked.Remove(between);
                    _picked.Add(between);
                }

                // 누른 것이 마지막(칸으로 서는 것)이 되게 한다.
                _picked.Remove(address);
                _picked.Add(address);
            }
        }
        else
        {
            _picked.Clear();
            _picked.Add(address);
        }

        PickedAnchor = null;
        _editMessage = null;
        _replacingCard = null;
        ShowSelectedLine();
        if (PickedCommand is { } picked)
        {
            if (ShownTimeline?.Bars.FirstOrDefault(b => b.Address == picked) is { } selected)
            {
                RevealTime(selected.Start);
            }
            SetConsoleOpen(true);
        }
        else
        {
            HideTransientConsole();
        }
    }

    private void OpenStep(string anchor)
    {
        PickStep(anchor);
        SetConsoleOpen(true);
    }

    private void PickStep(string anchor)
    {
        _picked.Clear();
        PickedAnchor = anchor;
        _editMessage = null;
        ShowSelectedLine();
        if (ShownTimeline?.Anchors.FirstOrDefault(a => a.Name == anchor) is { } selected)
        {
            RevealTime(selected.Open);
        }
    }

    /// <summary>고른 것을 모두 놓는다.</summary>
    internal void ClearPicks()
    {
        _replacingCard = null;
        _picked.Clear();
        PickedAnchor = null;
        _editMessage = null;
        ShowSelectedLine();
    }

    /// <summary>고치기 전과 맞대어 보기를 켜고 끈다.</summary>
    internal void SetComparing(bool on)
    {
        _comparing = on;
        ShowSelectedLine();
    }

    private static string AnchorLabel(LineAnchorKind kind) => kind switch
    {
        LineAnchorKind.Pre => "대사창이 열리기 전",
        LineAnchorKind.Start => "대사창이 열리며",
        LineAnchorKind.Text => "이 글자에 닿을 때",
        _ => "글이 다 보인 뒤",
    };
}
