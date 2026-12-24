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

    /// <summary>위의 경로 글 — 연 폴더, 프로젝트 안의 연출 층이면 그 뒤에 쓰는 곳(<c>→ game/story/&lt;이야기&gt;</c>).</summary>
    internal string PathLine { get; private set; } = string.Empty;

    /// <summary>
    /// 도구 모음 — 늘 쓰는 셋(재생 · 되돌리기 · 다시 하기)만 단추로, 나머지는 메뉴(☰)에(§2.21 W1 — 작은 보조 툴). 경로는 남은 폭에 앞을 줄여 선다.
    /// </summary>
    private Control BuildToolbar()
    {
        MenuItem open = new() { Header = "프로젝트 또는 대본 폴더 열기…" };
        open.Click += async (_, _) => await PickFolderAsync();

        MenuItem link = new() { Header = "이야기 잇기… (고급)" };
        link.Click += (_, _) => ShowLink();
        ToolTip.SetTip(link, "외부 게임 폴더나 모션 파일을 직접 지정합니다. KED 프로젝트는 프로젝트 폴더만 열면 됩니다.");

        MenuItem reload = new() { Header = "다시 읽기 (F5)" };
        reload.Click += (_, _) => RefreshFromDisk();
        ToolTip.SetTip(reload, "디스크의 대본을 다시 읽는다. 바깥에서 바뀐 파일의 되돌리기는 비워진다");

        MenuItem catalog = new() { Header = "카드 폴더…" };
        catalog.Click += async (_, _) => await PickCatalogAsync();
        ToolTip.SetTip(catalog, "연출 카드의 카탈로그(cards.json · kinds.json이 든 폴더)를 고른다 — 이 대본에 기억해 둔다");

        _catalogMenuItem.Click += (_, _) => ToggleConsole();

        MenuItem settings = new() { Header = "설정 · 단축키 (F1)" };
        settings.Click += (_, _) => ShowSettings(SettingsTab.Shortcuts);

        // 손으로 고친 게임 yarn을 덮어쓴다(K8 C6) — 쓰지 못했을 때만 누를 수 있다. 위쪽의 경고 띠에도 같은 단추가 선다.
        MenuItem overwrite = new() { Header = "게임 yarn 덮어쓰기" };
        overwrite.Click += (_, _) => OverwriteGame();
        ToolTip.SetTip(overwrite, "연출 층을 합친 것으로 손으로 고친 게임 yarn을 덮어쓴다 — 합치기가 쓰지 못했을 때만");

        MenuFlyout menu = new() { Items = { open, link, reload, catalog, _catalogMenuItem, overwrite, settings } };
        menu.Opening += (_, _) => overwrite.IsEnabled = _session?.Composed?.Held == true;
        _menuButton.Flyout = menu;
        ToolTip.SetTip(_menuButton, "대본 폴더 열기 · 이야기 잇기 · 다시 읽기 · 카드 폴더 · 카탈로그 칸 · 설정");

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
            new FolderPickerOpenOptions { Title = "KED 프로젝트, 이야기 또는 대본 폴더 선택", AllowMultiple = false });

        if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } path)
        {
            OpenStartPath(path);
        }
    }

    /// <summary>
    /// 켤 때 받은 경로를 연다(docs/PLAN.md §2.13) — 런처가 이야기를 골라 이 툴을 열거나, 사람이 폴더를 실행 파일에 끌어 놓았을 때.
    ///
    ///   이야기 폴더 — 안에 연출 층(<c>staging</c>)이 있다   그 연출 층을 연다
    ///   KED 프로젝트 — 이야기가 여럿이면 고른다. 처음 연출할 때만 생성을 확인한다.
    ///   그 밖 — 연출 층 폴더 · 대본 폴더 · .yarn 파일         그대로 연다
    ///
    /// 없는 경로면 알리고 빈 채로 뜬다 — 마지막에 연 것으로 넘어가지 않는다(다른 것을 보고 있다고 믿게 하지 않는다).
    /// </summary>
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

        if (!File.Exists(full) && !Directory.Exists(full))
        {
            ResetPickers();
            _status.Text = $"열지 못했다 — 없는 경로다: {full}";
            return;
        }

        if (File.Exists(full) && Path.GetFileName(full).Equals(ProjectFolder.FileName, StringComparison.OrdinalIgnoreCase))
            full = Path.GetDirectoryName(full)!;
        if (File.Exists(Path.Combine(full, ProjectFolder.FileName)))
        {
            if (_session == null) ResetPickers();
            WhenShown(() => OpenProjectStory(full, startLine));
            return;
        }
        if (Directory.Exists(full))
        {
            string staging = StoryLink.StagingOf(full);

            if (Directory.Exists(staging))
            {
                full = staging;
            }
            else if (Directory.Exists(Path.GetFullPath(Path.Combine(staging, ComposeSettings.DefaultDialogue))))
            {
                if (_session == null) ResetPickers();
                _status.Text = StoryLink.ProjectStoryOf(full) != null
                    ? "프로젝트를 확인하고 ‘연출 시작’을 누르세요."
                    : "이야기 잇기에서 게임 폴더를 지정하세요.";
                WhenShown(() => ShowLink(full, startLine));
                return;
            }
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
            _session = EditSession.Open(path);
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
        PathLine = _session.Layers?.ProjectGame(_session.Root) is { } game ? $"{_session.Root}  →  {game}" : _session.Root;
        _pathText.Text = ProjectFolder.StoryOf(_session.Root) is { } project
            ? $"{Path.GetFileName(project.Project)} / {project.Story}"
            : Path.GetFileName(Path.TrimEndingDirectorySeparator(
            _session.Layers is null ? _session.Root : Path.GetDirectoryName(_session.Root) ?? _session.Root));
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
