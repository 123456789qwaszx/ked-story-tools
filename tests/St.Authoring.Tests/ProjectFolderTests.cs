using St.Authoring.Composing;
using St.Authoring.Editing;
using St.Authoring.Reading;
using St.Cli;

namespace St.Authoring.Tests;

/// <summary>
/// 프로젝트 안의 연출 층(C9 — docs/PLAN.md §2.5 · 런타임 docs/PLAN_player.md §6) — 프로젝트 파일(<c>ked-project.json</c>)을 위로 올라가며 찾고,
/// 그 안의 <c>stories/&lt;이야기&gt;/staging</c>은 짝을 적지 않아도 <c>game/story/&lt;이야기&gt;</c>에 쓰며 모션은 <c>game/</c>에서 찾는다.
/// 적혀 있으면 적힌 것을 따르고, 프로젝트 밖은 지금까지와 같다. 폴더와 대본은 지어낸 것이다.
/// </summary>
public class ProjectFolderTests
{
    private const string StoryName = "moon_market";

    /// <summary>지어낸 프로젝트 하나 — 이야기 하나의 대사 층과 연출 층. <c>game/</c>은 아직 없다.</summary>
    private sealed class Project
    {
        public Project(bool projectFile = true)
        {
            Root = Directory.CreateTempSubdirectory("st-project-").FullName;

            if (projectFile)
            {
                File.WriteAllText(Path.Combine(Root, ProjectFolder.FileName), "{ \"format\": \"ked-project/1\", \"name\": \"지어낸 작품\" }\n");
            }

            Story = Path.Combine(Root, "stories", StoryName);
            Directory.CreateDirectory(Dialogue = Path.Combine(Story, "exported", "yarn"));
            Directory.CreateDirectory(Staging = Path.Combine(Story, "staging"));
            File.WriteAllText(Path.Combine(Dialogue, ComposeTests.Scene), ComposeTests.Dialogue);
            File.WriteAllText(Path.Combine(Staging, ComposeTests.Scene), ComposeTests.Staging);
        }

        public string Root { get; }

        public string Story { get; }

        public string Dialogue { get; }

        public string Staging { get; }

        public string GameRoot => Path.Combine(Root, "game");

        public string Game => Path.Combine(GameRoot, "story", StoryName);

        public string GameFile => Path.Combine(Game, ComposeTests.Scene);

        public string SettingsFile => Path.Combine(Staging, ComposeSettings.FileName);
    }

    private static (int Code, string Out, string Err) Run(params string[] args)
    {
        StringWriter stdout = new();
        StringWriter stderr = new();
        int code = StCli.Run(args, stdout, stderr);
        return (code, stdout.ToString(), stderr.ToString());
    }

    private static string Motion(string name, string seconds)
        => "{ \"schema\": \"motions/2\", \"motions\": [ { \"name\": \"" + name + "\", \"duration\": " + seconds + " } ] }";

    [Fact]
    public void 프로젝트는_연_폴더에서_위로_올라가며_찾는다()
    {
        Project project = new();

        Assert.Equal(project.Root, ProjectFolder.Find(project.Root));
        Assert.Equal(project.Root, ProjectFolder.Find(project.Staging));
        Assert.Equal(project.Root, ProjectFolder.Find(Path.Combine(project.Root, "아직", "없는", "폴더")));
        Assert.Null(ProjectFolder.Find(new Project(projectFile: false).Staging));
    }

    [Fact]
    public void 프로젝트_안의_연출_층은_stories_이야기_staging_꼴만이다()
    {
        Project project = new();
        ProjectStory? story = ProjectFolder.StoryOf(project.Staging);

        Assert.Equal(new ProjectStory(project.Root, StoryName), story);
        Assert.Equal(project.Game, story!.GameFolder);
        Assert.Equal("game/story/moon_market", story.GameLabel);

        Assert.Null(ProjectFolder.StoryOf(project.Story));
        Assert.Null(ProjectFolder.StoryOf(Path.Combine(project.Root, "staging")));
        Assert.Null(ProjectFolder.StoryOf(Path.Combine(project.Staging, "deeper")));
        Assert.Null(ProjectFolder.StoryOf(new Project(projectFile: false).Staging));
    }

    [Fact]
    public void 짝을_적지_않아도_연출_층이고_프로젝트의_게임_폴더에_쓴다()
    {
        Project project = new();
        ComposeSettings? settings = ComposeSettings.Load(project.Staging);

        Assert.Equal(new ComposeSettings(ComposeSettings.DefaultDialogue, null), settings);
        Assert.Equal(project.Game, settings!.GameFolder(project.Staging));
        Assert.Equal("game/story/moon_market", settings.ProjectGame(project.Staging));

        // 열면 합친다 — 게임 폴더는 없으면 만든다. 스스로 정한 자리는 적지 않는다.
        Assert.False(Directory.Exists(project.Game));
        EditSession session = EditSession.Open(project.Staging);

        Assert.NotNull(session.Layers);
        Assert.Null(session.ComposeProblem);
        Assert.Equal(ComposeTests.Staging, File.ReadAllText(project.GameFile));
        Assert.False(File.Exists(project.SettingsFile));

        // 플레이어가 읽는 폴더에 임시 파일을 남기지 않는다 — 게임 yarn은 한 번에 바꿔 쓴다.
        Assert.Equal(new[] { project.GameFile }, Directory.GetFiles(project.Game));
    }

    [Fact]
    public void 게임_폴더가_적혀_있으면_프로젝트_안에서도_적힌_것을_따른다()
    {
        Project project = new();
        string elsewhere = Path.Combine(project.Root, "unity", "Story");
        Directory.CreateDirectory(elsewhere);
        new ComposeSettings(ComposeSettings.DefaultDialogue, "../../../unity/Story").Save(project.Staging);

        ComposeSettings settings = ComposeSettings.Load(project.Staging)!;
        Assert.Equal(elsewhere, settings.GameFolder(project.Staging));
        Assert.Null(settings.ProjectGame(project.Staging));

        Assert.Null(EditSession.Open(project.Staging).ComposeProblem);
        Assert.True(File.Exists(Path.Combine(elsewhere, ComposeTests.Scene)));
        Assert.False(Directory.Exists(project.GameRoot));
    }

    [Fact]
    public void 게임_폴더를_적지_않은_설정은_프로젝트_안에서만_받는다()
    {
        Project project = new();
        File.WriteAllText(project.SettingsFile, "{ \"dialogue\": \"../exported/yarn\", \"out\": \"\" }\n");
        Assert.Null(ComposeSettings.Load(project.Staging)!.Out);

        // 프로젝트 밖 — 파일이 없으면 연출 층이 아니고, 있는데 게임 폴더가 없으면 읽지 못한 설정이다.
        Project outside = new(projectFile: false);
        Assert.Null(ComposeSettings.Load(outside.Staging));
        Assert.Null(EditSession.Open(outside.Staging).Layers);

        File.WriteAllText(outside.SettingsFile, "{ \"dialogue\": \"../exported/yarn\" }\n");
        Assert.Contains("게임 폴더(out)가 없다", Assert.Throws<InvalidDataException>(() => ComposeSettings.Load(outside.Staging)).Message);
    }

    [Fact]
    public void 모션은_적지_않으면_프로젝트의_game에서_플레이어가_읽는_차례로_찾는다()
    {
        Project project = new();
        Directory.CreateDirectory(project.Game);
        string vocabulary = Path.Combine(project.GameRoot, "motions.json");
        string early = Path.Combine(project.GameRoot, "a.motions.json");
        string shots = Path.Combine(project.Game, "moon_market.shots.motions.json");
        File.WriteAllText(shots, Motion("nod", "0.4"));
        File.WriteAllText(early, Motion("hop", "0.3"));
        File.WriteAllText(vocabulary, Motion("nod", "1.0"));
        File.WriteAllText(Path.Combine(project.GameRoot, "emojis.json"), "{}");

        // game/motions.json이 맨 앞, 이어서 game 아래의 *.motions.json(경로 순).
        ComposeSettings settings = ComposeSettings.Load(project.Staging)!;
        Assert.Equal(new[] { vocabulary, early, shots }, settings.MotionFiles(project.Staging));

        // 타임라인이 그것을 읽는다 — 이름이 겹치면 앞의 파일의 것이다(게임이 그렇게 읽는다).
        MotionLibrary clips = MotionLibrary.Load(Path.Combine(project.Staging, ComposeTests.Scene));
        Assert.Equal(2, clips.Count);
        Assert.Equal(vocabulary, clips.Find("nod")!.Path);

        // 적혀 있으면 적힌 것만 — 그리고 스스로 정한 게임 폴더는 그 짝에 적히지 않는다.
        new ComposeSettings(ComposeSettings.DefaultDialogue, null, ["../../../game/a.motions.json"]).Save(project.Staging);
        Assert.Equal(new[] { early }, ComposeSettings.Load(project.Staging)!.MotionFiles(project.Staging));
        Assert.DoesNotContain("\"out\"", File.ReadAllText(project.SettingsFile));

        // 프로젝트 밖에서는 적지 않으면 없다.
        Project outside = new(projectFile: false);
        Assert.Empty(new ComposeSettings(ComposeSettings.DefaultDialogue, "../../game").MotionFiles(outside.Staging));
    }

    [Fact]
    public void 명령줄도_프로젝트_안에서는_짝_없이_합친다()
    {
        Project project = new();
        (int code, string output, string error) = Run("compose", project.Staging);

        Assert.True(code == 0, error);
        Assert.Contains(project.Game, output);
        Assert.Equal(ComposeTests.Staging, File.ReadAllText(project.GameFile));
        Assert.False(File.Exists(project.SettingsFile));

        // dry-run은 게임 폴더도 만들지 않는다.
        Project dry = new();
        Assert.Equal(0, Run("compose", dry.Staging, "--dry-run").Code);
        Assert.False(Directory.Exists(dry.GameRoot));

        // 프로젝트 밖에서는 지금처럼 처음에 --out을 준다.
        Project outside = new(projectFile: false);
        (int refused, _, string why) = Run("compose", outside.Staging);
        Assert.NotEqual(0, refused);
        Assert.Contains("--out", why);
    }

    [Fact]
    public void 프로젝트_안의_이야기는_게임_폴더를_비운_채_잇는다()
    {
        Project project = new();
        Directory.Delete(project.Staging, recursive: true);   // 연출 층이 아직 없는 이야기

        Assert.Equal(new ProjectStory(project.Root, StoryName), StoryLink.ProjectStoryOf(project.Story));
        Assert.Null(StoryLink.Problem(project.Story, string.Empty, []));
        ComposeSettings settings = StoryLink.Link(project.Story, string.Empty, []);

        // 연출 층 폴더만 선다 — 적을 것이 없으니 짝은 만들지 않는다.
        Assert.Null(settings.Out);
        Assert.True(Directory.Exists(project.Staging));
        Assert.False(File.Exists(project.SettingsFile));

        // 프로젝트 밖의 이야기는 지금처럼 게임 폴더를 골라야 한다.
        Project outside = new(projectFile: false);
        Assert.Null(StoryLink.ProjectStoryOf(outside.Story));
        Assert.StartsWith("게임 폴더를 고른다", StoryLink.Problem(outside.Story, string.Empty, []));
    }

    [Fact]
    public void 적어_둔_게임_폴더를_비워_이으면_짝에서_빠진다()
    {
        Project project = new();
        new ComposeSettings(ComposeSettings.DefaultDialogue, "../../../game/story/moon_market", ["../../../game/motions.json"]).Save(project.Staging);

        StoryLink.Link(project.Story, string.Empty, []);

        Assert.Equal(new ComposeSettings(ComposeSettings.DefaultDialogue, null), ComposeSettings.Load(project.Staging));
        Assert.DoesNotContain("out", File.ReadAllText(project.SettingsFile));
    }
}
