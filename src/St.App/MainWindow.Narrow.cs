using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using St.App.Views;

namespace St.App;

public partial class MainWindow
{
    // 본문과 별도 창 사이를 옮길 때 검색어와 입력 중인 속성을 함께 유지한다.
    private readonly Grid _commandEditor = new() { ColumnDefinitions = new ColumnDefinitions("Auto,5,*") };
    private readonly Border _catalogPane = new() { Width = DefaultCatalogWidth, BorderBrush = Palette.Line, BorderThickness = new Thickness(0, 0, 1, 0) };
    private readonly TextBlock _emptyInspector = new()
    {
        Text = "왼쪽에서 커맨드나 카드를 선택하세요.",
        Margin = new Thickness(14),
        TextWrapping = TextWrapping.Wrap,
        Foreground = Palette.Faint,
    };

    private void BuildCommandEditor()
    {
        _catalogPane.Child = BuildCatalogPanel();
        Thumb grip = new()
        {
            Background = Palette.Line,
            Cursor = new Cursor(StandardCursorType.SizeWestEast),
        };
        grip.DragDelta += (_, e) =>
            SetCatalogWidth(Math.Clamp(_catalogPane.Bounds.Width + e.Vector.X, CatalogMin, _catalogPane.MaxWidth));

        _consoleScroll.Content = _inspector;
        _anchorHint.Margin = new Thickness(10, 4, 10, 0);
        DockPanel.SetDock(_anchorHint, Dock.Top);
        DockPanel fields = new() { Children = { _anchorHint, new Grid { Children = { _consoleScroll, _emptyInspector } } } };
        Grid.SetColumn(grip, 1);
        Grid.SetColumn(fields, 2);
        _commandEditor.Children.Add(_catalogPane);
        _commandEditor.Children.Add(grip);
        _commandEditor.Children.Add(fields);
        _commandEditor.SizeChanged += (_, e) =>
            _catalogPane.MaxWidth = Math.Max(CatalogMin, e.NewSize.Width * 0.42);
        _inspector.Children.CollectionChanged += (_, _) => _emptyInspector.IsVisible = ConsoleEmpty;
    }
}
