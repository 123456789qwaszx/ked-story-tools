using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using St.App.Views;

namespace St.App;

/// <summary>
/// 좁은 창(docs/PLAN.md §2.21 W2 — 세로형 연출 편집기 4단계). 큰 플레이어 · 디렉터 곁에 작게 띄우면 칸이 다 들어가지 않는다 —
/// 가운데가 최소 폭(320)을 지키도록 <b>카탈로그 → 오른쪽 속성 → 목록</b>의 차례로 임시로 줄인다: 카탈로그는 숨고(F2는 겹친 칸으로 연다),
/// 오른쪽에 두었던 속성은 아래 칸으로 오고, 목록은 띠가 된다(F3 · Ctrl+F · 띠는 겹친 칸으로 연다).
/// 임시로 줄인 것은 사람이 정한 것(펴 둠 · 폭 · 속성의 자리)을 덮지 않는다 — 창을 넓히면 돌아오고, 창의 꼴에는 사람이 정한 것이 남는다.
/// 겹친 칸은 가운데 위에 뜬다 — 바깥(흐린 바탕)을 누르거나 Esc로 닫고, 목록에서 줄을 고르면 닫힌다.
/// </summary>
public partial class MainWindow
{
    // 겹친 칸의 자리 — 몸(_body) 위에 겹쳐 선다. 닫히면 보이지 않는다.
    private readonly Panel _drawerLayer = new() { IsVisible = false };
    private readonly Border _drawer = new()
    {
        Background = Palette.Panel,
        BorderBrush = Palette.Line,
        BoxShadow = BoxShadows.Parse("0 0 18 0 #80000000"),
        VerticalAlignment = VerticalAlignment.Stretch,
    };

    private DrawerKind _drawerKind;
    private Action? _drawerReturn;

    // 좁은 창이라 임시로 줄인 것.
    private bool _catalogCompact;
    private bool _inspectorCompact;

    /// <summary>겹친 칸에 무엇이 떠 있는가.</summary>
    internal enum DrawerKind
    {
        None,
        Library,
        Catalog,
    }

    /// <summary>지금 떠 있는 겹친 칸.</summary>
    internal DrawerKind Drawer => _drawerKind;

    /// <summary>좁은 창이라 임시로 줄인 것 — 카탈로그(숨김) · 오른쪽 속성(아래로) · 목록(띠).</summary>
    internal (bool Catalog, bool Inspector, bool Library) Compacted => (_catalogCompact, _inspectorCompact, _libraryPanel?.Compact == true);

    // 몸 위에 겹친 칸의 자리를 얹는다 — 흐린 바탕을 누르면 닫힌다.
    private Control BuildBodyHost(Control body)
    {
        Border scrim = new() { Background = new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)) };
        scrim.PointerPressed += (_, _) => CloseDrawer();
        _drawerLayer.Children.Add(scrim);
        _drawerLayer.Children.Add(_drawer);

        body.SizeChanged += (_, _) => ApplyCompact();
        return new Grid { Children = { body, _drawerLayer } };
    }

    /// <summary>
    /// 지금의 폭에 맞춰 임시로 줄인다 — 사람이 정한 칸들(목록 · 카탈로그 · 오른쪽 속성 · 그 폭)과 가운데의 최소 폭이 들어가지 않으면
    /// 카탈로그 → 오른쪽 속성 → 목록의 차례로. 창이 넓어지면 되돌린다. 칸을 펴고 접거나 폭 · 자리를 바꿀 때마다 다시 잰다.
    /// </summary>
    internal void ApplyCompact()
    {
        double width = _body.Bounds.Width;

        if (width <= 0 || _libraryPanel is null || _inspectorPanel is null)
        {
            return;
        }

        double library = _libraryPanel.IsOpen ? _libraryPanel.Width + 4 : SidePanel.StripWidth;
        double catalog = _catalogOpen ? CatalogWidth + 4 : 0;
        double inspector = !_inspectorPrefersRight ? 0 : _inspectorPanel.IsOpen ? _inspectorPanel.Width + 4 : SidePanel.StripWidth;

        bool catalogCompact = library + catalog + inspector + CenterMin > width;
        bool inspectorCompact = catalogCompact && inspector > 0 && library + inspector + CenterMin > width;
        bool libraryCompact = catalogCompact && library + (inspectorCompact ? 0 : inspector) + CenterMin > width;

        if (_catalogCompact != catalogCompact)
        {
            _catalogCompact = catalogCompact;

            if (!catalogCompact && _drawerKind == DrawerKind.Catalog)
            {
                CloseDrawer();
            }

            ApplyCatalogColumn();
        }

        if (!libraryCompact && _drawerKind == DrawerKind.Library)
        {
            CloseDrawer();
        }

        _libraryPanel.SetCompact(libraryCompact);

        if (_inspectorCompact != inspectorCompact)
        {
            _inspectorCompact = inspectorCompact;
            ApplyInspectorDock(!_inspectorPrefersRight || inspectorCompact);
        }
    }

    /// <summary>목록을 겹친 칸으로 연다 — 좁은 창에서 띠 · F3 · Ctrl+F. 넓은 창이면 아무것도 하지 않고 false.</summary>
    internal bool OpenLibraryDrawer()
    {
        if (_libraryPanel is not { Compact: true } panel)
        {
            return false;
        }

        if (_drawerKind == DrawerKind.Library)
        {
            return true;
        }

        CloseDrawer();
        Control content = panel.DetachBody();
        ShowDrawer(DrawerKind.Library, content, onRight: false, panel.Width, () =>
        {
            _drawer.Child = null;
            panel.AttachBody();
        });
        return true;
    }

    /// <summary>카탈로그를 겹친 칸으로 연다 — 좁은 창에서 F2 · 메뉴. 넓은 창이면 아무것도 하지 않고 false.</summary>
    internal bool OpenCatalogDrawer()
    {
        if (!_catalogCompact || _catalogColumn is not { } column)
        {
            return false;
        }

        if (_drawerKind == DrawerKind.Catalog)
        {
            return true;
        }

        CloseDrawer();
        _body.Children.Remove(column);
        column.IsVisible = true;
        ShowDrawer(DrawerKind.Catalog, column, onRight: true, CatalogWidth, () =>
        {
            _drawer.Child = null;
            Grid.SetColumn(column, 6);
            _body.Children.Add(column);
            ApplyCatalogColumn();
        });
        return true;
    }

    private void ShowDrawer(DrawerKind kind, Control content, bool onRight, double width, Action detach)
    {
        _drawerKind = kind;
        _drawerReturn = detach;
        _drawer.Child = content;
        _drawer.HorizontalAlignment = onRight ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        _drawer.BorderThickness = onRight ? new Thickness(1, 0, 0, 0) : new Thickness(0, 0, 1, 0);

        // 창보다 넓지 않게 — 가운데가 조금은 보여 겹친 것임을 안다.
        double room = Math.Max(SidePanel.StripWidth * 4, _body.Bounds.Width - 48);
        _drawer.Width = Math.Min(width, room);
        _drawerLayer.IsVisible = true;
    }

    /// <summary>겹친 칸을 닫는다 — 몸은 제자리로 돌아간다. 떠 있는 것이 없으면 false.</summary>
    internal bool CloseDrawer()
    {
        if (_drawerKind == DrawerKind.None)
        {
            return false;
        }

        _drawerLayer.IsVisible = false;
        _drawerKind = DrawerKind.None;
        Action? back = _drawerReturn;
        _drawerReturn = null;
        back?.Invoke();
        return true;
    }

    /// <summary>겹친 칸(흐린 바탕)을 누른 것과 같다(시험 손잡이).</summary>
    internal void ClickOutsideDrawer() => CloseDrawer();
}
