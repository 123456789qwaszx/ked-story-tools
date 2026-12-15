using St.Authoring.Composing;

namespace St.App.Tests;

/// <summary>
/// 켤 때 받은 경로(2026-12-11 — docs/PLAN.md §2.13) — 런처가 이야기를 골라 이 툴을 연다. 받은 것이 연 채로 뜬다.
/// 대본은 지어낸 것이다.
/// </summary>
public class StartPathTests
{
    [Fact]
    public void 에셋에서_받은_줄로_이동한다()
    {
        HeadlessUi.Run(() =>
        {
            string story = MakeStory(true);
            string[] args = [story, "--line", "ln_a2"];
            string settings = Path.Combine(Path.GetDirectoryName(story)!, "settings.json");
            var window = new MainWindow(settings, App.StartPath(args), App.StartLine(args));
            window.Show();
            try { Assert.Equal("ln_a2", window.SelectedLine?.Id); }
            finally { window.Close(); }
            var missing = new MainWindow(settings, story, "gone");
            missing.Show();
            try { Assert.Contains("gone", missing.StatusLine); }
            finally { missing.Close(); }
        });
    }

    [Fact]
    public void 그림_파일과_프로젝트_경로를_각각_전달한다()
    {
        string path = Path.Combine(Path.GetTempPath(), "공백 포함");
        string image = Path.Combine(path, "assets", "portraits", "mina", "a", "01.png");
        var info = AssetLink.StartInfo("KedStoryAssets.exe", path, image);
        Assert.False(info.UseShellExecute);
        Assert.Equal(new[] { path, "--asset", image }, info.ArgumentList);
    }

    private const string Scene = "ch01_s01.yarn";

    private const string Dialogue = "// 장면: 작업실 (s01)\n\n// 에피소드: 첫 출근\ntitle: ch01_s01_ep01\n---\n" +
        "가람: 오늘부터 여기서 일하게 됐어요. #line:ln_a1\n" +
        "가람: 잘 부탁드립니다. #line:ln_a2\n" +
        "===\n";

    /// <summary>프로젝트 안의 이야기 하나 — 대사 층만 있다. 이야기 폴더를 돌려준다.</summary>
    private static string MakeStory(bool withStaging)
    {
        string root = Directory.CreateTempSubdirectory("st-start-ui-").FullName;
        File.WriteAllText(Path.Combine(root, ProjectFolder.FileName), "{ \"format\": \"ked-project/1\", \"name\": \"시험\" }\n");

        string story = Path.Combine(root, "stories", "eunseol");
        string dialogue = Path.Combine(story, "exported", "yarn");
        Directory.CreateDirectory(dialogue);
        File.WriteAllText(Path.Combine(dialogue, Scene), Dialogue);

        if (withStaging)
        {
            Directory.CreateDirectory(StoryLink.StagingOf(story));
        }

        return story;
    }

    private static MainWindow NewWindow(string? startPath, string? lastPath = null)
    {
        string settingsPath = Path.Combine(Directory.CreateTempSubdirectory("st-start-ui-set-").FullName, "settings.json");

        if (lastPath is not null)
        {
            // 마지막에 연 것을 남겨 둔다 — 여는 순간 설정에 적힌다.
            MainWindow before = new(settingsPath);
            before.OpenPath(lastPath);
        }

        MainWindow window = new(settingsPath, startPath);
        window.Show();
        return window;
    }

    [Fact]
    public void 명령줄의_이름_없는_첫_인자가_열_것이다()
    {
        Assert.Null(App.StartPath(null));
        Assert.Null(App.StartPath([]));
        Assert.Null(App.StartPath(["", "  "]));
        Assert.Equal(@"C:\작품\stories\eunseol", App.StartPath([@"C:\작품\stories\eunseol"]));
        Assert.Equal("이야기", App.StartPath(["--어떤-옵션", "이야기", "둘째"]));
    }

    [Fact]
    public void 이야기_폴더를_받으면_그_연출_층을_연_채_뜬다()
    {
        HeadlessUi.Run(() =>
        {
            string story = MakeStory(withStaging: true);
            MainWindow window = NewWindow(story);

            try
            {
                string staging = StoryLink.StagingOf(story);

                // 연출 층으로 열렸다 — 열면서 대사 층과 합쳐 프로젝트의 game/에 썼다.
                Assert.StartsWith(staging, window.PathLine);
                Assert.EndsWith("game/story/eunseol", window.PathLine);
                Assert.Equal(Dialogue, File.ReadAllText(Path.Combine(staging, Scene)));
                Assert.Equal(Dialogue, File.ReadAllText(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(story)!)!, "game", "story", "eunseol", Scene)));
                Assert.True(window.TodoShown);
                Assert.Null(window.LinkForm);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void 연출_층_폴더나_대본_파일을_받으면_그대로_연다()
    {
        HeadlessUi.Run(() =>
        {
            string story = MakeStory(withStaging: true);
            MainWindow layer = NewWindow(StoryLink.StagingOf(story));
            MainWindow file = NewWindow(Path.Combine(story, "exported", "yarn", Scene));

            try
            {
                Assert.StartsWith(StoryLink.StagingOf(story), layer.PathLine);
                Assert.True(layer.TodoShown);

                Assert.Contains(Path.Combine("exported", "yarn"), file.PathLine);
                Assert.False(file.TodoShown);
            }
            finally
            {
                layer.Close();
                file.Close();
            }
        });
    }

    [Fact]
    public void 연출_층이_없는_이야기를_받으면_이야기_잇기를_그_폴더로_채워_띄운다()
    {
        HeadlessUi.Run(() =>
        {
            string story = MakeStory(withStaging: false);
            MainWindow window = NewWindow(story);

            try
            {
                // 세우지 않았다 — 사람이 「잇고 열기」를 눌러야 선다.
                Assert.False(Directory.Exists(StoryLink.StagingOf(story)));
                Assert.Equal(string.Empty, window.PathLine);
                Assert.Contains("연출 층이 아직 없다", window.StatusLine);
                Assert.Equal(story, window.LinkForm!.Value.Story);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void 없는_경로를_받으면_알리고_빈_채로_뜬다_마지막에_연_것으로_넘어가지_않는다()
    {
        HeadlessUi.Run(() =>
        {
            string last = StoryLink.StagingOf(MakeStory(withStaging: true));
            string missing = Path.Combine(Path.GetTempPath(), "st-start-ui-없는-폴더-" + Guid.NewGuid().ToString("N"));
            MainWindow window = NewWindow(missing, lastPath: last);

            try
            {
                Assert.Equal(string.Empty, window.PathLine);
                Assert.StartsWith("열지 못했다 — 없는 경로다", window.StatusLine);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void 받은_것이_없으면_마지막에_연_것을_연다()
    {
        HeadlessUi.Run(() =>
        {
            string last = StoryLink.StagingOf(MakeStory(withStaging: true));
            MainWindow window = NewWindow(null, lastPath: last);

            try
            {
                Assert.StartsWith(last, window.PathLine);
            }
            finally
            {
                window.Close();
            }
        });
    }
}
