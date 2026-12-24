using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using St.App.Views;
using St.Authoring.Composing;

namespace St.App;

/// <summary>
/// <b>이야기 잇기</b>(2026-12-09 — 런처로 받은 툴에는 명령줄이 없다 · ked-launcher 계획 §6.5 G3) — 위의 「이야기 잇기…」. 이야기 폴더(Story Director의
/// 프로젝트가 든 곳)와 유니티의 게임 폴더, 게임이 읽는 모션 파일을 골라 연출 층 폴더(<c>staging</c>)와 그 짝(<c>compose.json</c>)을 짓고 그 폴더를 연다 —
/// 여는 순간 대사 층과 합쳐 게임 폴더에 쓴다. 명령줄 <c>st compose --out</c>과 같은 짝이다(<see cref="StoryLink"/>).
/// 연출 층을 열어 둔 채 부르면 지금의 짝이 칸에 서 있다 — 다른 PC에서 자리가 다를 때 고쳐 잇는다.
///
/// <b>프로젝트 안의 이야기</b>(<see cref="ProjectFolder"/>)는 게임 폴더 · 모션 파일을 비워 둔다 — 프로젝트의 <c>game/</c>에서 스스로 찾는다.
/// 그때 이 창이 하는 일은 연출 층 폴더를 세우고 여는 것뿐이다(짝은 적지 않는다). 이야기 폴더 칸에 선 것에 따라 안내 글과 빈칸의 흐린 글이 바뀐다.
/// </summary>
public partial class MainWindow
{
    private Window? _linkWindow;
    private string? _startProjectStory;
    private string? _linkStartLine;
    private TextBox? _linkStory;
    private TextBox? _linkGame;
    private TextBox? _linkMotions;
    private TextBlock? _linkProblem;
    private TextBlock? _linkHint;

    private const string LinkHintText =
        "이야기의 대사 층(Story Director가 내는 exported/yarn)과 이 툴의 연출 층(staging), 유니티의 게임 폴더를 잇는다. " +
        "PC마다 한 번 — 이은 뒤로는 고칠 때마다 대사와 연출을 합쳐 게임 폴더에 쓴다.";

    private const string LinkProjectHintText =
        "프로젝트 안의 이야기다 — 게임 폴더와 모션 파일은 프로젝트의 game/에서 스스로 찾는다. 다른 곳에 쓰려면 아래 칸에 적는다.";

    private const string LinkGamePlaceholder = "<유니티 프로젝트>/Assets/Dialogue/Story/<이야기>";
    private const string LinkMotionsPlaceholder = "없어도 된다 — 한 줄에 하나";

    /// <summary>열린 「이야기 잇기」의 맨 위 안내 글 — 프로젝트 안의 이야기면 이을 것이 없다고 말한다. 닫혀 있으면 null.</summary>
    internal string? LinkHint => _linkHint?.Text;

    /// <summary>열린 「이야기 잇기」의 빈칸에 선 흐린 글 — 게임 폴더 · 모션 파일. 닫혀 있으면 null.</summary>
    internal (string Game, string Motions)? LinkPlaceholders
        => _linkWindow is null ? null : (_linkGame!.PlaceholderText ?? string.Empty, _linkMotions!.PlaceholderText ?? string.Empty);

    /// <summary>열린 「이야기 잇기」의 칸 — 이야기 폴더 · 게임 폴더 · 모션 파일(한 줄에 하나). 닫혀 있으면 null.</summary>
    internal (string Story, string Game, IReadOnlyList<string> Motions)? LinkForm
        => _linkWindow is null ? null : (_linkStory!.Text ?? string.Empty, _linkGame!.Text ?? string.Empty, MotionLines(_linkMotions!.Text));

    /// <summary>열린 「이야기 잇기」의 이야기 폴더 칸에 적는다 — 「찾기…」로 고른 것과 같다.</summary>
    internal void TypeLinkStory(string storyFolder)
    {
        if (_linkStory is not null)
        {
            _linkStory.Text = storyFolder;
        }
    }

    /// <summary>「이야기 잇기」 창에 선 막는 까닭 — 없거나 닫혀 있으면 null.</summary>
    internal string? LinkProblem => _linkProblem is { IsVisible: true } problem ? problem.Text : null;

    /// <summary>「이야기 잇기」 창을 연다 — 지금 연 폴더에서 짐작한 짝을 칸에 채운다. 이미 열려 있으면 앞으로 낸다.</summary>
    internal Window ShowLink(string? startStory = null, string? startLine = null)
    {
        if (_linkWindow is not null)
        {
            _linkWindow.Activate();
            return _linkWindow;
        }

        (string story, string game, IReadOnlyList<string> motions) = startStory == null
            ? GuessLink() : (startStory, string.Empty, Array.Empty<string>());
        ProjectStory? project = StoryLink.ProjectStoryOf(startStory);
        _startProjectStory = project != null ? startStory : null;
        _linkStartLine = startLine;

        _linkStory = new TextBox { Text = story, PlaceholderText = "Story Director의 프로젝트가 든 폴더" };
        _linkGame = new TextBox { Text = game, PlaceholderText = LinkGamePlaceholder };
        _linkMotions = new TextBox { Text = string.Join("\n", motions), AcceptsReturn = true, MinHeight = 60, PlaceholderText = LinkMotionsPlaceholder };
        _linkProblem = new TextBlock { FontSize = 12, Foreground = Palette.Warning, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        _linkHint = FormGrid.Hint(LinkHintText, Palette.Strong);

        // 이야기 폴더 칸의 글이 바뀌는 그 자리에서 맞춘다 — 고르거나 적는 대로 안내가 따라온다.
        _linkStory.PropertyChanged += (_, change) =>
        {
            if (change.Property == TextBox.TextProperty)
            {
                RefreshLinkHints();
            }
        };
        RefreshLinkHints();

        FormGrid form = new();
        form.Add("이야기 폴더", PathRow(_linkStory, () => PickLinkFolderAsync(_linkStory, "이야기 폴더(Story Director의 프로젝트가 든 곳)를 고른다")));
        form.Add("게임 폴더", PathRow(_linkGame, () => PickLinkFolderAsync(_linkGame, "유니티 프로젝트의 Assets/Dialogue/Story 아래 이 이야기의 폴더를 고른다")));
        form.Add("모션 파일", PathRow(_linkMotions, PickLinkMotionsAsync, "더하기…"));

        Button link = new() { Classes = { "primary" }, Content = project == null ? "잇고 열기" : "연출 시작" };
        link.Click += (_, _) => LinkFromForm();
        Button close = new() { Content = project == null ? "닫기" : "취소" };
        close.Click += (_, _) => _linkWindow?.Close();

        _linkWindow = new Window
        {
            Title = project == null ? "이야기 잇기" : "연출 시작",
            Width = project == null ? 640 : 480,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(14),
                Spacing = 8,
                Children =
                {
                    project == null ? _linkHint : FormGrid.Hint($"{Path.GetFileName(project.Project)} / {project.Story}", Palette.Strong),
                    project == null ? (Control)form : FormGrid.Hint(project.Project, Palette.Dim),
                    project != null ? FormGrid.Hint("이 이야기에 연출 폴더를 만들고 대사와 연출을 합칩니다. 게임 폴더와 모션 파일은 자동으로 찾습니다.", Palette.Dim) : FormGrid.Hint(
                        "이야기 폴더 — 그 안의 exported/yarn이 대사 층, staging이 연출 층이 된다(없으면 만든다). " +
                        "게임 폴더 — 유니티 프로젝트의 Assets/Dialogue/Story 아래 이 이야기의 폴더(이야기 폴더 밖). " +
                        "모션 파일 — 유니티가 읽는 몸짓 파일(*.motions.json). 고르면 타임라인에 모션의 길이와 곡선이 보인다.",
                        Palette.Faint),
                    _linkProblem,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { link, close } },
                },
            },
        };

        _linkWindow.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                _linkWindow?.Close();
            }
        };
        _linkWindow.Closed += (_, _) =>
        {
            if (_startProjectStory != null && _session == null)
                _status.Text = "연출을 시작하려면 메뉴에서 프로젝트 폴더를 열어 주세요.";
            _startProjectStory = null;
            _linkStartLine = null;
            (_linkWindow, _linkStory, _linkGame, _linkMotions, _linkProblem, _linkHint) = (null, null, null, null, null, null);
        };
        _linkWindow.Show(this);
        return _linkWindow;
    }

    /// <summary>
    /// 칸의 짝으로 잇고 연다 — 「잇고 열기」. 막히면 그 까닭을 창에 세우고 아무것도 쓰지 않는다. 이었으면 창을 닫고, 상태 줄은 합친 결과를 말한다.
    /// </summary>
    internal bool LinkFromForm()
    {
        if (LinkForm is not { } form)
        {
            return false;
        }

        // 확인창을 열어 둔 사이에 다른 창에서 연출을 만들었으면 그 설정을 그대로 쓴다.
        string? problem = _startProjectStory is { } story && Directory.Exists(StoryLink.StagingOf(story))
            ? OpenLinkedStory(story) : LinkStory(form.Story, form.Game, form.Motions);
        _linkProblem!.Text = problem;
        _linkProblem.IsVisible = problem is not null;

        if (problem is null)
        {
            SelectStartLine(_linkStartLine);
            _linkWindow?.Close();
        }

        return problem is null;
    }

    // 이야기 폴더 칸에 선 것이 프로젝트 안의 이야기면 이을 것이 없다 — 안내 글과 빈칸의 흐린 글이 그렇게 말한다.
    private void RefreshLinkHints()
    {
        if (_linkStory is null || _linkGame is null || _linkMotions is null || _linkHint is null)
        {
            return;
        }

        ProjectStory? story = StoryLink.ProjectStoryOf(_linkStory.Text);
        _linkHint.Text = story is null ? LinkHintText : LinkProjectHintText;
        _linkGame.PlaceholderText = story is null ? LinkGamePlaceholder : $"비워 두면 프로젝트의 {story.GameLabel}";
        _linkMotions.PlaceholderText = story is null ? LinkMotionsPlaceholder : "비워 두면 프로젝트의 game/에서 찾는다 — 한 줄에 하나";
    }

    /// <summary>잇고 연다 — 막는 까닭, 이었으면 null.</summary>
    internal string? LinkStory(string story, string game, IReadOnlyList<string> motions)
    {
        if (StoryLink.Problem(story, game, motions) is { } problem)
        {
            return problem;
        }

        try
        {
            StoryLink.Link(story, game, motions);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"잇지 못했다 — {exception.Message}";
        }

        return OpenLinkedStory(story);
    }

    private string? OpenLinkedStory(string story)
    {
        string staging = StoryLink.StagingOf(story);
        OpenPath(staging);

        // 열지 못했으면 OpenPath가 상태 줄에 까닭을 적었다.
        if (_session is null || !string.Equals(Path.GetFullPath(_session.Root), staging, StringComparison.OrdinalIgnoreCase))
        {
            return _status.Text ?? "열지 못했다";
        }

        _status.Text = ComposeStatus() is { } composed ? $"이었다 — {composed}" : "이었다 — 대사 층과 합쳐 게임 폴더에 썼다";
        return null;
    }

    // 지금 연 폴더에서 짐작한다 — 연출 층이면 그 짝, 짝 없는 연출 층(staging)이면 그 이야기, 대사 층을 든 폴더면 그 폴더.
    // 프로젝트가 정한 자리(적지 않은 게임 폴더 · 모션 파일)는 칸에 채우지 않는다 — 채우면 「잇고 열기」가 그것을 짝에 적는다.
    private (string Story, string Game, IReadOnlyList<string> Motions) GuessLink()
    {
        if (_session is not { } session)
        {
            return (string.Empty, string.Empty, []);
        }

        if (session.Layers is { } layers)
        {
            return (StoryLink.StoryOf(session.Root) ?? Path.GetDirectoryName(Path.GetFullPath(session.Root)) ?? string.Empty,
                layers.Out is null ? string.Empty : layers.GameFolder(session.Root),
                layers.Motions is null ? [] : layers.MotionFiles(session.Root));
        }

        if (StoryLink.StoryOf(session.Root) is { } story)
        {
            return (story, string.Empty, []);
        }

        return Directory.Exists(Path.Combine(session.Root, "exported", "yarn")) ? (session.Root, string.Empty, []) : (string.Empty, string.Empty, []);
    }

    private static IReadOnlyList<string> MotionLines(string? text)
        => (text ?? string.Empty).Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).ToList();

    private static Control PathRow(TextBox box, Func<Task> pick, string label = "찾기…")
    {
        Button button = new() { Content = label, VerticalAlignment = VerticalAlignment.Top };
        button.Click += async (_, _) => await pick();
        DockPanel row = new() { LastChildFill = true };
        DockPanel.SetDock(button, Dock.Right);
        button.Margin = new Thickness(6, 0, 0, 0);
        row.Children.Add(button);
        row.Children.Add(box);
        return row;
    }

    private async Task PickLinkFolderAsync(TextBox box, string title)
    {
        if (_linkWindow is null)
        {
            return;
        }

        IReadOnlyList<IStorageFolder> picked = await _linkWindow.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });

        if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } path)
        {
            box.Text = path;
        }
    }

    private async Task PickLinkMotionsAsync()
    {
        if (_linkWindow is null || _linkMotions is null)
        {
            return;
        }

        IReadOnlyList<IStorageFile> picked = await _linkWindow.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "유니티가 읽는 모션 파일(*.motions.json · motions.json)을 고른다",
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType("모션 파일") { Patterns = ["*.json"] }],
        });

        List<string> lines = [.. MotionLines(_linkMotions.Text)];
        lines.AddRange(picked.Select(file => file.TryGetLocalPath()).OfType<string>().Where(path => !lines.Contains(path)));
        _linkMotions.Text = string.Join("\n", lines);
    }
}
