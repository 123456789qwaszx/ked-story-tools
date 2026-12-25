using System.Text.Json;
using St.Authoring.Composing;
using St.Cli;

namespace St.Authoring.Tests;

/// <summary>폴더에서 돌리는 합치기와 그 명령줄(K8 I2) — 짝의 설정 · 지문 기록 · 손으로 고친 게임 yarn. 대본은 지어낸 것이다.</summary>
public class ComposeFolderTests
{
    private const string Scene = ComposeTests.Scene;

    /// <summary>이야기 폴더 하나 — <c>exported/yarn</c>(대사 층) · <c>staging</c>(연출 층)과 그 밖의 게임 폴더.</summary>
    private sealed class Story
    {
        public Story(string? staging = ComposeTests.Staging)
        {
            Root = Directory.CreateTempSubdirectory("st-compose-").FullName;
            L08Project.Create(Root);
            Directory.CreateDirectory(Dialogue = Path.Combine(Root, "story", "exported", "yarn"));
            Directory.CreateDirectory(Staging = Path.Combine(Root, "story", "staging"));
            Directory.CreateDirectory(Game = Path.Combine(Root, "game", "script"));
            File.WriteAllText(Path.Combine(Dialogue, Scene), ComposeTests.Dialogue);

            if (staging is not null)
            {
                File.WriteAllText(Path.Combine(Staging, Scene), staging);
            }
        }

        public string Root { get; }

        public string Dialogue { get; }

        public string Staging { get; }

        public string Game { get; }

        public string GameFile => Path.Combine(Game, Scene);

        public string StagingFile => Path.Combine(Staging, Scene);

        public string RetiredFile => Path.Combine(Staging, LayerComposer.RetiredNameOf(Scene));

        public void Write(string dialogue) => File.WriteAllText(Path.Combine(Dialogue, Scene), dialogue);

        /// <summary>처음 — 게임 폴더를 주고 합친다.</summary>
        public (int Code, string Out, string Err) First() => Run("compose", Staging);

        public (int Code, string Out, string Err) Again(params string[] more) => Run(["compose", Staging, .. more]);
    }

    private static (int Code, string Out, string Err) Run(params string[] args)
    {
        StringWriter stdout = new();
        StringWriter stderr = new();
        int code = StCli.Run(args, stdout, stderr);
        return (code, stdout.ToString(), stderr.ToString());
    }

    [Fact]
    public void 옛_표기를_옮긴_뒤에만_게임에_합친다()
    {
        Story story = new(ComposeTests.Staging.Replace("fade_in s1", "size s1 mid"));
        Assert.Equal(0, story.First().Code);
        string original = File.ReadAllText(story.GameFile);
        Assert.Contains("size s1 mid", original);
        Assert.Equal(0, Run("upgrade", story.Staging, "--dry-run").Code);
        Assert.Equal(original, File.ReadAllText(story.GameFile));
        Assert.Equal(original, File.ReadAllText(story.StagingFile));
        Assert.Equal(0, Run("upgrade", story.Staging).Code);
        Assert.Equal(original.Replace("size s1 mid", "depth s1 14"), File.ReadAllText(story.GameFile));
    }

    [Fact]
    public void 게임을_밖에서_고쳤으면_연출_층도_옮기기_전에_멈춘다()
    {
        Story story = new(ComposeTests.Staging.Replace("fade_in s1", "size s1 mid"));
        Assert.Equal(0, story.First().Code);
        string original = File.ReadAllText(story.StagingFile);
        File.AppendAllText(story.GameFile, "// 외부 변경");
        Assert.Equal(1, Run("upgrade", story.Staging).Code);
        Assert.Equal(original, File.ReadAllText(story.StagingFile));
        Assert.EndsWith("// 외부 변경", File.ReadAllText(story.GameFile));
    }

    private const string Changed = "정말 잘 부탁드려요.";

    private static string Edited => ComposeTests.Dialogue.Replace("잘 부탁드립니다, 정말로요.", Changed);

    [Fact]
    public void dry_run은_무엇이_바뀔지만_보이고_아무것도_쓰지_않는다()
    {
        Story story = new();
        (int code, string output, _) = Run("compose", story.Staging, "--dry-run");

        Assert.Equal(0, code);
        Assert.Contains("dry-run", output);
        Assert.Contains("쓸 것 1", output);
        Assert.False(File.Exists(story.GameFile));
        Assert.NotNull(ComposeSettings.Load(story.Staging));
        Assert.False(File.Exists(Path.Combine(story.Staging, ComposeFolder.RecordFileName)));
    }

    [Fact]
    public void 작가가_고친_대사는_게임에_들어가고_연출_층에는_옛_글이_남는다()
    {
        Story story = new();
        Assert.Equal(0, story.First().Code);

        story.Write(Edited);
        (int code, string output, string error) = story.Again();

        Assert.True(code == 0, error);
        Assert.Contains("다시 볼 것 1", output);
        Assert.Contains("다시 볼 것  ln_a2", output);
        Assert.Contains("박자 다시 놓을 것", output);
        Assert.Contains("옛: 가람: 잘 부탁드립니다, 정말로요.", output);
        Assert.Contains("새: 가람: " + Changed, output);
        Assert.Contains($"가람: {Changed}[beat=a/] #line:ln_a2\n", File.ReadAllText(story.GameFile));
        Assert.Equal(ComposeTests.Staging, File.ReadAllText(story.StagingFile));
    }

    [Fact]
    public void MissingLineAndExternalChangesBlockAllWrites()
    {
        Story story = new();
        Assert.Equal(0, story.First().Code);
        var record = Path.Combine(story.Staging, ComposeFolder.RecordFileName);
        string original = File.ReadAllText(record);
        story.Write(Edited.Replace("ln_a2", "gone"));
        Assert.Contains("ln_a2", story.Again().Err);
        Assert.Equal(ComposeTests.Staging, File.ReadAllText(story.GameFile));
        story.Write(Edited);
        File.AppendAllText(story.GameFile, "// external");
        Assert.Equal(1, story.Again().Code);
        Assert.Equal(2, story.Again("--force").Code);
        Assert.EndsWith("// external", File.ReadAllText(story.GameFile));
        Assert.Equal(original, File.ReadAllText(record));
    }
}
