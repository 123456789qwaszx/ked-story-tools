using Ked.Presentation.Core;
using St.Authoring.Composing;
using St.Authoring.Reading;
using St.Authoring.Scripts;
using St.Cli;

namespace St.Authoring.Tests;

public sealed class PlaybackTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("L08 분기 ").FullName;
    private readonly ComposeSettings _paths;

    public PlaybackTests()
    {
        L08Project.Create(_root, "intro");
        _paths = ComposeSettings.FromRoot(_root);
        Directory.CreateDirectory(_paths.Dialogue);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static string Node(string title, string flow = "", string? line = null) =>
        $"title: {title}\n---\n{flow}\n대사 #line:{line ?? title}\n===\n";

    private ComposeOutcome Compose() => ComposeFolder.Run(_paths.Staging, _paths);

    [Fact]
    public void EntryCanReachNestedSharedAndCyclicBranchesAcrossFiles()
    {
        var intro = Node("intro", "  <<detour left>> // <<jump missing>>\n<<detour right>>");
        var branches = Node("left", "<<jump shared>>") + Node("right", "<<detour shared>>") +
            Node("shared", "<<jump left>>\n<<at start bgm audio/night>>");
        File.WriteAllText(Path.Combine(_paths.Dialogue, "a.yarn"), branches);
        File.WriteAllText(Path.Combine(_paths.Dialogue, "z.yarn"), intro);
        Directory.CreateDirectory(_paths.Staging);
        File.WriteAllText(Path.Combine(_paths.Staging, "z.yarn"), intro);
        var outcome = Compose();
        Assert.True(outcome.Result.Ok);
        Assert.Equal(4, outcome.Lines);
        Assert.Equal(branches, File.ReadAllText(Path.Combine(_paths.Game, "a.yarn")));
        var assets = ScriptAssets.Read(_root, StageCommandSpecTable.Default);
        Assert.Contains(assets.Uses, a => a.Name == "audio/night" && a.Line == "shared");
    }

    [Theory]
    [InlineData("jump", "missing")]
    [InlineData("detour", "missing")]
    [InlineData("detour", "Intro")]
    [InlineData("jump", "")]
    [InlineData("detour", "intro extra")]
    public void InvalidFlowRejectsCompositionAndUsage(string command, string target)
    {
        string text = Node("intro", $"<<{command} {target}>>");
        File.WriteAllText(Path.Combine(_paths.Dialogue, "one.yarn"), text);
        Directory.CreateDirectory(_paths.Staging);
        File.WriteAllText(Path.Combine(_paths.Staging, "one.yarn"), Node("intro"));
        Assert.Contains(command, Assert.Throws<InvalidDataException>(() => Compose()).Message);
        Assert.False(File.Exists(Path.Combine(_paths.Staging, ComposeFolder.RecordFileName)));
        File.WriteAllText(Path.Combine(_paths.Game, "one.yarn"), text);
        Assert.Contains(command, Assert.Throws<InvalidDataException>(() =>
            ScriptAssets.Read(_root, StageCommandSpecTable.Default)).Message);
    }

    [Fact]
    public void InvalidStagingReferenceCannotDisappearDuringMerge()
    {
        File.WriteAllText(Path.Combine(_paths.Dialogue, "one.yarn"), Node("intro"));
        _paths.BeginStaging();
        Assert.True(Compose().Result.Ok);
        string record = Path.Combine(_paths.Staging, ComposeFolder.RecordFileName);
        var bytes = File.ReadAllBytes(record);
        File.WriteAllText(Path.Combine(_paths.Staging, "one.yarn"), Node("intro", "<<detour missing>>"));
        Assert.Contains("missing", Assert.Throws<InvalidDataException>(() => Compose()).Message);
        Assert.Equal(bytes, File.ReadAllBytes(record));
        Assert.Equal(Node("intro"), File.ReadAllText(Path.Combine(_paths.Game, "one.yarn")));
    }

    [Fact]
    public void RejectMissingEntryDuplicateTitleDuplicateLineAndDisconnectedCycle()
    {
        Dictionary<string, string> scripts = new() { ["a.yarn"] = Node("other") };
        string Error() => Assert.Throws<InvalidDataException>(() => Playback.Validate(_root, scripts)).Message;
        Assert.Contains("DialogueEntryId", Error());
        scripts["a.yarn"] = Node("intro");
        scripts["b.yarn"] = Node("intro", line: "unique");
        Assert.Contains("중복 Yarn", Error());
        scripts["b.yarn"] = Node("other", line: "intro");
        Assert.Contains("중복 줄", Error());
        scripts["b.yarn"] = Node("left", "<<jump right>>") + Node("right", "<<detour left>>");
        Assert.Contains("도달", Error());
    }

    [Fact]
    public void RetiredOnlyUsesDirectorUntilActiveSourcesExistAndNeverPublishesArchives()
    {
        string active = Path.Combine(_paths.Dialogue, "one.yarn");
        File.WriteAllText(active, Node("intro"));
        File.WriteAllText(Path.Combine(_paths.Dialogue, "old.retired.yarn"), "archived");
        Assert.Equal(0, Compose().Scenes);
        Assert.False(Directory.Exists(_paths.Staging));
        Directory.CreateDirectory(_paths.Staging);
        string archive = Path.Combine(_paths.Staging, "one.retired.yarn");
        File.WriteAllText(archive, "unparseable archive");
        Assert.Empty(_paths.Sources());
        Assert.Equal(0, StCli.Run(["compose", _paths.Staging], TextWriter.Null, TextWriter.Null));
        Assert.False(File.Exists(Path.Combine(_paths.Staging, ComposeFolder.RecordFileName)));
        Assert.Empty(Directory.GetFiles(_paths.Game, "*.yarn"));
        _paths.BeginStaging();
        Assert.False(File.Exists(Path.Combine(_paths.Staging, "old.retired.yarn")));
        Assert.True(Compose().Result.Ok);
        Assert.Single(Directory.GetFiles(_paths.Game, "*.yarn"));
        Assert.Equal("unparseable archive", File.ReadAllText(archive));
        File.Delete(Path.Combine(_paths.Staging, "one.yarn"));
        Assert.Contains("Director", Assert.Single(Compose().Result.Errors));
        File.AppendAllText(Path.Combine(_paths.Game, "one.yarn"), "// external");
        Assert.True(Compose().Held);
        Assert.EndsWith("// external", File.ReadAllText(Path.Combine(_paths.Game, "one.yarn")));
    }

    [Fact]
    public void EmptyRecordHasNoOwnerAndMisplacedArchiveBlocksPublication()
    {
        Directory.CreateDirectory(_paths.Staging);
        string record = Path.Combine(_paths.Staging, ComposeFolder.RecordFileName);
        File.WriteAllText(record, """{"files":{}}""");
        Assert.False(_paths.HasComposedOutputs());
        Assert.Equal(0, Compose().Scenes);
        File.WriteAllText(Path.Combine(_paths.Dialogue, "one.yarn"), Node("intro"));
        _paths.BeginStaging();
        Assert.True(Compose().Result.Ok);
        Assert.True(_paths.HasComposedOutputs());
        string archive = Path.Combine(_paths.Game, "wrong.retired.yarn");
        File.WriteAllText(archive, Node("intro"));
        Assert.Contains("wrong.retired.yarn", Assert.Throws<InvalidDataException>(() => Compose()).Message);
        Assert.Equal(1, StCli.Run(["assets", _root, "--json"], TextWriter.Null, TextWriter.Null));
        Assert.Equal(Node("intro"), File.ReadAllText(archive));
    }

    [Fact]
    public void EpisodeIdentityAndYarnEntryAreIndependent()
    {
        string path = Path.Combine(_paths.Game, "ch01.progression.json");
        File.WriteAllText(path, """
            {"ChapterId":"ch01","StartEpisodeId":"episode",
             "Nodes":[{"EpisodeId":"episode","DialogueEntryId":"intro","NextOptions":[]}]}
            """);
        var scripts = new Dictionary<string, string> { ["a.yarn"] = Node("intro", "<<detour branch>>") + Node("branch") };
        Playback.Validate(_root, scripts);
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"NextOptions\":[]", "\"NextOptions\":[{\"TargetEpisodeId\":\"branch\"}]"));
        Assert.Contains("branch", Assert.Throws<InvalidDataException>(() => Playback.Validate(_root, scripts)).Message);
    }

    [Fact]
    public void ProjectNeverDiscoversOtherScriptTrees()
    {
        var old = Directory.CreateDirectory(Path.Combine(_root, "stories", "old", "staging")).FullName;
        File.WriteAllText(Path.Combine(old, "legacy.yarn"), Node("legacy"));
        Assert.Throws<InvalidDataException>(() => ScriptSet.Open(old));
        Assert.Throws<InvalidDataException>(() => ScriptSet.Open(_root));
        Directory.CreateDirectory(_paths.Staging);
        var nested = Directory.CreateDirectory(Path.Combine(_paths.Staging, "extra")).FullName;
        File.WriteAllText(Path.Combine(nested, "legacy.yarn"), Node("legacy"));
        Assert.Empty(ScriptSet.Open(_paths.Staging).Paths);
        Assert.Equal(0, Compose().Scenes);
        Assert.Equal(2, StCli.Run(["compose", _paths.Staging, "--story", "old"], TextWriter.Null, TextWriter.Null));
        Assert.Equal(1, StCli.Run(["play", old], TextWriter.Null, TextWriter.Null));
    }
}
