using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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

    private static TextBlock StageText(string text, IBrush ink, int size = 12) => new()
    {
        Text = text, Foreground = ink, FontSize = size, TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private Control StagePanel(LibraryLine line)
    {
        if (_stageCache is not { } cache || !ReferenceEquals(cache.File, line.File.Read))
        {
            _stageCache = cache = (line.File.Read, new StageHistory(line.File.Read));
        }
        var snapshot = cache.History.At(line.Read);
        var book = Gathered()?.Book;
        var panel = new StackPanel { Spacing = 6 };
        var note = StageText(StageMode == StageView.Changes ? "이전 줄 → 이 줄 끝  ·  대본 기준 추정" : "이 줄 끝  ·  대본 기준 추정", Palette.Faint, 11);
        ToolTip.SetTip(note, "같은 파일을 대본 순서로 읽습니다. 분기와 트윈 중간값은 제외합니다.\n값을 누르면 현재 줄에 추가하고, 번호를 누르면 원본으로 이동합니다.");
        panel.Children.Add(note);
        List<StageRow> shown = [];
        var rows = StageMode == StageView.Changes ? snapshot.After.Concat(snapshot.Removed) : snapshot.After;
        foreach (var row in rows)
        {
            if (StageMode == StageView.Visible && (row.Kind != StageTarget.Character || !row.Visible || row.Find("표정") is null))
            {
                continue;
            }
            var fields = row.Properties.Where(p => StageMode != StageView.Changes || snapshot.Changed(row, p)).ToList();
            if (StageMode == StageView.Changes && fields.Any(f => f.Label == "위치"))
            {
                fields.RemoveAll(f => f.Label is "기본 위치" or "누적 이동");
            }
            if (fields.Count == 0) continue;
            shown.Add(row);
            panel.Children.Add(StageCard(row, snapshot, fields, book));
        }
        ShownStage = shown;
        if (shown.Count == 0)
        {
            panel.Children.Add(StageText(StageMode switch
            {
                StageView.Changes => "이번 줄에서 달라진 속성이 없습니다.",
                StageView.Visible => "현재 보이는 인물이 없습니다.",
                _ => "이 파일에서 확인된 무대 정보가 없습니다.",
            }, Palette.Dim));
            if (StageMode != StageView.All)
            {
                Button all = SmallButton("전체 상태 보기");
                all.Click += (_, _) => SetStageMode(StageView.All);
                panel.Children.Add(all);
            }
        }
        return panel;
    }

    private Border StageCard(StageRow row, StageSnapshot snapshot, List<StageProperty> fields, ProjectBook? book)
    {
        bool removed = row.Find("등장") is not null;
        var previous = snapshot.Previous(row);
        string title = previous is not null && previous.Target != row.Target ? $"{previous.Target} → {row.Target}" : row.Target;
        var heading = StageText(title, Palette.Strong, 13);
        heading.FontWeight = FontWeight.SemiBold;
        var header = new DockPanel();
        if (!removed)
        {
            Button add = SmallButton("＋ 연출");
            add.IsEnabled = ShownOutline?.Editable == true;
            add.Flyout = new MenuFlyout { ItemsSource = StageActions(row).ToList() };
            DockPanel.SetDock(add, Dock.Right);
            header.Children.Add(add);
        }
        var names = new WrapPanel { ItemSpacing = 6, VerticalAlignment = VerticalAlignment.Center, Children = { heading } };
        if (row.Slot != null && row.Slot != row.Target) names.Children.Add(StageText(row.Slot, Palette.Faint, 11));
        if (row.Slot != null && !removed)
        {
            names.Children.Add(StageText(row.Visible ? "● 표시" : "○ 숨김", row.Visible ? Palette.Edited : Palette.Faint, 11));
        }
        header.Children.Add(names);
        var body = new StackPanel { Spacing = 3, Children = { header } };
        var values = new StackPanel { Spacing = 2 };
        foreach (var field in fields)
        {
            values.Children.Add(StagePropertyRow(field, previous?.Find(field.Label), snapshot.Changed(row, field)));
        }
        var content = new DockPanel();
        if (!removed && row.Slot != null)
        {
            var thumbs = new StackPanel { Spacing = 4, Margin = new Thickness(0, 2, 10, 0) };
            if (row.Find("배경") is { } image)
            {
                thumbs.Children.Add(StageThumb(image, BookShape.Wide, book?.Find("background", image.Value)));
            }
            if (row.Find("표정") is { } face && row.Find("포즈") is { } pose)
            {
                string key = ProjectBook.NormalizeFace(face.Value) ?? face.Value;
                var item = book?.Faces(row.Target, pose.Value)?.FirstOrDefault(i => i.Key == key);
                thumbs.Children.Add(StageThumb(face, BookShape.Face, item));
                thumbs.Children.Add(StageThumb(pose, BookShape.Portrait, item ?? book?.Outfits(row.Target)?.FirstOrDefault(i => i.Key == pose.Value)));
            }
            DockPanel.SetDock(thumbs, Dock.Left);
            content.Children.Add(thumbs);
        }
        content.Children.Add(values);
        body.Children.Add(content);
        Border card = new()
        {
            BorderThickness = new Thickness(1), BorderBrush = Palette.Line, Background = Palette.Panel,
            CornerRadius = new CornerRadius(5), Padding = new Thickness(9, 6), Child = body,
        };
        if (!removed && ShownOutline?.Editable == true) card.ContextMenu = new ContextMenu { ItemsSource = StageActions(row).ToList() };
        return card;
    }

    private IEnumerable<MenuItem> StageActions(StageRow row)
    {
        foreach (var field in row.Properties.DistinctBy(f => f.Command))
        {
            var choice = new MenuItem { Header = $"{field.Label}   {field.Command}" };
            choice.Click += (_, _) => AddStageProperty(field);
            yield return choice;
        }
        if (row.Kind != StageTarget.Character) yield break;
        foreach (var (label, command) in new[] { ("왼쪽", "left"), ("오른쪽", "right"), ("위", "up"), ("아래", "down"), ("모션", "motion"), ("이모지", "emoji") })
        {
            var choice = new MenuItem { Header = $"{label}   {command}" };
            choice.Click += (_, _) => PrepareStageAdd(command, [row.Slot!]);
            yield return choice;
        }
    }

    private Button StageThumb(StageProperty field, BookShape shape, BookItem? item)
    {
        var (width, height) = PictureLayout.Box(shape);
        var button = SmallButton($"{field.Label}\n{field.Value}");
        button.Width = width + 4;
        button.Height = height + 4;
        button.Padding = new Thickness(1);
        button.IsEnabled = ShownOutline?.Editable == true;
        if (item?.File is { } file)
        {
            var image = new Image { Width = width, Height = height, Stretch = Stretch.Uniform };
            var crop = shape == BookShape.Face && item.Width > 0 ? PictureLayout.FaceCrop(item.Width, item.Height) : ((int, int, int)?)null;
            Thumbs.Load(image, file, PictureLayout.DecodeWidth(shape, item.Width, item.Height), crop, item.Width);
            button.Content = image;
        }
        else
        {
            button.Content = StageText(field.Label, Palette.Dim, 11);
        }
        ToolTip.SetTip(button, $"{field.Label} {field.Value} · 현재 줄에 추가");
        button.Click += (_, _) => AddStageProperty(field);
        return button;
    }

    private Grid StagePropertyRow(StageProperty field, StageProperty? old, bool changed)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("68,*,57"), ColumnSpacing = 3 };
        grid.Children.Add(StageText(field.Label, Palette.Dim, 11));
        var value = new WrapPanel { ItemSpacing = 4, VerticalAlignment = VerticalAlignment.Center };
        if (changed && old != null && old.Value != field.Value)
        {
            value.Children.Add(StageText(old.Value + " →", Palette.Faint, 11));
        }
        var text = StageText(field.Value, changed ? Palette.PickedEdge : Palette.Strong);
        if (changed) text.FontWeight = FontWeight.SemiBold;
        value.Children.Add(text);
        var add = new Button
        {
            Content = value, Classes = { "link" }, HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(0, 2),
            IsEnabled = field.Command.Length > 0 && ShownOutline?.Editable == true,
        };
        string hint = field.Command switch
        {
            "place" => "기본 위치를 지정합니다. 누적 이동은 유지됩니다.",
            "bg_move" => "현재 배경 위치에서 움직일 거리를 지정합니다.",
            "move_reset" => "누적 이동을 초기화합니다.",
            "focus_scale" => "포커스 배율입니다. 깊이와 연기 배율은 별도로 적용됩니다.",
            _ => field.Label,
        };
        if (field.Command.Length > 0) ToolTip.SetTip(add, $"{hint}\n현재 줄에 {field.Command} 추가 · {AddLinkTarget()}");
        add.Click += (_, _) => AddStageProperty(field);
        Grid.SetColumn(add, 1);
        grid.Children.Add(add);

        if (!field.HasSource)
        {
            var neutral = StageText("기본", Palette.Faint, 11);
            neutral.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetColumn(neutral, 2);
            grid.Children.Add(neutral);
            return grid;
        }
        var source = Library?.StoryLines.FirstOrDefault(p => ReferenceEquals(p.Line.Read, field.Source));
        if (source != null)
        {
            string label = (source.Index + 1).ToString("D3");
            var jump = SmallButton(source.Episode == Episode ? label : $"↖ {label}");
            jump.HorizontalAlignment = HorizontalAlignment.Stretch;
            jump.Padding = new Thickness(2, 1);
            ToolTip.SetTip(jump, $"{field.Label} · {source.Episode.Title} · {label}줄로 이동\n{field.Change.Name} {string.Join(" ", field.Change.Args)}");
            jump.Click += (_, _) => JumpToChange(source, field);
            Grid.SetColumn(jump, 2);
            grid.Children.Add(jump);
        }
        return grid;
    }

    internal bool AddStageProperty(StageProperty field) => PrepareStageAdd(field.Command, field.Arguments);

    private bool PrepareStageAdd(string name, string[] args)
    {
        if (FindEntry(name) is not { IsCard: false } entry || !StartAdd(entry) || Pending.Count != 1)
        {
            return false;
        }
        var command = Pending[0];
        Array.Copy(args, command.Values, Math.Min(args.Length, command.Values.Length));
        RefreshInspector();
        SetConsoleOpen(true, activate: true);
        return true;
    }

    private void JumpToChange(StoryPlace source, StageProperty field)
    {
        GoTo(source);
        if (field.Address is not { } address)
        {
            _status.Text = $"원문 {field.Change.Line}행 · {field.Change.Name}";
            return;
        }
        if (_kindButtons.TryGetValue(address.Kind, out var toggle)) toggle.IsChecked = true;
        PickCommand(address);
    }
}
