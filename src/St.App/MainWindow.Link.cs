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
/// </summary>
public partial class MainWindow
{
    private Window? _linkWindow;
    private TextBox? _linkStory;
    private TextBox? _linkGame;
    private TextBox? _linkMotions;
    private TextBlock? _linkProblem;

    /// <summary>열린 「이야기 잇기」의 칸 — 이야기 폴더 · 게임 폴더 · 모션 파일(한 줄에 하나). 닫혀 있으면 null.</summary>
    internal (string Story, string Game, IReadOnlyList<string> Motions)? LinkForm
        => _linkWindow is null ? null : (_linkStory!.Text ?? string.Empty, _linkGame!.Text ?? string.Empty, MotionLines(_linkMotions!.Text));

    /// <summary>「이야기 잇기」 창에 선 막는 까닭 — 없거나 닫혀 있으면 null.</summary>
    internal string? LinkProblem => _linkProblem is { IsVisible: true } problem ? problem.Text : null;

    /// <summary>「이야기 잇기」 창을 연다 — 지금 연 폴더에서 짐작한 짝을 칸에 채운다. 이미 열려 있으면 앞으로 낸다.</summary>
    internal Window ShowLink()
    {
        if (_linkWindow is not null)
        {
            _linkWindow.Activate();
            return _linkWindow;
        }

        (string story, string game, IReadOnlyList<string> motions) = GuessLink();

        _linkStory = new TextBox { Text = story, PlaceholderText = "Story Director의 프로젝트가 든 폴더" };
        _linkGame = new TextBox { Text = game, PlaceholderText = "<유니티 프로젝트>/Assets/Dialogue/Story/<이야기>" };
        _linkMotions = new TextBox { Text = string.Join("\n", motions), AcceptsReturn = true, MinHeight = 60, PlaceholderText = "없어도 된다 — 한 줄에 하나" };
        _linkProblem = new TextBlock { FontSize = 12, Foreground = Palette.Warning, TextWrapping = TextWrapping.Wrap, IsVisible = false };

        FormGrid form = new();
        form.Add("이야기 폴더", PathRow(_linkStory, () => PickLinkFolderAsync(_linkStory, "이야기 폴더(Story Director의 프로젝트가 든 곳)를 고른다")));
        form.Add("게임 폴더", PathRow(_linkGame, () => PickLinkFolderAsync(_linkGame, "유니티 프로젝트의 Assets/Dialogue/Story 아래 이 이야기의 폴더를 고른다")));
        form.Add("모션 파일", PathRow(_linkMotions, PickLinkMotionsAsync, "더하기…"));

        Button link = new() { Content = "잇고 열기" };
        link.Click += (_, _) => LinkFromForm();
        Button close = new() { Content = "닫기" };
        close.Click += (_, _) => _linkWindow?.Close();

        _linkWindow = new Window
        {
            Title = "이야기 잇기",
            Width = 640,
            Height = 470,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(14),
                Spacing = 8,
                Children =
                {
                    FormGrid.Hint(
                        "이야기의 대사 층(Story Director가 내는 exported/yarn)과 이 툴의 연출 층(staging), 유니티의 게임 폴더를 잇는다. " +
                        "PC마다 한 번 — 이은 뒤로는 고칠 때마다 대사와 연출을 합쳐 게임 폴더에 쓴다.",
                        Brushes.White),
                    form,
                    FormGrid.Hint(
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
        _linkWindow.Closed += (_, _) => (_linkWindow, _linkStory, _linkGame, _linkMotions, _linkProblem) = (null, null, null, null, null);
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

        string? problem = LinkStory(form.Story, form.Game, form.Motions);
        _linkProblem!.Text = problem;
        _linkProblem.IsVisible = problem is not null;

        if (problem is null)
        {
            _linkWindow?.Close();
        }

        return problem is null;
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
    private (string Story, string Game, IReadOnlyList<string> Motions) GuessLink()
    {
        if (_session is not { } session)
        {
            return (string.Empty, string.Empty, []);
        }

        if (session.Layers is { } layers)
        {
            return (StoryLink.StoryOf(session.Root) ?? Path.GetDirectoryName(Path.GetFullPath(session.Root)) ?? string.Empty,
                layers.GameFolder(session.Root),
                layers.MotionFiles(session.Root));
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
