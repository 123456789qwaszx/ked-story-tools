using St.Authoring.Composing;
using St.Authoring.Editing;

namespace St.Authoring.Tests;

/// <summary>
/// 이야기 잇기(2026-12-09 — 런처로 받은 툴에는 명령줄이 없다) — 이야기 폴더와 게임 폴더로 연출 층 폴더와 그 짝을 짓는다. 명령줄의
/// <c>st compose --out</c>과 같은 짝이 되는가, 막는 까닭을 말하는가. 대본은 지어낸 것이다.
/// </summary>
public class StoryLinkTests
{
    private sealed class Folders
    {
        public Folders(bool dialogue = true)
        {
            Root = Directory.CreateTempSubdirectory("st-link-").FullName;
            Story = Path.Combine(Root, "stories", "eunseol");
            Game = Path.Combine(Root, "unity", "Assets", "Dialogue", "Story", "eunseol");
            Directory.CreateDirectory(Story);
            Directory.CreateDirectory(Game);

            if (dialogue)
            {
                string yarn = Path.Combine(Story, "exported", "yarn");
                Directory.CreateDirectory(yarn);
                File.WriteAllText(Path.Combine(yarn, ComposeTests.Scene), ComposeTests.Dialogue);
            }
        }

        public string Root { get; }

        public string Story { get; }

        public string Game { get; }

        public string Staging => Path.Combine(Story, StoryLink.StagingFolderName);
    }

    [Fact]
    public void 이으면_연출_층_폴더가_서고_짝은_명령줄과_같은_상대_경로다()
    {
        Folders folders = new();
        string motions = Path.Combine(folders.Root, "unity", "Assets", "Dialogue", "Story", "gestures.motions.json");
        File.WriteAllText(motions, "{}");

        Assert.Null(StoryLink.Problem(folders.Story, folders.Game, [motions]));
        ComposeSettings settings = StoryLink.Link(folders.Story, folders.Game, [motions]);

        Assert.True(Directory.Exists(folders.Staging));
        Assert.Equal(settings, ComposeSettings.Load(folders.Staging));
        Assert.Equal(ComposeSettings.DefaultDialogue, settings.Dialogue);
        Assert.Equal("../../../unity/Assets/Dialogue/Story/eunseol", settings.Out);
        Assert.Equal(new[] { "../../../unity/Assets/Dialogue/Story/gestures.motions.json" }, settings.Motions);
        Assert.Equal(Path.GetFullPath(folders.Game), settings.GameFolder(folders.Staging));
        Assert.Equal(folders.Story, StoryLink.StoryOf(folders.Staging));

        // 연 폴더가 합친다 — 연출 층이 없던 장면은 대사 층 그대로 연출 층과 게임에 선다.
        EditSession session = EditSession.Open(folders.Staging);
        Assert.Null(session.ComposeProblem);
        Assert.Equal(ComposeTests.Dialogue, File.ReadAllText(Path.Combine(folders.Game, ComposeTests.Scene)));
        Assert.Equal(ComposeTests.Dialogue, File.ReadAllText(Path.Combine(folders.Staging, ComposeTests.Scene)));
    }

    [Fact]
    public void 다시_이으면_게임_폴더와_모션_파일만_바뀌고_대사_층의_자리는_그대로다()
    {
        Folders folders = new();
        Directory.CreateDirectory(folders.Staging);
        new ComposeSettings("../exported/yarn", "../../old-game", ["../../old.motions.json"]).Save(folders.Staging);

        ComposeSettings settings = StoryLink.Link(folders.Story, folders.Game, []);

        Assert.Equal("../exported/yarn", settings.Dialogue);
        Assert.Equal("../../../unity/Assets/Dialogue/Story/eunseol", settings.Out);
        Assert.Null(settings.Motions);
    }

    [Fact]
    public void 막는_까닭을_말한다()
    {
        Folders folders = new();

        Assert.StartsWith("이야기 폴더를 고른다", StoryLink.Problem(string.Empty, folders.Game, []));
        Assert.StartsWith("게임 폴더를 고른다", StoryLink.Problem(folders.Story, string.Empty, []));
        Assert.StartsWith("게임 폴더를 고른다", StoryLink.Problem(folders.Story, Path.Combine(folders.Root, "없는 폴더"), []));

        // 이야기 폴더 안(연출 층 · 대사 층 곁)에 게임 yarn을 쓰면 층이 섞인다.
        Assert.StartsWith("게임 폴더가 이야기 폴더 안에 있다", StoryLink.Problem(folders.Story, folders.Story, []));
        Assert.StartsWith("게임 폴더가 이야기 폴더 안에 있다", StoryLink.Problem(folders.Story, Path.Combine(folders.Story, "exported"), []));

        Assert.StartsWith("모션 파일이 없다", StoryLink.Problem(folders.Story, folders.Game, [Path.Combine(folders.Root, "none.motions.json")]));

        // 대사 층이 아직 없다 — 디렉터에서 한 번 저장하기 전.
        Folders fresh = new(dialogue: false);
        Assert.StartsWith("대사 층이 없다", StoryLink.Problem(fresh.Story, fresh.Game, []));
    }

    [Fact]
    public void 연출_층이_아닌_폴더에서는_이야기_폴더를_짐작하지_않는다()
    {
        Folders folders = new();

        Assert.Null(StoryLink.StoryOf(folders.Story));
        Assert.Null(StoryLink.StoryOf(folders.Game));
    }
}
