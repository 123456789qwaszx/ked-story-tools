using System.Text;
using System.Text.Json;
using Ked.Presentation.Core;
using St.Authoring.Editing;
using St.Cli;

namespace St.Authoring.Tests;

public class LegacyNotationTests
{
    private static string Script(string command) => $"title: Test\n---\n<<at start {command}>>\n대사 #line:t1\n===\n";

    [Theory]
    [InlineData("slot s1 stage00 front", "slot s1 stage00 16")]
    [InlineData("bg_spawn b park stage01 far", "bg_spawn b park stage01 0")]
    [InlineData("depth s1 back 3fr Linear", "depth s1 10 3fr Linear")]
    [InlineData("size s1 mid", "depth s1 14")]
    [InlineData("size s1 22 38fr", "depth s1 22 38fr")]
    [InlineData("size s1 close keep_y 3fr Linear", "depth s1 20 3fr Linear", true)]
    [InlineData("size s1 x1.04 0s", "focus_scale s1 1.04 0s", true)]
    [InlineData("size_reset s1 0.3 Linear", "depth s1 14 0.3s Linear")]
    [InlineData("size_reset s1", "depth s1 14 0s")]
    [InlineData("stage_dim all 0.3 1s Linear stage01", "stage_dim 0.3 1s Linear stage01")]
    [InlineData("stage_dim front 0.5", null, true)]
    [InlineData("stage_dim far 0.3", null, true)]
    [InlineData("size s1 x0", null, true)]
    public void 옛_표기를_옮기고_다시_읽는다(string old, string? next, bool review = false)
    {
        StagingEditor editor = new(Script(old));
        var items = LegacyNotation.Scan(editor.Read());
        var item = Assert.Single(items);
        Assert.Equal(next, item.After);
        Assert.Equal(review, item.Review != null);
        var edits = LegacyNotation.Edits(items);
        if (next == null)
        {
            Assert.Empty(edits);
            return;
        }
        var result = editor.Apply(edits);
        Assert.True(result.Ok, result.Error);
        Assert.Equal(Script(next), editor.Text);
        Assert.Empty(LegacyNotation.Scan(editor.Read()));
    }

    [Theory]
    [InlineData("slot", "s stage00 mid")]
    [InlineData("bg_spawn", "b park stage00 far")]
    [InlineData("depth", "s front")]
    [InlineData("depth", "s NaN")]
    public void 새_명령에는_숫자가_아닌_깊이를_적지_않는다(string name, string tokens)
    {
        Assert.False(LineEditor.Apply(Scripts.Sample, new AddCommand("t1", "start", name, tokens.Split(' '))).Ok);
    }

    [Fact]
    public void 무대_암전은_세기로_시작한다()
    {
        Assert.False(LineEditor.Apply(Scripts.Sample, new AddCommand("t1", "start", "stage_dim", ["all", "0.3"])).Ok);
        Assert.True(LineEditor.Apply(Scripts.Sample, new AddCommand("t1", "start", "stage_dim", ["0.3", "1s"])).Ok);
    }

    [Fact]
    public void 검사_뒤_바뀐_대상과_깨진_시간을_덮지_않는다()
    {
        StagingEditor editor = new(Script("size s1 mid"));
        var edits = LegacyNotation.Edits(LegacyNotation.Scan(editor.Read()));
        Assert.False(LineEditor.ApplyAll(Script("size s2 mid"), edits).Ok);
        StagingEditor broken = new(Script("size s1 mid>>\n<<at start size s2 14 invalid"));
        Assert.False(broken.Apply(LegacyNotation.Edits(LegacyNotation.Scan(broken.Read()))).Ok);
        Assert.False(broken.CanUndo);
    }

    [Fact]
    public void 미리보기와_실행의_목록이_같고_나머지_바이트와_검토할_층은_남는다()
    {
        string root = Directory.CreateTempSubdirectory("st-upgrade-").FullName;
        string path = Path.Combine(root, "a.yarn");
        string old = Script("pause 5fr>>\n    <<at start size s1 22>> // card:E01 fold\n<<at start depth s1 mid>> // 주석\n<<at start stage_dim far 0.4")
            .Replace("\n", "\r\n");
        byte[] Bytes(string s) => [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(s)];
        File.WriteAllBytes(path, Bytes(old));
        JsonElement Run(params string[] args)
        {
            StringWriter output = new(), error = new();
            Assert.Equal(0, StCli.Run(["upgrade", root, "--json", .. args], output, error));
            Assert.Empty(error.ToString());
            return JsonSerializer.Deserialize<JsonElement>(output.ToString());
        }

        JsonElement preview = Run("--dry-run");
        Assert.Empty(preview.GetProperty("written").EnumerateArray());
        Assert.Equal(Bytes(old), File.ReadAllBytes(path));
        JsonElement actual = Run();
        Assert.Equal(preview.GetProperty("items").GetRawText(), actual.GetProperty("items").GetRawText());
        Assert.Equal(3, actual.GetProperty("items").GetArrayLength());
        Assert.Equal("t1", actual.GetProperty("items")[0].GetProperty("line").GetString());
        Assert.Equal("start", actual.GetProperty("items")[0].GetProperty("anchor").GetString());
        Assert.Equal(Bytes(old.Replace("size s1 22", "depth s1 22").Replace("depth s1 mid", "depth s1 14")), File.ReadAllBytes(path));
        Assert.Empty(Run().GetProperty("written").EnumerateArray());
    }
}
