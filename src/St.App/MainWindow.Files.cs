using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using St.App.Views;
using St.Authoring.Composing;
using St.Authoring.Editing;

namespace St.App;

public partial class MainWindow
{
    // 경로는 앞을 줄여 끝(이야기 · 폴더 이름)이 보이게 — 전체는 툴팁에(§2.21 W1).
    private readonly TextBlock _pathText = new() { VerticalAlignment = VerticalAlignment.Center, Foreground = Palette.Dim, FontSize = 12, TextTrimming = Avalonia.Media.TextTrimming.PrefixCharacterEllipsis, Margin = new Avalonia.Thickness(10, 0, 0, 0) };

    private static Button ToolButton(string name, string path)
    {
        Button button = new()
        {
            Classes = { "tool" },
            Content = new PathIcon { Width = 14, Height = 14, Data = Avalonia.Media.Geometry.Parse(path) },
        };
        Avalonia.Automation.AutomationProperties.SetName(button, name);
        return button;
    }

    private readonly Button _undoButton = ToolButton("되돌리기", "M0,6 L6,0 V4.9 H9 C14,4.9 16,8 16,12 V14 H14 V12 C14,8.7 12.5,7 9,7 H6 V12 Z");
    private readonly Button _redoButton = ToolButton("다시 하기", "M16,6 L10,0 V4.9 H7 C2,4.9 0,8 0,12 V14 H2 V12 C2,8.7 3.5,7 7,7 H10 V12 Z");

    // 도구 모음의 메뉴(☰) — 자주 쓰지 않는 것은 여기로(§2.21 W1). 카탈로그 칸의 펴짐은 체크로 보인다.
    private readonly MenuItem _catalogMenuItem = new() { Header = "카탈로그 · 명세 (F2)", ToggleType = MenuItemToggleType.CheckBox };
    private readonly Button _menuButton = ToolButton("메뉴", "M0,1 H16 V2.6 H0 Z M0,7 H16 V8.6 H0 Z M0,13 H16 V14.6 H0 Z");

    /// <summary>메뉴의 「카탈로그 칸」에 체크가 서 있는가.</summary>
    internal bool CatalogMenuChecked => _catalogMenuItem.IsChecked;

    /// <summary>도구 모음 메뉴의 항목 이름 — 차례대로(시험이 본다).</summary>
    internal IReadOnlyList<string> MenuItems => (_menuButton.Flyout as MenuFlyout)?.Items.OfType<MenuItem>().Select(m => m.Header as string ?? string.Empty).ToList() ?? [];

    /// <summary>위의 경로 글 — 연 폴더, 프로젝트 안의 연출 층이면 그 뒤에 쓰는 곳(<c>→ game/script</c>).</summary>
    internal string PathLine { get; private set; } = string.Empty;

    /// <summary>
    /// 도구 모음 — 늘 쓰는 셋(재생 · 되돌리기 · 다시 하기)만 단추로, 나머지는 메뉴(☰)에(§2.21 W1 — 작은 보조 툴). 경로는 남은 폭에 앞을 줄여 선다.
    /// </summary>
    private Control BuildToolbar()
    {
        MenuItem open = new() { Header = "프로젝트 또는 대본 폴더 열기…" };
        open.Click += async (_, _) => await PickFolderAsync();

        MenuItem reload = new() { Header = "다시 읽기 (F5)" };
        reload.Click += (_, _) => RefreshFromDisk();
        ToolTip.SetTip(reload, "디스크의 대본을 다시 읽는다. 바깥에서 바뀐 파일의 되돌리기는 비워진다");

        MenuItem catalog = new() { Header = "카드 폴더…" };
        catalog.Click += async (_, _) => await PickCatalogAsync();
        ToolTip.SetTip(catalog, "연출 카드의 카탈로그(cards.json · kinds.json이 든 폴더)를 고른다 — 이 대본에 기억해 둔다");

        _catalogMenuItem.Click += (_, _) => ToggleConsole();

        MenuItem settings = new() { Header = "설정 · 단축키 (F1)" };
        settings.Click += (_, _) => ShowSettings(SettingsTab.Shortcuts);

        MenuFlyout menu = new() { Items = { open, reload, catalog, _catalogMenuItem, settings } };
        _menuButton.Flyout = menu;
        ToolTip.SetTip(_menuButton, "대본 폴더 열기 · 다시 읽기 · 카드 폴더 · 카탈로그 칸 · 설정");

        _undoButton.Click += (_, _) => Undo();
        _redoButton.Click += (_, _) => Redo();
        ToolTip.SetTip(_undoButton, "되돌리기 (Ctrl+Z) — 마지막 고침을 되돌려 파일에 쓴다");
        ToolTip.SetTip(_redoButton, "다시 하기 (Ctrl+Y · Ctrl+Shift+Z)");

        // 창으로 돌아오면 디스크를 다시 본다 — 다른 도구가 대본을 다시 냈을 수 있다.
        Activated += (_, _) => RefreshFromDisk();

        StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _menuButton, BuildPlayButton(), _undoButton, _redoButton } };
        DockPanel.SetDock(buttons, Dock.Left);
        return new DockPanel { LastChildFill = true, Children = { buttons, _pathText } };
    }

    private async Task PickFolderAsync()
    {
        IReadOnlyList<IStorageFolder> picked = await StorageProvider.OpenFolderPickerAsync(
            new FolderPickerOpenOptions { Title = "KED 프로젝트 또는 대본 폴더 선택", AllowMultiple = false });

        if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } path)
        {
            OpenStartPath(path);
        }
    }

    internal void OpenStartPath(string path, string? startLine = null)
    {
        string full;

        try
        {
            full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            ResetPickers();
            _status.Text = $"열지 못했다 — 경로로 읽을 수 없다: {path}";
            return;
        }

        try
        {
            if (File.Exists(full) && Path.GetFileName(full).Equals(ProjectFolder.FileName, StringComparison.OrdinalIgnoreCase))
                full = Path.GetDirectoryName(full)!;
            var paths = File.Exists(Path.Combine(full, ProjectFolder.FileName))
                ? ComposeSettings.FromRoot(full) : ComposeSettings.Load(full);
            if (paths != null)
            {
                full = paths.Staging;
                if (!paths.Sources().Any())
                {
                    if (File.Exists(Path.Combine(full, ComposeFolder.RecordFileName)))
                        throw new InvalidDataException("Director에서 연출 삭제를 확인하세요.");
                    if (!Directory.Exists(paths.Dialogue) || !Directory.EnumerateFiles(paths.Dialogue, "*.yarn").Any())
                        throw new InvalidDataException("Director에서 먼저 대사를 내보내세요.");
                    WhenShown(() => ConfirmStart(paths, startLine));
                    return;
                }
            }
            if (!File.Exists(full) && !Directory.Exists(full)) throw new IOException($"없는 경로다: {full}");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            ResetPickers();
            _status.Text = $"열지 못했다 — {ex.Message}";
            return;
        }

        OpenPath(full);
        SelectStartLine(startLine);

        if (_session is null)
        {
            ResetPickers();
        }
    }

    private void SelectStartLine(string? id)
    {
        if (Library != null && id is { Length: > 0 } && !SelectLine(id))
            _status.Text = $"이 대본에서 줄 {id}을 찾지 못했습니다.";
    }

    /// <summary>대본(파일이나 폴더)을 연다 — 줄 목록을 채우고, 다음에 켜면 다시 열게 설정에 남긴다.</summary>
    internal void OpenPath(string path)
    {
        try
        {
            _session = EditSession.Open(path, workspace: _workspace);
            ForgetObject();
            _session.NewSceneSlots = _settings.SceneSlotCount;
            DisconnectLivePreview();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _status.Text = $"열지 못했다 — {exception.Message}";
            return;
        }

        // 프로젝트가 정한 게임 폴더는 어디에도 적혀 있지 않다 — 어디에 쓰는지 경로 곁에 보인다.
        PathLine = _session.Layers == null ? _session.Root : $"{_session.Root}  →  game/script";
        _pathText.Text = Path.GetFileName(_session.Layers?.Project ?? _session.Root);
        ToolTip.SetTip(_pathText, PathLine);
        if (!_workspace) _settings.LastPath = _session.Root;
        _settings.Save(_settingsPath);
        LoadRememberedCatalog();
        ForgetMotions();
        ResetPickers();
        RefreshPlayButton();

        // 연출 층이면 열면서 합쳤다 — 들인 것이나 들이지 못한 까닭을 알린다.
        if (ComposeStatus() is { } composed)
        {
            _status.Text = composed;
        }
    }
}
