using St.Authoring.Composing;

namespace St.App.Tests;

/// <summary>
/// 이야기 잇기(2026-12-09 — 런처로 받은 툴에는 명령줄이 없다) — 화면에서 이야기 폴더와 게임 폴더를 골라 연출 층과 그 짝을 짓고, 열면서 합쳐 게임에 쓴다.
/// 대본은 지어낸 것이다.
/// </summary>
public class LinkTests
{
    private const string Scene = "ch01_s01.yarn";

    private const string Dialogue = "// 장면: 작업실 (s01)\n\n// 에피소드: 첫 출근\ntitle: ch01_s01_ep01\n---\n" +
        "가람: 오늘부터 여기서 일하게 됐어요. #line:ln_a1\n" +
        "가람: 잘 부탁드립니다. #line:ln_a2\n" +
        "===\n";

    private sealed record Folders(string Story, string Game);

    private static Folders MakeFolders()
    {
        string root = Directory.CreateTempSubdirectory("st-link-ui-").FullName;
        Folders folders = new(Path.Combine(root, "stories", "eunseol"), Path.Combine(root, "unity", "Assets", "Dialogue", "Story", "eunseol"));
        string dialogue = Path.Combine(folders.Story, "exported", "yarn");
        Directory.CreateDirectory(dialogue);
        Directory.CreateDirectory(folders.Game);
        File.WriteAllText(Path.Combine(dialogue, Scene), Dialogue);
        return folders;
    }

    private static MainWindow NewWindow()
    {
        MainWindow window = new(Path.Combine(Directory.CreateTempSubdirectory("st-link-ui-set-").FullName, "settings.json"));
        window.Show();
        return window;
    }

    [Fact]
    public void 이야기_폴더와_게임_폴더를_이으면_연출_층이_서고_합쳐_게임에_쓴다()
    {
        HeadlessUi.Run(() =>
        {
            Folders folders = MakeFolders();
            MainWindow window = NewWindow();

            Assert.Null(window.LinkStory(folders.Story, folders.Game, []));

            string staging = StoryLink.StagingOf(folders.Story);
            Assert.True(File.Exists(Path.Combine(staging, ComposeSettings.FileName)));
            Assert.Equal(Dialogue, File.ReadAllText(Path.Combine(folders.Game, Scene)));
            Assert.Equal(Dialogue, File.ReadAllText(Path.Combine(staging, Scene)));

            // 연출 층으로 열렸다 — 할 일이 서고, 두 줄 모두 연출이 없다.
            Assert.True(window.TodoShown);
            Assert.Equal(2, window.TodoCounts[MainWindow.Todo.NoStaging]);
            Assert.StartsWith("이었다 — 대사 층과 합쳤다", window.StatusLine);

            // 연출 층을 열어 둔 채 부르면 지금의 짝이 칸에 서 있다.
            Avalonia.Controls.Window link = window.ShowLink();
            (string story, string game, IReadOnlyList<string> motions) = window.LinkForm!.Value;
            Assert.Equal(folders.Story, story);
            Assert.Equal(Path.GetFullPath(folders.Game), game);
            Assert.Empty(motions);
            RenderShots.Save(link, "link");

            // 프로젝트 밖이다 — 안내는 잇는 이야기를 하고, 경로 글에는 쓰는 곳이 붙지 않는다.
            Assert.StartsWith("이야기의 대사 층", window.LinkHint);
            Assert.DoesNotContain("→", window.PathLine);
        });
    }

    private static string MakeProject(Folders folders)
    {
        string root = Path.GetDirectoryName(Path.GetDirectoryName(folders.Story))!;
        File.WriteAllText(Path.Combine(root, ProjectFolder.FileName), "{ \"format\": \"ked-project/1\", \"name\": \"지어낸 작품\" }\n");
        return root;
    }

    [Fact]
    public void 프로젝트_안의_이야기는_칸을_비운_채_잇고_프로젝트의_game에_쓴다()
    {
        HeadlessUi.Run(() =>
        {
            Folders folders = MakeFolders();
            string root = MakeProject(folders);
            MainWindow window = NewWindow();

            Assert.Null(window.LinkStory(folders.Story, string.Empty, []));

            // 연출 층 폴더가 서고 열렸다 — 짝은 적지 않았고, 합친 것은 프로젝트의 game/story/<이야기>에 있다.
            string staging = StoryLink.StagingOf(folders.Story);
            Assert.False(File.Exists(Path.Combine(staging, ComposeSettings.FileName)));
            Assert.Equal(Dialogue, File.ReadAllText(Path.Combine(root, "game", "story", "eunseol", Scene)));
            Assert.True(window.TodoShown);
            Assert.EndsWith("→  game/story/eunseol", window.PathLine);

            // 프로젝트가 정한 자리는 칸에 채우지 않는다 — 안내 글과 빈칸의 흐린 글이 말한다.
            Avalonia.Controls.Window link = window.ShowLink();
            (string story, string game, IReadOnlyList<string> motions) = window.LinkForm!.Value;
            Assert.Equal(folders.Story, story);
            Assert.Equal(string.Empty, game);
            Assert.Empty(motions);
            Assert.StartsWith("프로젝트 안의 이야기다", window.LinkHint);
            Assert.Equal("비워 두면 프로젝트의 game/story/eunseol", window.LinkPlaceholders!.Value.Game);
            Assert.StartsWith("비워 두면 프로젝트의 game/에서 찾는다", window.LinkPlaceholders!.Value.Motions);
            RenderShots.Save(link, "link-project");
        });
    }

    [Fact]
    public void 이야기_폴더_칸에_선_것에_따라_안내가_바뀐다()
    {
        HeadlessUi.Run(() =>
        {
            Folders inside = MakeFolders();
            MakeProject(inside);
            Folders outside = MakeFolders();
            MainWindow window = NewWindow();

            window.ShowLink();
            Assert.StartsWith("이야기의 대사 층", window.LinkHint);

            window.TypeLinkStory(inside.Story);
            Assert.StartsWith("프로젝트 안의 이야기다", window.LinkHint);
            Assert.Equal("비워 두면 프로젝트의 game/story/eunseol", window.LinkPlaceholders!.Value.Game);

            window.TypeLinkStory(outside.Story);
            Assert.StartsWith("이야기의 대사 층", window.LinkHint);
            Assert.StartsWith("<유니티 프로젝트>", window.LinkPlaceholders!.Value.Game);

            // 프로젝트 밖의 이야기는 지금처럼 게임 폴더를 골라야 한다.
            Assert.False(window.LinkFromForm());
            Assert.StartsWith("게임 폴더를 고른다", window.LinkProblem);
        });
    }

    [Fact]
    public void 막히면_까닭을_창에_세우고_아무것도_쓰지_않는다()
    {
        HeadlessUi.Run(() =>
        {
            Folders folders = MakeFolders();
            MainWindow window = NewWindow();

            window.ShowLink();
            (string story, string game, _) = window.LinkForm!.Value;
            Assert.Equal((string.Empty, string.Empty), (story, game));
            Assert.False(window.LinkFromForm());
            Assert.StartsWith("이야기 폴더를 고른다", window.LinkProblem);
            Assert.NotNull(window.LinkForm);   // 창은 남는다

            Assert.StartsWith("게임 폴더가 이야기 폴더 안에 있다", window.LinkStory(folders.Story, Path.Combine(folders.Story, "exported"), []));
            Assert.False(Directory.Exists(StoryLink.StagingOf(folders.Story)));
        });
    }
}
