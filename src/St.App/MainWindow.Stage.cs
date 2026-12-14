using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Reading;

namespace St.App;

public partial class MainWindow
{
    private (YarnFileRead File, StageHistory History)? _stageCache;
    internal IReadOnlyList<StageRow> ShownStage { get; private set; } = [];

    private Button StageToggle()
    {
        var toggle = SmallButton(_settings.StageSummaryOpen ? "▾ 무대 상태" : "▸ 무대 상태");
        ToolTip.SetTip(toggle, "이 줄 끝의 포즈·표정·배경·카메라를 대본에서 추정합니다. 마지막 변경 번호로 원본 커맨드를 엽니다.");
        toggle.Click += (_, _) => SetStageOpen(!_settings.StageSummaryOpen);
        return toggle;
    }

    internal void SetStageOpen(bool open)
    {
        _settings.StageSummaryOpen = open;
        _settings.Save(_settingsPath);
        ShowSelectedLine();
    }

    private Control StagePanel(LibraryLine line)
    {
        // 대본을 고치거나 다시 읽으면 새 파일 객체가 온다. 접혀 있을 때는 계산하지 않는다.
        if (_stageCache is not { } cache || !ReferenceEquals(cache.File, line.File.Read))
        {
            _stageCache = cache = (line.File.Read, new StageHistory(line.File.Read));
        }
        ShownStage = cache.History.After(line.Read);

        static TextBlock Cell(string text, int column, IBrush ink, int size = 12)
        {
            TextBlock block = new()
            {
                Text = text, Foreground = ink, FontSize = size,
                TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(block, column);
            return block;
        }

        static Grid Row() => new() { ColumnDefinitions = new ColumnDefinitions("2*,5*,60"), ColumnSpacing = 6 };
        StackPanel panel = new() { Spacing = 5 };
        var note = Cell("이 줄 끝 · 대본 기준 추정", 0, Palette.Dim, 11);
        ToolTip.SetTip(note, "같은 장면 파일의 앞 에피소드부터 순서대로 읽습니다. 분기 선택과 트윈 중간값은 반영하지 않습니다.");
        panel.Children.Add(note);
        if (ShownStage.Count == 0)
        {
            panel.Children.Add(Cell("이 장면에서 확인된 인물·배경·카메라가 없습니다.", 0, Palette.Faint));
        }
        else
        {
            Grid head = Row();
            head.Children.Add(Cell("대상", 0, Palette.Faint, 11));
            head.Children.Add(Cell("상태", 1, Palette.Faint, 11));
            head.Children.Add(Cell("마지막 변경", 2, Palette.Faint, 11));
            panel.Children.Add(head);
        }

        foreach (var item in ShownStage)
        {
            Grid row = Row();
            StackPanel target = new() { VerticalAlignment = VerticalAlignment.Center };
            target.Children.Add(Cell(item.Target, 0, Palette.Strong));
            if (item.Slot is { } slot && slot != item.Target)
            {
                target.Children.Add(Cell(slot, 0, Palette.Faint, 10));
            }
            row.Children.Add(target);
            row.Children.Add(Cell(item.Value, 1, Palette.Dim));
            var source = Library?.StoryLines.FirstOrDefault(p => ReferenceEquals(p.Line.Read, item.Source));
            if (source is not null)
            {
                string label = (source.Index + 1).ToString("D3");
                var jump = SmallButton(source.Episode == Episode ? label : $"↖ {label}");
                jump.HorizontalAlignment = HorizontalAlignment.Stretch;
                ToolTip.SetTip(jump, $"{source.Episode.Title} · {label}줄\n{item.Change.Name} {string.Join(" ", item.Change.Args)}");
                jump.Click += (_, _) => JumpToChange(source, item);
                Grid.SetColumn(jump, 2);
                row.Children.Add(jump);
            }
            else
            {
                row.Children.Add(Cell($"{item.Change.Line}행", 2, Palette.Faint));
            }
            panel.Children.Add(row);
        }

        return new Border
        {
            BorderBrush = Palette.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5),
            Padding = new Thickness(10, 8), Child = panel,
        };
    }

    private void JumpToChange(StoryPlace source, StageRow item)
    {
        GoTo(source);
        if (item.Address is not { } address)
        {
            _status.Text = $"원문 {item.Change.Line}행 · {item.Change.Name}";
            return;
        }
        // 필요한 트랙만 다시 보인다. 접힌 세우기 커맨드는 PickCommand가 해당 스텝에서 펼친다.
        if (_kindButtons.TryGetValue(address.Kind, out var toggle))
        {
            toggle.IsChecked = true;
        }
        PickCommand(address);
    }
}
