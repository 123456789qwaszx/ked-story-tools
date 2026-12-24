using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Composing;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// 고치기 — 고른 커맨드의 칸 · 지연 · 빼기, 고른 스텝의 간격, 여럿을 한꺼번에 빼기 · 복사 · 붙이기, 되돌리기.
/// 화면은 조작(<see cref="LineEdit"/>)을 지어 <see cref="EditSession"/>에 넘길 뿐이다 — yarn을 직접 쓰지 않는다.
/// 연출가는 <c>pause</c> · <c>gap</c>이라는 낱말을 보지 않는다: 지연과 간격으로 보인다.
/// </summary>
public partial class MainWindow
{
    private readonly StackPanel _inspector = new() { Margin = new Thickness(14), Spacing = 8 };

    // 칸을 고치면 속성의 칸을 통째로 다시 짓는다 — 앞서 지은 칸이 포커스를 잃으며 보내는 고침은 버린다.
    private int _inspectorBuild;

    private string? _editMessage;
    private IReadOnlyList<CommandClip> _clipboard = [];

    // 값의 후보는 파일이 바뀔 때만 다시 모은다 — 칸마다 대본을 훑지 않는다.
    private (string Path, int Revision, ValueCandidates Candidates, ProjectBook Book)? _candidates;

    // 도감(프로젝트의 그림 · 소리)은 고칠 때마다 다시 훑지 않는다 — 대본이 든 폴더가 바뀌거나, 창으로 돌아와 재료 폴더가 바뀌었을 때만(RefreshFromDisk).
    private (string Folder, ProjectBook Book)? _book;

    /// <summary>마지막 고침이 거절된 까닭. 받아들여졌으면 null.</summary>
    internal string? EditMessage => _editMessage;

    /// <summary>복사해 둔 커맨드의 수.</summary>
    internal int ClipboardCount => _clipboard.Count;

    private void RefreshInspector()
    {
        _inspectorBuild++;
        _inspector.Children.Clear();
        ForgetStaleReplace();
        SyncCatalogReplace();

        LineOutline? outline = ShownOutline;

        if (outline is null)
        {
            return;
        }

        OutlineCommand? command = PickedCommand is { } address
            ? outline.Steps.SelectMany(s => s.Commands).FirstOrDefault(c => c.Address == address)
            : null;
        OutlineStep? step = PickedAnchor is { } anchor ? outline.Steps.FirstOrDefault(s => s.Anchor == anchor) : null;

        if (_picked.Count > 1)
        {
            BuildManyInspector(outline.Editable);
        }
        else if (command is not null)
        {
            BuildCommandInspector(command, outline.Editable);
        }
        else if (_wordDraft is { } draft && PickedWord is { } word)
        {
            BuildAddSection(draft.Name, $"「{word}」 앞", outline.Editable);
        }
        else if (step is not null)
        {
            BuildStepInspector(step, outline.Editable);
        }

        // 아무것도 고르지 않았으면 비어 있다(§2.28 C3).

        if (!outline.Editable && (command is not null || step is not null))
        {
            _inspector.Children.Add(FormGrid.Hint($"읽기만 — {DirectorText.Clean(outline.ReadOnlyReason)}", Palette.Warning));
        }

        if (_editMessage is { } message)
        {
            _inspector.Children.Add(FormGrid.Hint(message, Palette.Warning));
        }
    }

    // 입력 순서만 바꾼다. 명세의 인자 순서와 대본에 쓰는 순서는 그대로 둔다.
    private static int FieldPriority(string command, CommandArgSpec arg) => (command, arg.Name) switch
    {
        ("face" or "face_swap", "face") or ("pose", "pose") or ("motion", "motion") => 0,
        _ when arg.Kind == ArgKind.Ease => 3,
        _ => 1,
    };

    private string CommandTitle(OutlineCommand command)
    {
        string title = TimelineView.TrackName(command.Name);
        string? slot = command.Args.FirstOrDefault(a => a.Kind == ArgKind.Slot && a.Written)?.Value;
        if (slot is null)
        {
            return $"{title} · {CommandKinds.Label(command.Kind)}";
        }

        var castBySlot = CastBefore(command.Source);
        string actor = castBySlot.TryGetValue(slot, out CastInfo? cast) ? cast.Character : slot;
        if (cast != null && castBySlot.Values.Count(c => c.Character == actor) > 1)
            return $"{title} · {actor} · {slot}";
        return $"{title} · {actor}";
    }

    private void BuildCommandInspector(OutlineCommand command, bool editable)
    {
        int build = _inspectorBuild;
        FormGrid fields = new() { Margin = new Thickness(0, 6, 0, 0) };

        foreach (OutlineArg arg in command.Args.OrderBy(a => FieldPriority(command.Name, a.Spec)))
        {
            Control editor = ArgField.Create(
                arg.Spec, arg.Written ? arg.Value : string.Empty,
                new ArgFieldOptions(editable, Candidates: Candidates(arg.Spec), Describe: SlotExplainer(arg.Spec, command.Source), Slots: SlotChoicesFor(command.Name, arg.Spec, command.Source),
                    Book: BookFor(command.Name, arg.Spec, name => command.Args.FirstOrDefault(a => a.Name == name) is { Written: true } a ? a.Value : null, command.Source)),
                value => Commit(build, new SetValue(command.Address, arg.Name, value)));

            fields.Add(arg.Label, editor, arg.Spec.Note, arg.Spec, arg.Written,
                editable && arg.Spec.Optional && arg.Written
                    ? () => Commit(build, new SetValue(command.Address, arg.Name, null)) : null);
        }

        fields.Add("앵커", AnchorField(command.Address.Anchor, editable), "다른 앵커를 고르면 그리로 옮긴다(Alt+← · Alt+→) — 그 앵커의 맨 뒤에 선다");

        fields.Add("지연", TimeField(
            command.Delay > 0f ? TimeText.Token(command.Delay) : string.Empty, editable,
            text => Commit(build, new SetDelay(command.Address, text ?? "0s"))), "앵커가 열린 뒤 이 커맨드가 시작하기까지", DelaySpec);

        _inspector.Children.Add(fields);
        BuildCardSection(editable);
        _inspector.Children.Add(FormGrid.Hint($"{command.Name} · {command.Summary}"));

        StackPanel actions = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 8, 0, 0) };

        Button remove = new() { Classes = { "danger" }, Content = "빼기", IsEnabled = editable };
        remove.Click += (_, _) => RemovePicked();
        ToolTip.SetTip(remove, "Delete");

        Button copy = new() { Content = "복사" };
        copy.Click += (_, _) => CopyPicked();
        ToolTip.SetTip(copy, "Ctrl+C 복사 · Ctrl+V 선택 위치에 붙이기 · Ctrl+D 복제");

        actions.Children.Add(remove);
        actions.Children.Add(copy);
        actions.Children.Add(FoldButton(editable));
        _inspector.Children.Add(actions);
        BuildReplaceSection(command, build);
        BuildMotionSection();

        _inspector.Children.Add(FormGrid.Hint("지연을 바꾸면 같은 앵커에서 이 뒤에 오는 커맨드도 같은 만큼 움직인다. 이 커맨드만 옮기려면 타임라인에서 막대를 끈다.", Palette.Faint));
    }

    private void BuildManyInspector(bool editable)
    {
        BuildCardSection(editable);
        _inspector.Children.Add(new TextBlock { Text = $"커맨드 {_picked.Count}개를 골랐다", FontSize = 15, FontWeight = FontWeight.SemiBold });
        _inspector.Children.Add(FormGrid.Hint(string.Join("\n", _picked.Select(a => $"{a.Anchor} · {CommandKinds.Label(a.Kind)} {a.Index + 1}번째")), Palette.Faint));

        FormGrid move = new() { Margin = new Thickness(0, 6, 0, 0) };
        string? shared = _picked.Select(a => a.Anchor).Distinct().Count() == 1 ? _picked[0].Anchor : null;
        move.Add("앵커", AnchorField(shared, editable), "다른 앵커를 고르면 모두 그리로 옮긴다(Alt+← · Alt+→) — 줄에 쓴 차례로 그 앵커의 맨 뒤에 선다");
        AddCommonFields(move, editable);
        _inspector.Children.Add(move);

        StackPanel actions = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 8, 0, 0) };

        Button remove = new() { Classes = { "danger" }, Content = "모두 빼기", IsEnabled = editable };
        remove.Click += (_, _) => RemovePicked();
        ToolTip.SetTip(remove, "Delete — 되돌리기 한 칸이다");

        Button copy = new() { Content = "복사" };
        copy.Click += (_, _) => CopyPicked();
        ToolTip.SetTip(copy, "Ctrl+C 복사 · Ctrl+V 선택 위치에 붙이기 · Ctrl+D 복제");

        actions.Children.Add(remove);
        actions.Children.Add(copy);
        actions.Children.Add(FoldButton(editable));
        _inspector.Children.Add(actions);
    }

    // 이름과 자료형, 선택지가 일치하는 칸만 노출하고 한 번에 검증·저장한다.
    private void AddCommonFields(FormGrid grid, bool editable)
    {
        var commands = ShownOutline!.Steps.SelectMany(s => s.Commands).Where(c => _picked.Contains(c.Address)).ToArray();
        if (commands.Length != _picked.Count || commands.Length == 0)
        {
            return;
        }

        int build = _inspectorBuild;
        foreach (OutlineArg arg in commands[0].Args)
        {
            var matches = commands.SelectMany(c => c.Args.Where(a =>
                a.Name == arg.Name && a.Kind == arg.Kind && a.Spec.Catalog == arg.Spec.Catalog &&
                a.Spec.Choices.SequenceEqual(arg.Spec.Choices) && a.Spec.Flag == arg.Spec.Flag &&
                a.Spec.Min == arg.Spec.Min && a.Spec.Max == arg.Spec.Max)).ToArray();
            if (matches.Length != commands.Length)
            {
                continue;
            }

            bool mixed = matches.Any(a => a.Written != arg.Written || a.Value != arg.Value);
            bool optional = matches.All(a => a.Spec.Optional);
            void CommitAll(string? value)
            {
                if (build == _inspectorBuild && editable)
                {
                    ApplyEdits(commands.Select(c => new SetValue(c.Address, arg.Name, value)).ToList(),
                        keepStep: false, retainSelection: true);
                }
            }

            Control field = ArgField.Create(arg.Spec, mixed || !arg.Written ? "" : arg.Value,
                new ArgFieldOptions(editable, Candidates: Candidates(arg.Spec)), CommitAll);
            if (mixed)
            {
                TextBlock hint = FormGrid.Hint("서로 다른 값", Palette.PickedEdge);
                if (field is StackPanel panel)
                {
                    panel.Children.Insert(0, hint);
                }
                else
                {
                    field = new StackPanel { Children = { hint, field } };
                }
            }
            grid.Add(arg.Label, field, arg.Spec.Note, arg.Spec, !mixed && arg.Written,
                editable && optional && matches.Any(a => a.Written) ? () => CommitAll(null) : null);
        }
    }

    private void BuildStepInspector(OutlineStep step, bool editable)
    {
        // 좁은 본문에서도 선택 직후 입력칸이 바로 보이게 한다.
        bool adding = _addChoice is not null || _replacingCard is not null;
        if (adding) BuildAddSection(step.Anchor, WhereOf(step), editable);
        int build = _inspectorBuild;

        _inspector.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                Palette.Chip(AnchorWord(step.Anchor)),
                new TextBlock { Text = AnchorLabel(step.Kind), FontSize = 12, Foreground = Palette.Dim, VerticalAlignment = VerticalAlignment.Center },
            },
        });

        string lineId = ShownOutline!.Line.LineId;
        FormGrid fields = new() { Margin = new Thickness(0, 6, 0, 0) };

        // 박자 앵커는 낱말을 옮길 수 있다(글 첫머리의 앞 앵커 · 시작 · 끝은 자리가 정해져 있다).
        if (step.Kind == LineAnchorKind.Text && ShownBeats?.Beats.Any(b => b.Movable && b.Name == step.Anchor) == true)
        {
            fields.Add("자리", WordField(step.Anchor, editable));
        }

        fields.Add("간격", TimeField(
            step.Gap is { } gap ? TimeText.Token(gap) : string.Empty, editable,
            text => Commit(build, new SetGap(lineId, step.Anchor, text))), spec: DelaySpec);

        _inspector.Children.Add(fields);
        _inspector.Children.Add(FormGrid.Hint(step.Kind == LineAnchorKind.End
            ? "글이 다 보인 뒤, 넘김을 받기까지의 최소 시간이다."
            : "이 앵커가 열린 뒤 다음 앵커가 열리기까지의 최소 시간이다. 글이 있는 구간은 글이 쳐지는 동안 더 늘어난다.", Palette.Faint));

        if (_clipboard.Count > 0 && editable)
        {
            _inspector.Children.Add(PasteButton());
        }

        if (!adding) BuildAddSection(step.Anchor, WhereOf(step), editable);
    }

    private Button PasteButton()
    {
        Button paste = new() { Content = $"붙이기 — 복사한 {_clipboard.Count}개" };
        paste.Click += (_, _) => PastePicked();
        ToolTip.SetTip(paste, "Ctrl+V 현재 위치에 붙이기 · Ctrl+Shift+V 원래 앵커에 붙이기");
        return paste;
    }

    // ── 칸 ──────────────────────────────────────────────────────────────────

    // 지연 · 간격의 칸 — 커맨드의 인자가 아니지만 길이처럼 끌어서 고친다(1프레임씩).
    private static readonly CommandArgSpec DelaySpec = new("time", "시간", ArgKind.Duration, optional: true);

    private static Control TimeField(string text, bool editable, Action<string?> commit)
    {
        Control box = ArgField.Create(DelaySpec, text, new ArgFieldOptions(editable), commit);
        ToolTip.SetTip(box, "시간 — 15fr(30fps의 프레임) · 0.5s. 비우면 없다");
        return box;
    }

    /// <summary>그 칸에 적을 값의 후보 — 고른 줄이 든 파일에 이미 쓰인 값(슬롯 · 표정 · 모션 …).</summary>
    private IReadOnlyList<string> Candidates(CommandArgSpec spec) => Gathered()?.Candidates.For(spec) ?? [];

    // 고른 줄이 든 파일의 후보와 도감 — 파일이 바뀌었거나 폴더가 바뀌었으면(Activated) 다시 모은다.
    private (string Path, int Revision, ValueCandidates Candidates, ProjectBook Book)? Gathered()
    {
        if (_session is null || SelectedLine is not { } line)
        {
            return null;
        }

        string path = line.File.Script.Path;

        string folder = Path.GetDirectoryName(Path.GetFullPath(path)) ?? path;

        if (_book is not { } held || held.Folder != folder)
        {
            _book = held = (folder, ProjectBook.For(path));
        }

        if (_candidates is not { } cached || cached.Path != path || cached.Revision != _session.Revision || cached.Book != held.Book)
        {
            _candidates = cached = (path, _session.Revision, ValueCandidates.Collect(line.File.Read.Lines, held.Book.Names()), held.Book);
        }

        return cached;
    }

    // ── 조작 ────────────────────────────────────────────────────────────────

    private void Commit(int build, LineEdit edit)
    {
        if (build == _inspectorBuild)
        {
            ApplyEdit(edit);
        }
    }

    /// <summary>고른 줄에 조작 하나를 한다 — 받아들여지면 바로 파일에 쓰이고, 화면은 새로 읽은 대본으로 다시 선다.</summary>
    internal EditOutcome? ApplyEdit(LineEdit edit) => ApplyEdits([edit], keepStep: edit is SetGap);

    /// <summary>
    /// 고른 줄에 조작 여럿을 한 덩이로 한다(카드 한 장 · 여럿 빼기 · 붙이기) — 되돌리기 한 칸이다.
    /// <paramref name="keepStep"/>이면 고친 뒤에도 앵커를 고른 채로 둔다(이어서 더할 수 있게).
    /// <paramref name="pick"/>을 주면 고친 뒤에 그 커맨드를 고른다.
    /// </summary>
    internal EditOutcome? ApplyEdits(IReadOnlyList<LineEdit> edits, bool keepStep, CommandAddress? pick = null, bool retainSelection = false)
    {
        if (_session is null || SelectedLine is not { } line)
        {
            return null;
        }

        if (!_session.IsCurrent(line))
        {
            _status.Text = "대본이 바뀌어 저장을 보류했습니다. 새로고침 후 대상을 다시 선택하세요.";
            return null;
        }
        EditOutcome outcome = _session.Apply(line.File.Script.Path, edits);

        if (!outcome.Ok)
        {
            _editMessage = $"고치지 않았다 — {DirectorText.Clean(outcome.Error)}";
            _status.Text = _editMessage;
            RefreshInspector();
            return outcome;
        }

        _editMessage = null;

        if (!outcome.Changed)
        {
            return outcome;
        }

        // 고친 커맨드를 그대로 쥔다 — 지연을 바꾸면 주소의 순번이 달라질 수 있어 결과가 알려 준 주소로 옮긴다.
        // 타임라인에서 끈 막대는 그 주소를 그대로 쥔다(조작이 여럿이면 마지막 것의 주소는 다른 커맨드다).
        if (!retainSelection)
        {
            _picked.Clear();
        }

        if (!retainSelection && !keepStep && (pick ?? outcome.Target) is { } target)
        {
            _picked.Add(target);
        }

        ReloadKeepingSelection();
        _status.Text = _session?.ComposeProblem is { } held
            ? $"연출 층에 썼다 — {held}"
            : outcome.Warnings.Count > 0
                ? $"고쳐서 파일에 썼다 — 알림: {DirectorText.Clean(outcome.Warnings[0])}"
                : _session?.Layers is not null ? "자동 저장 완료 · 게임 대본 반영 완료" : "자동 저장 완료";
        return outcome;
    }

    /// <summary>
    /// 앵커를 고르는 칸 — 낱말로 부른다(「시작」 · 「손님이」 · 「끝」 — §2.24). 고르면 고른 커맨드를 그리로 옮긴다. 이 줄에 있는 앵커만이다 —
    /// 새 낱말로 옮기려면 그 앵커의 「자리」를 옮기거나 그 낱말에 새로 더한다. 고른 것들의 앵커가 여럿이면 비어 있다.
    /// </summary>
    private ComboBox AnchorField(string? current, bool editable)
    {
        int build = _inspectorBuild;
        List<AnchorChoice> anchors = [.. ShownOutline?.Steps.Select(s => new AnchorChoice(s.Anchor, AnchorWord(s.Anchor), false)) ?? []];

        ComboBox combo = new()
        {
            ItemsSource = anchors,
            SelectedItem = anchors.FirstOrDefault(a => a.Name == current),
            IsEnabled = editable,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };

        combo.SelectionChanged += (_, _) =>
        {
            if (build == _inspectorBuild && combo.SelectedItem is AnchorChoice { Name: { } picked } && picked != current)
            {
                MovePicked(picked);
            }
        };

        return combo;
    }

    /// <summary>
    /// 박자 앵커의 「자리」 — 낱말을 고르면 그 낱말의 첫머리로 옮긴다(§2.24 — 대사의 딱지 끌기를 대신한다). 다시 볼 줄의 확인도 이 길이다.
    /// 이미 다른 앵커가 선 낱말과 첫 낱말(대사 시작의 자리)은 고를 수 없다.
    /// </summary>
    private ComboBox WordField(string anchor, bool editable)
    {
        int build = _inspectorBuild;
        int? now = ShownBeats?.Beats.FirstOrDefault(b => b.Name == anchor) is { } beat ? St.Authoring.Composing.BeatWords.WordAt(ShownWords, beat.Position)?.Index : null;
        List<AnchorChoice> words = [.. ShownWords.Skip(1)
            .Where(w => w.Index == now || BeatOfWord(w.Index) is null)
            .Select(w => new AnchorChoice(null, w.Label, false, w.Index))];

        ComboBox combo = new()
        {
            ItemsSource = words,
            SelectedItem = words.FirstOrDefault(w => w.Word == now),
            PlaceholderText = now is null ? "글 끝 — 낱말을 고른다" : null,
            IsEnabled = editable,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };

        combo.SelectionChanged += (_, _) =>
        {
            if (build == _inspectorBuild && combo.SelectedItem is AnchorChoice { Word: { } word } && word != now)
            {
                MoveBeatToWord(anchor, word);
            }
        };

        ToolTip.SetTip(combo, "이 앵커가 열리는 낱말 — 고르면 그 낱말 앞으로 옮긴다(연출은 그대로 따라간다)");
        return combo;
    }

    /// <summary>
    /// 고른 커맨드를 같은 줄의 그 앵커로 옮긴다(docs/PLAN.md §2.9 N5) — 한 덩이로(되돌리기 한 칸). 그 앵커의 맨 뒤에 서고, 카드의 출처와
    /// 접힘 표시는 따라간다. 접힌 것을 옮기면 그 스텝을 펴 둔다. 옮긴 뒤 그 앵커를 고른다. 옮길 것이 없으면 null.
    /// </summary>
    internal EditOutcome? MovePicked(string anchor)
    {
        if (_picked.Count == 0 || ShownOutline is not { } outline || SelectedLine is not { } line
            || outline.Steps.All(s => s.Anchor != anchor))
        {
            return null;
        }

        IReadOnlyList<LineEdit> edits = CommandClips.Move(line.File.Script.Text, line.Read, _picked.ToHashSet(), anchor);

        if (edits.Count == 0)
        {
            return null;
        }

        int count = edits.Count(e => e is AddCommand);

        // 옮겨서 비게 된 박자는 같은 덩이에서 걷는다(§2.22 R5).
        edits = _session?.RemovingEmptiedBeats(line, edits) ?? edits;

        if (outline.Steps.SelectMany(s => s.Commands).Any(c => _picked.Contains(c.Address) && LineOutline.IsFolded(c.Kind, c.Mark))
            && StepKey(anchor) is { } key)
        {
            _expandedSteps.Add(key);
        }

        EditOutcome? outcome = ApplyEdits(edits, keepStep: true);

        if (outcome is { Ok: true, Changed: true })
        {
            PickedAnchor = anchor;
            ShowSelectedLine();
            _status.Text = $"{count}개를 「{AnchorWord(anchor)}」로 옮겼다 — 그 앵커의 맨 뒤 · 되돌리기 Ctrl+Z";
        }

        return outcome;
    }

    /// <summary>고른 커맨드를 앞(-1) · 뒤(+1) 앵커로 옮긴다(Alt+← · Alt+→). 고른 것들의 앵커가 하나일 때만.</summary>
    internal EditOutcome? MovePickedBy(int step)
    {
        if (_picked.Count == 0 || ShownOutline is not { } outline || _picked.Select(a => a.Anchor).Distinct().Count() != 1)
        {
            return null;
        }

        List<string> anchors = outline.Steps.Select(s => s.Anchor).ToList();
        int to = anchors.IndexOf(_picked[0].Anchor) + step;
        return to >= 0 && to < anchors.Count ? MovePicked(anchors[to]) : null;
    }

    /// <summary>고른 커맨드를 모두 뺀다 — 한 덩이로(되돌리기 한 칸). 비게 된 박자는 함께 걷는다(§2.22 R5).</summary>
    internal EditOutcome? RemovePicked()
    {
        if (_picked.Count == 0)
        {
            return null;
        }

        IReadOnlyList<LineEdit> edits = CommandClips.Remove(_picked);
        return ApplyEdits(_session is not null && SelectedLine is { } line ? _session.RemovingEmptiedBeats(line, edits) : edits, keepStep: true);
    }

    /// <summary>고른 커맨드를 복사해 둔다. 복사한 수를 돌려준다.</summary>
    internal int CopyPicked()
    {
        if (_picked.Count == 0 || ShownOutline is null || SelectedLine is not { } line)
        {
            return 0;
        }

        _clipboard = CommandClips.Copy(line.File.Script.Text, line.Read, _picked.ToHashSet());
        _status.Text = $"커맨드 {_clipboard.Count}개를 복사했다 — 다른 줄에서 Ctrl+V";
        RefreshInspector();
        return _clipboard.Count;
    }

    internal EditOutcome? PastePicked(bool original = false)
    {
        if (_clipboard.Count == 0 || ShownOutline is not { Editable: true } outline || SelectedLine is not { } line)
        {
            return null;
        }

        string target = CurrentAnchor ?? LineBeatSchedule.StartBeat;
        List<LineEdit> edits = [];
        if (original)
        {
            edits.AddRange(CommandClips.Paste(outline.Line.LineId, outline.Steps.Select(s => s.Anchor).ToList(), _clipboard, target));
        }
        else
        {
            if (_pickedWord is { } i)
            {
                if (_session?.PrepareBeat(line, ShownWords[i].Position) is not { } beat)
                {
                    _status.Text = "선택한 낱말에 앵커를 만들 수 없습니다";
                    return null;
                }
                edits.Add(beat.Edit);
                target = beat.Name;
            }
            edits.AddRange(_clipboard.Select(c => new AddCommand(outline.Line.LineId, target, c.Name, c.Args, Card: c.Card)));
        }
        return ApplyEdits(edits, keepStep: false);
    }

    internal EditOutcome? DuplicatePicked(CommandAddress? dragged = null, float? delay = null)
    {
        if (SelectedLine is not { } line || ShownOutline is not { Editable: true } ||
            (dragged is null && _picked.Count == 0))
        {
            return null;
        }

        // 한 앵커에서 뒤쪽부터 끼워 앞선 명령의 주소를 지킨다.
        var targets = dragged is { } address ? new[] { address } : _picked.ToArray();
        List<LineEdit> edits = [];
        CommandAddress? last = null;
        foreach (var command in line.Read.Steps.SelectMany(s => s.Commands).Reverse())
        {
            if (CommandAddress.Of(line.Read, command) is { } source && targets.Contains(source))
            {
                edits.AddRange(CommandClips.Duplicate(line.File.Script.Text, line.Read, source, delay, out var copy));
                last = copy;
            }
        }
        if (edits.Count == 0)
        {
            return null;
        }
        return ApplyEdits(edits, keepStep: false, pick: last);
    }

    internal bool Undo() => Moved(_session?.Undo() == true, "되돌려서 파일에 썼다");

    internal bool Redo() => Moved(_session?.Redo() == true, "다시 해서 파일에 썼다");

    /// <summary>디스크의 대본을 다시 읽는다 — 바깥에서 바뀐 것이 있으면 화면이 따라온다.</summary>
    internal bool RefreshFromDisk()
    {
        if (_workspaceLease != null) return false;
        ForgetMotions();

        // 프로젝트의 그림 · 소리가 바뀌었으면(탐색기 · Story Assets로 넣고 뺐다) 도감을 다시 훑는다 — 칸은 아래에서 다시 선다.
        bool restocked = _book is { Book.Project: { } project } held && ProjectBook.StampOf(project) != held.Book.Stamp;

        if (restocked)
        {
            _book = null;
            _candidates = null;
        }

        bool refreshed = _session?.Refresh() == true;
        if (refreshed)
        {
            ForgetObject();
            _picked.Clear();
            DiscardDraft();
            ForgetStaleReplace();
        }
        bool moved = Moved(refreshed, ComposeStatus() ?? "바깥에서 바뀐 대본을 다시 읽었다 — 그 파일의 되돌리기는 비웠다");

        if (restocked && !moved)
        {
            RefreshInspector();
        }

        return moved;
    }

    /// <summary>층을 둔 대본의 마지막 합치기를 한 줄로 — 들이지 못한 까닭, 없으면 대사 층에서 들인 것. 알릴 것이 없으면 null.</summary>
    internal string? ComposeStatus()
    {
        if (_session?.ComposeProblem is { } problem)
        {
            return problem;
        }

        if (_session?.SlotNotice is { Length: > 0 } notice) return notice;

        if (_session?.Composed?.Result.Notes is not { Count: > 0 } notes)
        {
            return null;
        }

        int Count(LineNoteKind kind) => notes.Count(n => n.Kind == kind);

        return $"대사 층과 합쳤다 — 다시 볼 것 {Count(LineNoteKind.Review)} · 연출 없음 {Count(LineNoteKind.NoStaging)}"
            + $" · 보관 {Count(LineNoteKind.Retired)} · 복원 {Count(LineNoteKind.Restored)} · 옮김 {Count(LineNoteKind.Moved)}";
    }

    private bool Moved(bool moved, string status)
    {
        if (moved)
        {
            ForgetMotions();
            _editMessage = null;
            ReloadKeepingSelection();
            _status.Text = status;
        }

        return moved;
    }

    private void RefreshUndoButtons()
    {
        _undoButton.IsEnabled = _session?.CanUndo == true;
        _redoButton.IsEnabled = _session?.CanRedo == true;
    }

    // ── 테스트 손잡이 ───────────────────────────────────────────────────────

    /// <summary>글로 쓴 주소(<c>LineId/앵커/종류/순번</c>)의 커맨드를 가운데에서 고른다. 보이지 않으면 false.</summary>
    internal bool SelectCommand(string address, Avalonia.Input.KeyModifiers modifiers = Avalonia.Input.KeyModifiers.None)
    {
        if (!CommandAddress.TryParse(address, out CommandAddress parsed, out _)
            || ShownOutline?.Steps.Any(s => s.Commands.Any(c => c.Address == parsed)) != true)
        {
            return false;
        }

        PickCommand(parsed, modifiers);
        return true;
    }

    internal bool SelectStep(string anchor)
    {
        if (ShownOutline?.Steps.Any(s => s.Anchor == anchor) != true)
        {
            return false;
        }

        PickStep(anchor);
        return true;
    }

    /// <summary>오른쪽 맨 위에 선 칸(고른 커맨드나 스텝의 것)의 이름 — 차례대로. 더하기의 칸은 들지 않는다.</summary>
    internal IReadOnlyList<string> InspectorFields => _inspector.Children.OfType<FormGrid>().FirstOrDefault()?.Labels ?? [];

    /// <summary>속성의 그 이름의 칸에 사람이 하듯 적는다. 그런 칸이 없거나 잠겨 있으면 false.</summary>
    internal bool EditField(string label, string text)
        => _inspector.Children.OfType<FormGrid>().Select(g => g.Cell(label)).FirstOrDefault(c => c is not null) is { } cell
           && ArgField.TrySet(cell, text);

    /// <summary>속성의 그 이름의 칸의 슬라이더를 그 값에 놓는다. 슬라이더가 없는 칸이면 false.</summary>
    internal bool SlideField(string label, double value)
        => _inspector.Children.OfType<FormGrid>().Select(g => g.Cell(label)).FirstOrDefault(c => c is not null) is { } cell
           && ArgField.TrySlide(cell, value);

    /// <summary>속성의 그 이름의 칸의 슬라이더가 서 있는 값. 슬라이더가 없으면 null.</summary>
    internal double? FieldSlider(string label)
        => _inspector.Children.OfType<FormGrid>().Select(g => g.Cell(label)).FirstOrDefault(c => c is not null) is { } cell ? ArgField.SliderValue(cell) : null;

    /// <summary>속성의 그 이름의 칸에 딸린 후보 딱지의 수.</summary>
    internal int FieldCandidates(string label)
        => _inspector.Children.OfType<FormGrid>().Select(g => g.Cell(label)).FirstOrDefault(c => c is not null) is { } cell ? ArgField.CandidateCount(cell) : 0;

    /// <summary>그 칸의 후보를 모두 펴거나 다시 접는다. 펼 것이 없으면 false.</summary>
    internal bool ToggleFieldCandidates(string label)
        => _inspector.Children.OfType<FormGrid>().Select(g => g.Cell(label)).FirstOrDefault(c => c is not null) is { } cell && ArgField.ToggleCandidates(cell);

    /// <summary>속성의 그 이름의 슬롯 칸에 보이는 후보 — 자리의 이름과 그 아래 딱지가 적는 글. 자리별 후보가 없는 칸이면 빈 목록.</summary>
    internal IReadOnlyList<(string Title, IReadOnlyList<string> Keys)> FieldSlotGroups(string label)
        => _inspector.Children.OfType<FormGrid>().Select(g => g.Cell(label)).FirstOrDefault(c => c is not null) is { } cell ? ArgField.SlotGroups(cell) : [];

    /// <summary>속성의 그 이름의 슬롯 칸에서 후보 딱지를 누른다. 보이는 딱지에 그 글이 없으면 false.</summary>
    internal bool PickFieldSlot(string label, string key)
        => _inspector.Children.OfType<FormGrid>().Select(g => g.Cell(label)).FirstOrDefault(c => c is not null) is { } cell && ArgField.PickSlot(cell, key);

    /// <summary>속성의 그 이름의 칸에 마우스를 올리면 뜨는 글. 없으면 null.</summary>
    internal string? FieldTip(string label)
        => _inspector.Children.OfType<FormGrid>().Select(g => g.Cell(label)).FirstOrDefault(c => c is not null) is { } cell ? ArgField.TipOf(cell) : null;

    /// <summary>속성의 그 이름의 칸을 걸음 수만큼 끈 것과 같다. 끌 수 없는 칸이면 false.</summary>
    internal bool ScrubField(string label, int steps, bool fine = false)
    {
        foreach (FormGrid grid in _inspector.Children.OfType<FormGrid>())
        {
            if (grid.Cell(label) is { } cell && grid.SpecOf(label) is { } spec)
            {
                return ArgField.TryScrub(spec, cell, steps, fine);
            }
        }

        return false;
    }
}
