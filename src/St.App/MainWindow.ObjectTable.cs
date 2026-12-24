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
    private SlotOrigin? _expandedSlot;

    private static Grid SlotLine() => new()
    {
        ColumnDefinitions = new ColumnDefinitions("2.25*,*,*,0.85*,1.08*,1.08*,32"),
    };

    private static void Put(Grid grid, int column, Control cell, int span = 1)
    {
        Grid.SetColumn(cell, column);
        Grid.SetColumnSpan(cell, span);
        grid.Children.Add(cell);
    }

    private static TextBlock SlotText(string value, IBrush color, int size = 12)
    {
        var text = StageText(value, color, size);
        text.TextWrapping = TextWrapping.NoWrap;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        return text;
    }

    private static Button SlotCell(Control content, string tip)
    {
        var cell = new Button
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(2), Padding = new Thickness(0),
            MinWidth = 0, MinHeight = 0, Content = content, RenderTransform = null,
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        ToolTip.SetTip(cell, tip);
        return cell;
    }

    private Control ObjectTable(List<StageRow> rows, StageSnapshot snapshot, Func<StageProperty, Control, string, Button> Edit)
    {
        var table = new StackPanel { Name = "ObjectTable" };
        var header = SlotLine();
        header.Height = 30;
        header.Background = Palette.Panel;
        Put(header, 0, SlotText("슬롯 / 배역", Palette.Dim, 11));
        foreach (var (column, title) in new[] { (1, "위치"), (3, "깊이"), (4, "Focus"), (6, "효과") })
        {
            var label = SlotText(title, Palette.Dim, 11);
            label.TextAlignment = TextAlignment.Center;
            if (column is 1 or 4)
            {
                label.VerticalAlignment = VerticalAlignment.Top;
                Put(header, column, label, 2);
                for (int i = 0; i < 2; i++)
                {
                    var axis = SlotText(i == 0 ? "X" : "Y", Palette.Faint, 10);
                    axis.VerticalAlignment = VerticalAlignment.Bottom;
                    axis.TextAlignment = TextAlignment.Right;
                    axis.Margin = new Thickness(0, 0, 5, 1);
                    Put(header, column + i, axis);
                }
            }
            else Put(header, column, label);
        }
        table.Children.Add(header);

        foreach (var row in rows)
        {
            var line = SlotLine();
            line.Height = 38;
            bool selected = SameObject(row);
            if (selected) line.Background = Palette.Picked;
            var cast = row.Find("배역")!;
            var pose = row.Find("포즈");
            var face = row.Find("표정");
            var slot = (row.Stage == StageRoles.MainStageKey ? "" : row.Stage + "/") + row.Slot;
            var name = SlotText(slot, selected ? Palette.PickedEdge : Palette.Strong);
            name.FontWeight = FontWeight.SemiBold;
            var select = SlotCell(name, $"{slot} · {(face == null ? "미배정" : row.Visible ? "표시" : "숨김")}\n클릭으로 선택 또는 해제 · 우클릭으로 연출 추가");
            select.Name = "SelectSlot";
            _slotVisuals.Add((row, line, name));
            select.Click += (_, _) => SelectObject(SameObject(row) ? null : row);
            var identity = new Grid { RowDefinitions = new RowDefinitions("*,*") };
            identity.Children.Add(select);
            if (ShownOutline?.Editable == true)
                select.ContextMenu = new ContextMenu { ItemsSource = StageActions(row).ToList() };

            Control actor;
            if (face != null && pose != null)
            {
                var key = $"{row.Target}_{pose.Value}_{face.Value}";
                var parts = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"),
                    HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = 260 };
                foreach (var (partIndex, field, value) in new[] { (0, cast, row.Target), (1, pose, "_" + pose.Value), (2, face, "_" + face.Value) })
                {
                    var ink = snapshot.Changed(row, field) ? Palette.PickedEdge : Palette.Dim;
                    var part = Edit(field, SlotText(value, ink, 11), $"{key} · {field.Label} 편집");
                    part.Name = "Edit" + field.Command;
                    Put(parts, partIndex, part);
                }
                actor = parts;
            }
            else actor = Edit(cast, SlotText("미배정", Palette.Faint, 11), "배역 지정");
            Grid.SetRow(actor, 1);
            identity.Children.Add(actor);
            Put(line, 0, identity);

            void Number(int column, StageProperty field, string value, string hint, bool focus = false)
            {
                var ink = focus ? value == "0" ? Palette.Faint : Palette.PickedEdge : Palette.Strong;
                var text = SlotText(value, ink);
                if (focus && value != "0") text.FontWeight = FontWeight.SemiBold;
                text.TextAlignment = column == 3 ? TextAlignment.Center : TextAlignment.Right;
                var fit = new Viewbox { StretchDirection = StretchDirection.DownOnly,
                    HorizontalAlignment = column == 3 ? HorizontalAlignment.Center : HorizontalAlignment.Right,
                    Margin = new Thickness(1, 0, column == 3 ? 1 : 4, 0), Child = text };
                var button = Edit(field, fit, hint);
                if (column is 1 or 3 or 4)
                {
                    button.BorderThickness = new Thickness(1, 0, 0, 0);
                    button.BorderBrush = Palette.Line;
                }
                Put(line, column, button);
            }
            static string Units(float n) => UnitToken.FormatUnits(n, BuiltinTuning.Reducer.ReferenceStageWidth);
            var place = row.Find("기본 위치")!;
            var depth = row.Find("깊이")!;
            var offset = row.Find("포커스 위치")!;
            var hint = $"기본 위치   {place.Value}\n누적 이동   {row.Find("누적 이동")!.Value}\n현재 위치   {row.Find("위치")!.Value}\n클릭으로 기본 위치 편집";
            Number(1, place, Units(row.SlotPosition.X), hint);
            Number(2, place, Units(row.SlotPosition.Y), hint);
            Number(3, depth, depth.Value, $"깊이 {depth.Value} · depth");
            for (int i = 0; i < 2; i++)
            {
                var value = Units(i == 0 ? row.FocusOffset.X : row.FocusOffset.Y);
                if (value != "0" && !value.StartsWith('-')) value = "+" + value;
                Number(4 + i, offset, value, $"임시 이동   {offset.Value}\nfocus_move · 기존 보정값을 교체합니다.", true);
            }

            bool expanded = row.Origin != null && row.Origin == _expandedSlot;
            bool active = row.Find("비주얼")!.Value != "없음";
            var arrow = SlotText(expanded ? "▾" : "▸", active ? Palette.PickedEdge : Palette.Dim, 15);
            arrow.TextAlignment = TextAlignment.Center;
            var expand = SlotCell(arrow, $"효과 및 상세 설정 · {row.Find("비주얼")!.Value}");
            expand.Name = "SlotEffects";
            expand.Click += (_, _) =>
            {
                _expandedSlot = expanded ? null : row.Origin;
                RefreshBottomDetails();
            };
            Put(line, 6, expand);
            table.Children.Add(new Border { BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Palette.Line, Child = line });
            if (!expanded) continue;
            var details = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 22, Margin = new Thickness(4, 3) };
            string[] labels = ["비주얼", "블러", "내부 림", "외부 림", "방향", "불투명도", "크기", "포커스 회전",
                "누적 이동", "누적 회전", "연기 이동", "연기 회전", "연기 배율"];
            int index = 0;
            foreach (string key in labels)
            {
                if (row.Find(key) is not { } field) continue;
                if (index % 2 == 0) details.RowDefinitions.Add(new RowDefinition(26, GridUnitType.Pixel));
                var pair = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 4 };
                Put(pair, 0, SlotText(ObjectLabel(key), Palette.Dim, 11));
                var value = SlotText(field.Value, Palette.Strong, 11);
                value.TextAlignment = TextAlignment.Right;
                Put(pair, 1, value);
                string action = field.Command switch
                {
                    "move_reset" => "누적 이동 초기화",
                    "char_move_to" or "rotate_by" => "추가할 변화량 입력",
                    "char_visual" => "비주얼 프리셋과 강도 편집",
                    _ => $"{field.Command} 편집",
                };
                var edit = Edit(field, pair, $"{ObjectLabel(key)} · {field.Value}\n{action}");
                Grid.SetRow(edit, index / 2);
                Put(details, index++ % 2, edit);
            }
            var extra = SlotCell(SlotText("＋ 연출 추가", Palette.PickedEdge, 11), "이 슬롯에 새 명령 추가");
            extra.Flyout = new MenuFlyout { ItemsSource = StageActions(row).ToList() };
            extra.IsEnabled = ShownOutline?.Editable == true;
            Grid.SetRow(extra, index / 2);
            Put(details, 1, extra);
            var divider = new Border { Background = Palette.Line, Width = 1, HorizontalAlignment = HorizontalAlignment.Center };
            Grid.SetRowSpan(divider, details.RowDefinitions.Count);
            Put(details, 0, divider, 2);
            table.Children.Add(details);
        }
        return table;
    }
}
