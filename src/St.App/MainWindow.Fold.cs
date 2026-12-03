using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using St.App.Views;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// 접어 두기(K12 — docs/PLAN.md §2.9) — 만들어 두면 거의 안 보는 커맨드를 줄마다 접는다. 표시는 대본의 그 줄 끝에 남는다(<c>// fold</c> · <c>// open</c>).
/// 세우기는 표시가 없으면 접혀 있다. 접힌 것은 스텝 아래 「접어 둔 것 N」을 눌러 그 스텝만 편다 — 편 것은 화면의 상태다(대본에 쓰지 않는다).
/// 편 스텝의 접힌 커맨드는 흐리게 「접힘」 딱지를 달고 서며, 다른 커맨드처럼 고르고 고치고 뺀다.
/// </summary>
public partial class MainWindow
{
    // 펴 둔 스텝 — "파일|LineId|앵커". 줄을 옮겨도 그 줄로 돌아오면 펴져 있다. 창을 닫으면 잊는다.
    private readonly HashSet<string> _expandedSteps = new(StringComparer.Ordinal);

    private string? StepKey(string anchor)
        => _lines.SelectedItem is LibraryLine line ? $"{line.File.Script.Path}|{line.Read.LineId}|{anchor}" : null;

    /// <summary>그 스텝을 펴 두었는가.</summary>
    internal bool StepExpanded(string anchor) => StepKey(anchor) is { } key && _expandedSteps.Contains(key);

    /// <summary>그 스텝의 접어 둔 것을 펴거나 접는다 — 「접어 둔 것 N」을 누른 것과 같다. 그런 스텝이 없으면 false.</summary>
    internal bool ToggleStepFold(string anchor)
    {
        if (StepKey(anchor) is not { } key || ShownOutline?.Steps.Any(s => s.Anchor == anchor) != true)
        {
            return false;
        }

        if (!_expandedSteps.Remove(key))
        {
            _expandedSteps.Add(key);
        }

        ShowSelectedLine();
        return true;
    }

    /// <summary>펴 둔 스텝을 따른 가운데의 꼴.</summary>
    private LineOutline ExpandSteps(LineOutline outline) => outline.Expand(StepExpanded);

    /// <summary>
    /// 고른 커맨드를 접어 두거나 꺼낸다(Ctrl+H) — 한 덩이로(되돌리기 한 칸). <paramref name="fold"/>를 주지 않으면 고른 것이 모두 접혀 있을 때 꺼내고,
    /// 아니면 접는다. 카드를 골랐으면 카드째다. 접은 것은 (스텝을 펴 두지 않았으면) 가운데에서 사라지고, 꺼낸 것은 고른 채다.
    /// </summary>
    internal EditOutcome? FoldPicked(bool? fold = null)
    {
        if (_picked.Count == 0 || ShownOutline is not { } outline)
        {
            return null;
        }

        List<OutlineCommand> commands = [.. outline.Steps.SelectMany(s => s.Commands).Where(c => _picked.Contains(c.Address))];

        if (commands.Count == 0)
        {
            return null;
        }

        bool folding = fold ?? !commands.All(c => LineOutline.IsFolded(c.Kind, c.Mark));
        List<CommandAddress> addresses = [.. commands.Select(c => c.Address)];

        EditOutcome? outcome = ApplyEdits([.. commands.Select(c => (LineEdit)new SetFold(c.Address, LineOutline.FoldTo(c.Kind, folding)))], keepStep: true);

        if (outcome is { Ok: true, Changed: true })
        {
            if (!folding)
            {
                // 꺼낸 것은 그대로 쥔다 — 표시만 바뀌어 주소가 같다.
                _picked.AddRange(addresses.Where(a => !_picked.Contains(a)));
                ShowSelectedLine();
            }

            _status.Text = folding
                ? $"{commands.Count}개를 접어 두었다 — 스텝 아래 「접어 둔 것」을 누르면 편다 · 되돌리기 Ctrl+Z"
                : $"{commands.Count}개를 꺼냈다 — 늘 보인다 · 되돌리기 Ctrl+Z";
        }

        return outcome;
    }

    /// <summary>스텝 아래의 「접어 둔 것 N — 펴기 / 접기」.</summary>
    private Border FoldedChip(OutlineStep step)
    {
        bool expanded = StepExpanded(step.Anchor);
        Border chip = Palette.Chip($"접어 둔 것 {step.Folded.Count} — {(expanded ? "접기" : "펴기")}", Palette.Dim, Brushes.Transparent);
        chip.BorderBrush = Palette.Line;
        chip.BorderThickness = new Thickness(1);
        chip.Cursor = new Cursor(StandardCursorType.Hand);
        ToolTip.SetTip(chip, string.Join(" · ", step.Folded.Select(c => c.Name)) + (expanded ? "\n이 스텝만 다시 접는다" : "\n이 스텝만 편다 — 고르고 고칠 수 있다"));
        chip.PointerPressed += (_, e) =>
        {
            ToggleStepFold(step.Anchor);
            e.Handled = true;
        };
        return chip;
    }

    /// <summary>편 스텝에 선 접힌 커맨드인가 — 가운데에서 흐리게 「접힘」을 단다.</summary>
    private static bool ShownFolded(OutlineCommand command) => LineOutline.IsFolded(command.Kind, command.Mark);

    /// <summary>고른 것을 접거나 꺼내는 단추 — 오른쪽 칸.</summary>
    private Button FoldButton(bool editable)
    {
        bool allFolded = ShownOutline is { } outline
            && outline.Steps.SelectMany(s => s.Commands).Where(c => _picked.Contains(c.Address)).All(ShownFolded);

        Button button = new() { Content = allFolded ? "꺼내기" : "접어 두기", IsEnabled = editable };
        button.Click += (_, _) => FoldPicked();
        ToolTip.SetTip(button, allFolded
            ? "Ctrl+H — 늘 보이게 한다(대본의 줄 끝 표시를 바꾼다)"
            : "Ctrl+H — 이 줄에서 접는다. 스텝 아래 「접어 둔 것」으로 편다(대본의 줄 끝에 // fold)");
        return button;
    }
}
