using Ked.Presentation.Core;
using St.Authoring.Reading;

namespace St.Authoring.Tests;

public class StageHistoryTests
{
    [Fact]
    public void MotionCueStopsAtCommandAndResolvesAlias()
    {
        const string script = """
            title: Test
            ---
            <<at start slot a>>
            <<at start cast a maru b 01>>
            <<at start actor lead a>>
            <<at start mirror lead left>>
            <<at start depth lead 16>>
            첫 줄 #line:one
            <<at start face lead 02>>
            <<at start motion lead bow relative flip 1.2 0.7>>
            <<at start face lead 05>>
            둘째 줄 #line:two
            ===
            """;
        var file = YarnLineReader.ReadFile(script, "motion.yarn", StageCommandSpecTable.Default);
        var line = file.Lines[1];
        var command = line.Steps.SelectMany(s => s.Commands).Single(c => c.Name == "motion");
        var address = St.Authoring.Editing.CommandAddress.Of(line, command)!.Value;
        Assert.Equal(new MotionCue(1, "bow", "a", "maru", "b", "02", 16, true, false, true, 1.2f, 0.7f),
            StageHistory.CueAt(file, address));
    }

    private const string Script = """
        title: First
        ---
        <<at in slot a>>
        <<at in cast a maru a 04>>
        <<at in fade_in a>>
        <<at in actor lead a>>
        <<at in slot b win>>
        <<at in cast b maru b 08>>
        <<at in cutin_open win o_sparkle -17u 1u 0.94>>
        <<at in bg_spawn bg road>>
        <<at in bg_fade_in bg>>
        <<at start shot_dolly 2>>
        <<at start shot_track -0.75u 0u>>
        [beat=in/]첫 줄 #line:first
        <<at start pose lead c>>
        <<at start face_swap lead 02>>
        <<at start bg_sprite bg day>>
        <<at start shot_zoom 3>>
        둘째 줄 #line:second
        ===
        title: Next
        ---
        <<at start cutin_close win>>
        <<at start shot_reset>>
        <<at start face lead 02>>
        셋째 줄 #line:third
        <<at start shot_reset_all>>
        <<at start cast a dain>>
        넷째 줄 #line:last
        ===
        """;

    [Fact]
    public void 같은_인물의_두_슬롯과_별칭_배역_교체_화면_닫기를_구분한다()
    {
        var file = YarnLineReader.ReadFile(Script, "stage.yarn", StageCommandSpecTable.Default);
        var history = new StageHistory(file);
        var first = history.After(file.Lines[0]);
        Assert.Equal("a", first.Single(r => r.Slot == "a").Find("포즈")!.Value);
        Assert.Equal("04", first.Single(r => r.Slot == "a").Find("표정")!.Value);
        var b = first.Single(r => r.Slot == "b");
        Assert.False(b.Visible);
        Assert.Equal("b", b.Find("포즈")!.Value);
        Assert.Equal("08", b.Find("표정")!.Value);
        Assert.Equal("cutin_close", Assert.Single(history.At(file.Lines[2]).Removed).Properties.Single().Change.Name);
        var third = history.After(file.Lines[2]);
        Assert.DoesNotContain(third, r => r.Slot == "b");
        Assert.Equal("day", third.Single(r => r.Slot == "bg").Find("배경")!.Value);
        var lead = third.Single(r => r.Slot == "a");
        Assert.Equal("c", lead.Find("포즈")!.Value);
        Assert.Equal("02", lead.Find("표정")!.Value);
        Assert.Equal("pose", lead.Find("포즈")!.Change.Name);
        Assert.Same(file.Lines[1], lead.Find("표정")!.Source);
        Assert.Equal("face_swap", lead.Find("표정")!.Change.Name);
        var last = history.After(file.Lines[3]).Single(r => r.Slot == "a");
        Assert.Equal("dain", last.Target);
        Assert.Equal("a", last.Find("포즈")!.Value);
        Assert.Equal("1", last.Find("표정")!.Value);
    }

    [Fact]
    public void 삽입_화면을_닫으면_그_화면의_배경도_제거한다()
    {
        const string script = """
            title: A
            ---
            <<at start bg_spawn bg forest win>>
            <<at start insert_open win o_side_r_in>>
            첫 줄 #line:a
            <<at start insert_close win o_side_r_out>>
            둘째 줄 #line:b
            ===
            """;
        var file = YarnLineReader.ReadFile(script, "insert.yarn", StageCommandSpecTable.Default);
        var history = new StageHistory(file);
        Assert.Single(history.After(file.Lines[0]));
        Assert.Empty(history.After(file.Lines[1]));
    }

    [Fact]
    public void 렌즈_초기화는_달리와_트랙을_보존하고_전체_초기화는_기본_구도로_돌린다()
    {
        var file = YarnLineReader.ReadFile(Script, "stage.yarn", StageCommandSpecTable.Default);
        var history = new StageHistory(file);
        StageRow Shot(int i) => history.After(file.Lines[i]).Single(r => r.Target == "카메라");
        Assert.Null(Shot(0).Find("줌")!.Address);
        Assert.False(history.At(file.Lines[0]).Changed(Shot(0), Shot(0).Find("줌")!));
        Assert.Equal("3", Shot(1).Find("줌")!.Value);
        Assert.Equal("2", Shot(2).Find("달리")!.Value);
        Assert.Equal("X -0.75u  Y 0u", Shot(2).Find("트랙")!.Value);
        Assert.Equal("shot_track", Shot(2).Find("트랙")!.Change.Name);
        Assert.Equal("shot_reset", Shot(2).Find("줌")!.Change.Name);
        Assert.Equal("0", Shot(3).Find("달리")!.Value);
        Assert.Equal("X 0u  Y 0u", Shot(3).Find("트랙")!.Value);
        Assert.Equal("last/start/camera/0", Shot(3).Find("트랙")!.Address.ToString());
    }

    [Fact]
    public void 위치와_크기와_깊이는_각각_이전값과_출처를_기억한다()
    {
        const string script = """
            title: Market
            ---
            <<at start slot s stage00 12>>
            <<at start cast s dain a 02>>
            <<at start place s 3u 1u>>
            <<at start focus_scale s 0.95>>
            첫 줄 #line:a
            <<at start left s 2.7u>>
            <<at start up s 1u>>
            <<at start depth s 16>>
            <<at start face s 04>>
            둘째 줄 #line:b
            <<at start move_reset s>>
            <<at start face s 06>>
            <<at end face s 04>>
            셋째 줄 #line:c
            ===
            """;
        var file = YarnLineReader.ReadFile(script);
        var history = new StageHistory(file);
        var step = history.At(file.Lines[1]);
        var row = Assert.Single(step.After);
        Assert.Equal("12", Assert.Single(step.Before).Find("깊이")!.Value);
        Assert.Equal("16", row.Find("깊이")!.Value);
        Assert.Equal("95%", row.Find("크기")!.Value);
        Assert.Equal("X 0.3u  Y 2u", row.Find("위치")!.Value);
        Assert.Equal("place", row.Find("기본 위치")!.Change.Name);
        Assert.Equal("up", row.Find("위치")!.Change.Name);
        Assert.True(step.Changed(row, row.Find("위치")!));
        Assert.False(step.Changed(row, row.Find("크기")!));
        var reset = history.At(file.Lines[2]);
        var last = Assert.Single(reset.After);
        Assert.Equal("X 3u  Y 1u", last.Find("위치")!.Value);
        Assert.Equal("move_reset", last.Find("위치")!.Change.Name);
        Assert.False(reset.Changed(last, last.Find("표정")!));
    }
}
