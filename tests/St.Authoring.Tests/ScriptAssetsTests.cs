using System.Text.Json;
using Ked.Presentation.Core;
using St.Authoring.Composing;
using St.Authoring.Reading;
using St.Cli;

namespace St.Authoring.Tests;

/// <summary>
/// 대본이 부르는 재료의 목록(docs/PLAN.md §2.14 · docs/CLI.md 「재료의 목록」 — <c>st assets</c>). Story Assets가 이 목록을 폴더와 맞대 보므로
/// 꼴(<c>st-assets/1</c>)이 두 저장소의 약속이다. 프로젝트 · 대본 · 이름은 지어낸 것이다.
/// </summary>
public class ScriptAssetsTests
{
    // 지어낸 장면 — 1행 title · 2행 --- 다음부터.
    private const string Scene =
        "title: Moon_01\n---\n" +
        "<<at in bg_spawn bg_main night_lane>>\n" +          // 3
        "<<at in slot s1>>\n" +                              // 4
        "<<at in cast s1 hana b 03>>\n" +                    // 5
        "<<at in slot s2>>\n" +                              // 6
        "<<at in cast s2 juno>>\n" +                         // 7  포즈 · 표정을 적지 않았다
        "<<at in actor hero s2>>\n" +                        // 8
        "<<at in bgm audio/Night_Theme 2s>>\n" +             // 9
        "하나: [beat=in/]첫 줄 #line:mn01_001\n\n" +         // 10
        "<<at start face s1 07>>\n" +                        // 12
        "<<at start face_swap hero 2>>\n" +                  // 13 별칭 — juno의 옷 a
        "<<at start emoji s1 sweat_drop>>\n" +               // 14
        "<<at end bg_sprite bg_main>>\n" +                   // 15 그림을 적지 않았다
        "<<at end sfx audio/door_knock>>\n" +                // 16
        "주노: 둘째 줄 #line:mn01_002\n\n" +                 // 17
        "<<at start pose s1 c>>\n" +                         // 19
        "<<at start face s9 04>>\n" +                        // 20 아무도 세우지 않은 슬롯
        "<<at start face bg_main 05>>\n" +                   // 21 배경 슬롯
        "하나: 셋째 줄 #line:mn01_003\n" +                   // 22
        "<<at in cutin_open card panel_rain>>\n" +           // 23 노드 끝 — 줄에 딸리지 않는다
        "===\n";

    private sealed class Project
    {
        public Project()
        {
            Root = Directory.CreateTempSubdirectory("st-assets-").FullName;
            File.WriteAllText(Path.Combine(Root, ProjectFolder.FileName), "{ \"format\": \"ked-project/1\", \"name\": \"지어낸 작품\" }\n");
            Write("game/story/moon/moon_01.yarn", Scene);
        }

        public string Root { get; }

        public void Write(string relative, string text) => WriteBytes(relative, System.Text.Encoding.UTF8.GetBytes(text));

        public void WriteBytes(string relative, byte[] bytes)
        {
            string path = Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
        }
    }

    private static (int Code, string Out, string Err) Run(params string[] args)
    {
        StringWriter stdout = new();
        StringWriter stderr = new();
        int code = StCli.Run(args, stdout, stderr);
        return (code, stdout.ToString(), stderr.ToString());
    }

    private static IReadOnlyList<AssetUse> Uses()
        => ScriptAssets.UsesIn(Scene, "game/story/moon/moon_01.yarn", "moon", StageCommandSpecTable.Default);

    [Fact]
    public void 이름_칸의_목록으로_가르고_적힌_이름을_그대로_낸다()
    {
        IReadOnlyList<AssetUse> uses = Uses();

        Assert.Contains(new AssetUse("background", "night_lane", "moon", "game/story/moon/moon_01.yarn", "mn01_001", "bg_spawn"), uses);
        Assert.Contains(new AssetUse("character", "hana", "moon", "game/story/moon/moon_01.yarn", "mn01_001", "cast"), uses);
        Assert.Contains(new AssetUse("character", "juno", "moon", "game/story/moon/moon_01.yarn", "mn01_001", "cast"), uses);

        // 소리는 대본에 적힌 그대로다 — 대소문자도. 받는 쪽이 맞춘다.
        Assert.Contains(uses, u => u is { Catalog: "bgm", Name: "audio/Night_Theme", Line: "mn01_001" });
        Assert.Contains(uses, u => u is { Catalog: "sfx", Name: "audio/door_knock", Line: "mn01_002", Command: "sfx" });
        Assert.Contains(uses, u => u is { Catalog: "emoji", Name: "sweat_drop", Line: "mn01_002" });

        // 목록이 붙은 이름 칸이면 모두 — 무대 · 처음 깊이 같은 것도 적혀 있으면 낸다.
        Assert.Contains(uses, u => u is { Catalog: "stage", Name: "card", Command: "cutin_open" });
    }

    [Fact]
    public void 비었거나_생략값으로_가는_칸은_내지_않는다()
    {
        IReadOnlyList<AssetUse> uses = Uses();

        // cast s2 juno — 포즈 · 표정을 적지 않았다(생략값 a · 1로 간다).
        Assert.DoesNotContain(uses, u => u.Command == "cast" && u.Character == "juno");

        // bg_sprite bg_main — 그림을 적지 않았다. bg_spawn의 무대 · 깊이도 생략값이다.
        Assert.DoesNotContain(uses, u => u.Command == "bg_sprite");
        Assert.DoesNotContain(uses, u => u.Command == "bg_spawn" && u.Catalog is "stage" or "layer");
    }

    [Fact]
    public void 표정과_포즈에는_그_슬롯의_인물과_옷을_붙인다()
    {
        IReadOnlyList<AssetUse> uses = Uses();

        // 캐스팅은 제 칸에서.
        Assert.Contains(uses, u => u is { Catalog: "pose", Name: "b", Command: "cast", Character: "hana", Pose: null });
        Assert.Contains(uses, u => u is { Catalog: "face", Name: "03", Command: "cast", Character: "hana", Pose: "b" });

        // 뒤의 표정 · 포즈는 앞에서 그 슬롯에 세운 사람에게서 — 별칭도 따라간다. 적지 않은 옷은 생략값(a).
        Assert.Contains(uses, u => u is { Catalog: "face", Name: "07", Command: "face", Character: "hana", Pose: "b" });
        Assert.Contains(uses, u => u is { Catalog: "face", Name: "2", Command: "face_swap", Character: "juno", Pose: "a" });
        Assert.Contains(uses, u => u is { Catalog: "pose", Name: "c", Command: "pose", Character: "hana", Pose: null });

        // 아무도 세우지 않은 슬롯 · 배경 슬롯은 인물을 모른다 — 이름만 낸다.
        Assert.Contains(uses, u => u is { Catalog: "face", Name: "04", Character: null, Pose: null });
        Assert.Contains(uses, u => u is { Catalog: "face", Name: "05", Character: null, Pose: null });
    }

    [Fact]
    public void 줄에_딸리지_않은_커맨드는_줄_ID가_없다()
    {
        AssetUse panel = Assert.Single(Uses(), u => u.Catalog == "cutin_panel");

        Assert.Equal("panel_rain", panel.Name);
        Assert.Null(panel.Line);
        Assert.Equal("cutin_open", panel.Command);
    }

    [Fact]
    public void 원문의_차례로_낸다()
    {
        IReadOnlyList<AssetUse> uses = Uses();

        Assert.Equal("night_lane", uses[0].Name);
        Assert.Equal("panel_rain", uses.Single(u => u.Catalog == "cutin_panel").Name);
        Assert.Equal("cutin_panel", uses[^1].Catalog);
    }

    [Fact]
    public void 프로젝트의_game_story_아래만_읽고_이야기는_첫_폴더다()
    {
        Project project = new();
        project.Write("game/story/moon/extra/side.yarn", "title: Side\n---\n<<at start bgm audio/side_theme>>\n가: 곁 #line:sd_001\n===\n");
        project.Write("game/story/loose.yarn", "title: Loose\n---\n<<at start sfx audio/loose_hit>>\n가: 밖 #line:ls_001\n===\n");

        // 연출 층 · game/ 바로 아래의 대본은 읽지 않는다 — 플레이어가 트는 이야기의 대본만이다.
        project.Write("stories/moon/staging/moon_01.yarn", "title: Moon_01\n---\n<<at start bgm audio/staging_only>>\n가: 층 #line:mn01_001\n===\n");

        AssetUses read = ScriptAssets.Read(Path.Combine(project.Root, "stories", "moon"), StageCommandSpecTable.Default)!;

        Assert.Equal(project.Root, read.Project);
        Assert.Equal(3, read.Scripts);
        Assert.Empty(read.Problems);
        Assert.Contains(read.Uses, u => u is { Name: "audio/side_theme", Story: "moon", File: "game/story/moon/extra/side.yarn" });
        Assert.Contains(read.Uses, u => u is { Name: "audio/loose_hit", Story: null, File: "game/story/loose.yarn" });
        Assert.DoesNotContain(read.Uses, u => u.Name == "audio/staging_only");
    }

    [Fact]
    public void 읽지_못한_대본은_problems에_적고_나머지는_낸다()
    {
        Project project = new();
        project.WriteBytes("game/story/moon/broken.yarn", [0x74, 0x69, 0xFF, 0xFE, 0x0A]);   // UTF-8이 아니다

        AssetUses read = ScriptAssets.Read(project.Root, StageCommandSpecTable.Default)!;

        AssetUseProblem problem = Assert.Single(read.Problems);
        Assert.Equal("game/story/moon/broken.yarn", problem.File);
        Assert.Contains("UTF-8", problem.Why);
        Assert.Contains(read.Uses, u => u.Name == "night_lane");
    }

    [Fact]
    public void 대본이_없는_프로젝트는_빈_목록이고_프로젝트_밖은_null이다()
    {
        string empty = Directory.CreateTempSubdirectory("st-assets-empty-").FullName;
        File.WriteAllText(Path.Combine(empty, ProjectFolder.FileName), "{}");

        AssetUses read = ScriptAssets.Read(empty, StageCommandSpecTable.Default)!;
        Assert.Empty(read.Uses);
        Assert.Equal(0, read.Scripts);

        Assert.Null(ScriptAssets.Read(Directory.CreateTempSubdirectory("st-assets-outside-").FullName, StageCommandSpecTable.Default));
    }

    [Fact]
    public void json은_st_assets_1의_꼴이다()
    {
        Project project = new();
        (int code, string output, _) = Run("assets", project.Root, "--json");

        Assert.Equal(0, code);
        using JsonDocument json = JsonDocument.Parse(output);
        JsonElement root = json.RootElement;

        Assert.Equal("st-assets/1", root.GetProperty("format").GetString());
        Assert.Equal(project.Root, root.GetProperty("project").GetString());
        Assert.Equal(0, root.GetProperty("problems").GetArrayLength());

        JsonElement background = root.GetProperty("uses").EnumerateArray().First();
        Assert.Equal("background", background.GetProperty("catalog").GetString());
        Assert.Equal("night_lane", background.GetProperty("name").GetString());
        Assert.Equal("moon", background.GetProperty("story").GetString());
        Assert.Equal("game/story/moon/moon_01.yarn", background.GetProperty("file").GetString());
        Assert.Equal("mn01_001", background.GetProperty("line").GetString());
        Assert.Equal("bg_spawn", background.GetProperty("command").GetString());

        // 인물 · 옷은 표정 · 포즈에만, 알 때만 적는다. 줄이 없으면 null로 적는다.
        Assert.False(background.TryGetProperty("character", out _));
        JsonElement face = root.GetProperty("uses").EnumerateArray().First(u => u.GetProperty("command").GetString() == "face");
        Assert.Equal("hana", face.GetProperty("character").GetString());
        Assert.Equal("b", face.GetProperty("pose").GetString());
        JsonElement panel = root.GetProperty("uses").EnumerateArray().First(u => u.GetProperty("catalog").GetString() == "cutin_panel");
        Assert.Equal(JsonValueKind.Null, panel.GetProperty("line").ValueKind);
    }

    [Fact]
    public void 프로젝트_밖이면_1로_끝나고_까닭을_낸다()
    {
        string outside = Directory.CreateTempSubdirectory("st-assets-outside-").FullName;

        (int code, string output, string error) = Run("assets", outside, "--json");

        Assert.Equal(1, code);
        Assert.StartsWith("거절:", error);
        using JsonDocument json = JsonDocument.Parse(output);
        Assert.Equal("st-assets/1", json.RootElement.GetProperty("format").GetString());
        Assert.False(json.RootElement.GetProperty("ok").GetBoolean());
        Assert.Contains("프로젝트 밖", json.RootElement.GetProperty("message").GetString());

        Assert.Equal(1, Run("assets", outside).Code);
        Assert.Equal(2, Run("assets").Code);
    }

    [Fact]
    public void json_없이는_사람이_읽을_표를_낸다()
    {
        Project project = new();
        (int code, string output, _) = Run("assets", project.Root);

        Assert.Equal(0, code);
        Assert.Contains("대본 1개", output);
        Assert.Contains("종류", output);
        Assert.Matches(@"background\s+night_lane\s+moon\s+mn01_001\s+bg_spawn", output);
        Assert.Matches(@"face\s+07 \(hana · b\)\s+moon\s+mn01_002\s+face", output);
    }

    [Fact]
    public void 대본을_고치지_않는다()
    {
        Project project = new();
        string path = Path.Combine(project.Root, "game", "story", "moon", "moon_01.yarn");
        DateTime before = File.GetLastWriteTimeUtc(path);

        Run("assets", project.Root, "--json");

        Assert.Equal(Scene, File.ReadAllText(path));
        Assert.Equal(before, File.GetLastWriteTimeUtc(path));
    }
}
