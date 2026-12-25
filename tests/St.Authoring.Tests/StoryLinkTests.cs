using St.Authoring.Composing;

namespace St.Authoring.Tests;

public class StoryLinkTests
{
    private static ComposeSettings Make()
    {
        string root = Directory.CreateTempSubdirectory("공백 작품 ").FullName;
        L08Project.Create(root, "z_depart", "a_arrive");
        var paths = ComposeSettings.FromRoot(root);
        Directory.CreateDirectory(paths.Dialogue);
        File.WriteAllText(Path.Combine(paths.Dialogue, "a.yarn"), "title: a_arrive\n---\n종점 #line:two\n===\n");
        File.WriteAllText(Path.Combine(paths.Dialogue, "z.yarn"), "title: z_depart\n---\n막차 #line:one\n===\n");
        return paths;
    }

    [Fact]
    public void PartialStagingAndLastRemoval()
    {
        var p = Make();
        Directory.CreateDirectory(p.Staging);
        ComposeOutcome Run() => ComposeFolder.Run(p.Staging, p);
        Assert.Empty(Run().Files);
        Assert.Empty(Directory.GetFiles(p.Staging));
        string source = Path.Combine(p.Staging, "z.yarn");
        File.WriteAllText(source, "title: z_depart\n---\n<<at in shot_reset_all 0fr>>\n<<at start shot_zoom 2 1.2s OutSine>>\n원문 #line:one\n===\n");
        Assert.True(Run().Result.Ok);
        Assert.Equal(File.ReadAllBytes(Path.Combine(p.Dialogue, "a.yarn")), File.ReadAllBytes(Path.Combine(p.Game, "a.yarn")));
        Assert.False(File.Exists(Path.Combine(p.Staging, "a.yarn")));
        string game = Path.Combine(p.Game, "z.yarn");
        string last = File.ReadAllText(game);
        Assert.Contains("막차", last);
        Assert.Contains("shot_zoom", last);
        File.Delete(source);
        Assert.False(Run().Result.Ok);
        Assert.Equal(last, File.ReadAllText(game));
    }

    [Fact]
    public void LateConflictAndFailedRecordReplacementPreserveEarlierScene()
    {
        var p = Make();
        p.BeginStaging();
        ComposeOutcome Run() => ComposeFolder.Run(p.Staging, p);
        Assert.True(Run().Result.Ok);
        string first = Path.Combine(p.Game, "a.yarn");
        string original = File.ReadAllText(first);
        File.WriteAllText(Path.Combine(p.Dialogue, "a.yarn"), original.Replace("종점", "변경"));
        string last = Path.Combine(p.Game, "z.yarn");
        string old = File.ReadAllText(last);
        File.AppendAllText(last, "// external");
        Assert.True(Run().Held);
        Assert.Equal(original, File.ReadAllText(first));
        File.WriteAllText(last, old);
        if (OperatingSystem.IsWindows())
        {
            using var locked = File.Open(Path.Combine(p.Staging, ComposeFolder.RecordFileName), FileMode.Open, FileAccess.Read, FileShare.Read);
            Assert.ThrowsAny<IOException>(() => Run());
            Assert.Equal(original, File.ReadAllText(first));
        }
        Assert.True(Run().Result.Ok);
        Assert.Contains("변경", File.ReadAllText(first));
    }

    [Fact]
    public void StaleRecordRemovalRequiresMatchingBytes()
    {
        var p = Make();
        p.BeginStaging();
        ComposeOutcome Run() => ComposeFolder.Run(p.Staging, p);
        Assert.True(Run().Result.Ok);
        File.Delete(Path.Combine(p.Staging, "a.yarn"));
        File.Delete(Path.Combine(p.Dialogue, "a.yarn"));
        L08Project.Script(p.Project, "z_depart");
        string stale = Path.Combine(p.Game, "a.yarn");
        string original = File.ReadAllText(stale);
        File.AppendAllText(stale, "// external");
        Assert.True(Run().Held);
        Assert.EndsWith("// external", File.ReadAllText(stale));
        File.WriteAllText(stale, original);
        Assert.True(Run().Result.Ok);
        Assert.False(File.Exists(stale));
    }

    [Fact]
    public void RejectChangedProjectOrUnsafeOwnershipBeforeWriting()
    {
        var p = Make();
        p.BeginStaging();
        string record = Path.Combine(p.Staging, ComposeFolder.RecordFileName);
        File.WriteAllText(record, "{\"files\":{\"../escape.yarn\":\"" + new string('a', 64) + "\"}}");
        Assert.Throws<InvalidDataException>(() => ComposeFolder.Run(p.Staging, p));
        File.Delete(record);
        L08Project.Create(p.Project, "z_depart", "a_arrive");
        Assert.Throws<InvalidDataException>(() => ComposeFolder.Run(p.Staging, p));
        Assert.Empty(Directory.GetFiles(p.Game, "*.yarn"));
    }
}
