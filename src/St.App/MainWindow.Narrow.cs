using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using St.App.Views;

namespace St.App;

/// <summary>카탈로그는 편집 영역의 폭을 바꾸지 않고 오른쪽에 겹쳐 연다.</summary>
public partial class MainWindow
{
    private readonly Panel _drawerLayer = new() { IsVisible = false };
    private readonly Border _drawer = new()
    {
        Background = Palette.Panel,
        BorderBrush = Palette.Line,
        BorderThickness = new Thickness(1, 0, 0, 0),
        BoxShadow = BoxShadows.Parse("0 3 14 0 #3826323E"),
        HorizontalAlignment = HorizontalAlignment.Right,
        Width = DefaultCatalogWidth,
    };

    private Control BuildBodyHost(Control body)
    {
        Border scrim = new() { Background = Palette.Scrim };
        scrim.PointerPressed += (_, _) => CloseDrawer();

        Thumb grip = new()
        {
            Width = 4,
            Background = Brushes.Transparent,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.SizeWestEast),
        };
        grip.DragDelta += (_, e) => SetCatalogWidth(Math.Clamp(_drawer.Bounds.Width - e.Vector.X, CatalogMin, _drawer.MaxWidth));
        DockPanel.SetDock(grip, Dock.Left);
        _drawer.Child = new DockPanel { Children = { grip, BuildCatalogPanel() } };
        _drawerLayer.Children.Add(scrim);
        _drawerLayer.Children.Add(_drawer);
        body.SizeChanged += (_, e) => _drawer.MaxWidth = Math.Max(CatalogMin, e.NewSize.Width - 48);
        return new Grid { Children = { body, _drawerLayer } };
    }

    internal bool CloseDrawer()
    {
        if (!CatalogOpen) return false;
        SetCatalogOpen(false);
        return true;
    }
}
