using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Presentation.Core;
using St.App.Views;

namespace St.App;

/// <summary>
/// 세우기(K11 M4 — docs/PLAN.md §2.8) — 무대를 세우는 준비(<c>slot</c> · <c>cast</c> · <c>bg_spawn</c> · <c>actor</c> · <c>portrait</c>)는
/// 연출가의 종류가 아니라 평소엔 "보이지 않는 것 — 세우기 N"으로 접혀 있다. 그 딱지를 누르면 펴지고, 펴진 것은 다른 커맨드처럼
/// 고르고 고치고 뺀다. 편 채로 다른 줄로 옮겨도 펴져 있다(세우는 일을 하는 동안). 줄 목록 · 타임라인의 종류 필터와는 따로다.
/// </summary>
public partial class MainWindow
{
    private bool _setupOpen;

    /// <summary>세우기를 펴 두었는가.</summary>
    internal bool SetupOpen => _setupOpen;

    /// <summary>세우기를 펴거나 접는다 — 가운데를 다시 편다.</summary>
    internal void ToggleSetup()
    {
        _setupOpen = !_setupOpen;
        ShowSelectedLine();
    }

    /// <summary>가운데의 줄에 보일 종류 — 종류 필터에서 켠 것, 펴 두었으면 세우기도.</summary>
    private IReadOnlySet<CommandKind> OutlineKinds => _setupOpen ? new HashSet<CommandKind>(Kinds) { CommandKind.Setup } : Kinds;

    /// <summary>"보이지 않는 것 — 세우기 N"의 펴는 딱지.</summary>
    private Border SetupOpenChip(int count)
    {
        Border chip = Palette.Chip($"세우기 {count} — 펴기", Palette.Dim, Brushes.Transparent);
        chip.BorderBrush = Palette.Line;
        chip.BorderThickness = new Thickness(1);
        chip.Cursor = new Cursor(StandardCursorType.Hand);
        ToolTip.SetTip(chip, "무대를 세우는 준비(slot · cast · bg_spawn · actor)를 편다 — 고르고 고치고 뺄 수 있다");
        chip.PointerPressed += (_, e) =>
        {
            ToggleSetup();
            e.Handled = true;
        };
        return chip;
    }

    /// <summary>펴 두었을 때 줄의 맨 위에 서는 띠 — 접는 딱지. 이 줄에 세우기가 없으면 null.</summary>
    private Control? SetupBar(LineRead line)
    {
        if (!_setupOpen || !line.Steps.SelectMany(s => s.Commands).Any(c => c.Spec?.Kind == CommandKind.Setup))
        {
            return null;
        }

        Border fold = Palette.Chip("접기", Palette.Dim, Brushes.Transparent);
        fold.BorderBrush = Palette.Line;
        fold.BorderThickness = new Thickness(1);
        fold.Cursor = new Cursor(StandardCursorType.Hand);
        fold.PointerPressed += (_, e) =>
        {
            ToggleSetup();
            e.Handled = true;
        };

        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                Palette.Dot(CommandKind.Setup, 8),
                new TextBlock
                {
                    Text = "세우기를 펴 두었다 — 무대를 세우는 준비다. 고르고 고치고 뺄 수 있다",
                    FontSize = 12,
                    Foreground = Palette.Dim,
                    VerticalAlignment = VerticalAlignment.Center,
                },
                fold,
            },
        };
    }
}
