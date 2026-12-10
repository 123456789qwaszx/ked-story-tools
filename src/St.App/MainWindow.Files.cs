using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using St.App.Views;
using St.Authoring.Composing;
using St.Authoring.Editing;

namespace St.App;

public partial class MainWindow
{
    private readonly TextBlock _pathText = new() { VerticalAlignment = VerticalAlignment.Center, Foreground = Palette.Dim, FontSize = 12 };

    private readonly Button _undoButton = new() { Content = "↶ 되돌리기" };
    private readonly Button _redoButton = new() { Content = "↷ 다시 하기" };

    /// <summary>위의 경로 글 — 연 폴더, 프로젝트 안의 연출 층이면 그 뒤에 쓰는 곳(<c>→ game/story/&lt;이야기&gt;</c>).</summary>
    internal string PathLine => _pathText.Text ?? string.Empty;

    private Control BuildToolbar()
    {
        Button open = new() { Content = "대본 폴더 열기…" };
        open.Click += async (_, _) => await PickFolderAsync();

        Button link = new() { Content = "이야기 잇기…" };
        link.Click += (_, _) => ShowLink();
        ToolTip.SetTip(link, "이야기의 대사 층 · 연출 층과 유니티의 게임 폴더를 잇는다 — PC마다 한 번. 프로젝트 안의 이야기는 이을 것이 없다 — 연출 층(staging)을 처음 세울 때만 쓴다");

        Button reload = new() { Content = "다시 읽기" };
        reload.Click += (_, _) => RefreshFromDisk();

        Button catalog = new() { Content = "카드 폴더…" };
        catalog.Click += async (_, _) => await PickCatalogAsync();
        ToolTip.SetTip(catalog, "연출 카드의 카탈로그(cards.json · kinds.json이 든 폴더)를 고른다 — 이 대본에 기억해 둔다");

        _undoButton.Click += (_, _) => Undo();
        _redoButton.Click += (_, _) => Redo();
        ToolTip.SetTip(_undoButton, "Ctrl+Z — 마지막 고침을 되돌려 파일에 쓴다");
        ToolTip.SetTip(_redoButton, "Ctrl+Y · Ctrl+Shift+Z");
        ToolTip.SetTip(reload, "F5 — 디스크의 대본을 다시 읽는다. 바깥에서 바뀐 파일의 되돌리기는 비워진다");

        // 창으로 돌아오면 디스크를 다시 본다 — 다른 도구가 대본을 다시 냈을 수 있다.
        Activated += (_, _) => RefreshFromDisk();

        Button settings = new() { Content = "설정" };
        settings.Click += (_, _) => ShowSettings(SettingsTab.Shortcuts);
        ToolTip.SetTip(settings, "단축키(F1) · 기타");

        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { open, link, BuildPlayButton(), _undoButton, _redoButton, reload, catalog, _catalogToggle, settings, _pathText } };
    }

    private async Task PickFolderAsync()
    {
        IReadOnlyList<IStorageFolder> picked = await StorageProvider.OpenFolderPickerAsync(
            new FolderPickerOpenOptions { Title = "대본 폴더(.yarn이 든 곳)를 고른다", AllowMultiple = false });

        if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } path)
        {
            OpenPath(path);
        }
    }

    /// <summary>
    /// 켤 때 받은 경로를 연다(docs/PLAN.md §2.13) — 런처가 이야기를 골라 이 툴을 열거나, 사람이 폴더를 실행 파일에 끌어 놓았을 때.
    ///
    ///   이야기 폴더 — 안에 연출 층(<c>staging</c>)이 있다   그 연출 층을 연다
    ///   이야기 폴더 — 대사 층(<c>exported/yarn</c>)만 있다  「이야기 잇기」를 그 폴더로 채워 띄운다. 연출 층을 세울지는 사람이 정한다
    ///   그 밖 — 연출 층 폴더 · 대본 폴더 · .yarn 파일         그대로 연다
    ///
    /// 없는 경로면 알리고 빈 채로 뜬다 — 마지막에 연 것으로 넘어가지 않는다(다른 것을 보고 있다고 믿게 하지 않는다).
    /// </summary>
    internal void OpenStartPath(string path)
    {
        string full;

        try
        {
            full = Path.GetFullPath(path);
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

        if (Directory.Exists(full))
        {
            string staging = StoryLink.StagingOf(full);

            if (Directory.Exists(staging))
            {
                full = staging;
            }
            else if (Directory.Exists(Path.GetFullPath(Path.Combine(staging, ComposeSettings.DefaultDialogue))))
            {
                ResetPickers();
                _status.Text = "이 이야기에는 연출 층이 아직 없다 — 「이야기 잇기」에서 「잇고 열기」를 누르면 세운다";

                // 「이야기 잇기」는 주인 창이 뜬 뒤에 띄운다.
                string story = full;
                void ShowLinkOnce(object? sender, EventArgs e)
                {
                    Opened -= ShowLinkOnce;
                    ShowLink();
                    TypeLinkStory(story);
                }

                Opened += ShowLinkOnce;
                return;
            }
        }

        OpenPath(full);

        if (_session is null)
        {
            ResetPickers();
        }
    }

    /// <summary>대본(파일이나 폴더)을 연다 — 줄 목록을 채우고, 다음에 켜면 다시 열게 설정에 남긴다.</summary>
    internal void OpenPath(string path)
    {
        try
        {
            _session = EditSession.Open(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _status.Text = $"열지 못했다 — {exception.Message}";
            return;
        }

        // 프로젝트가 정한 게임 폴더는 어디에도 적혀 있지 않다 — 어디에 쓰는지 경로 곁에 보인다.
        _pathText.Text = _session.Layers?.ProjectGame(_session.Root) is { } game ? $"{_session.Root}  →  {game}" : _session.Root;
        _settings.LastPath = _session.Root;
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
