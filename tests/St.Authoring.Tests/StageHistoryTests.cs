using Ked.Presentation.Core;
using St.Authoring.Reading;

namespace St.Authoring.Tests;

public class StageHistoryTests
{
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
        Assert.Equal("포즈 a · 표정 04", first.Single(r => r.Slot == "a").Value);
        Assert.Equal("포즈 b · 표정 08 · 숨김", first.Single(r => r.Slot == "b").Value);
        var third = history.After(file.Lines[2]);
        Assert.DoesNotContain(third, r => r.Slot == "b");
        Assert.Equal("day", third.Single(r => r.Slot == "bg").Value);
        var lead = third.Single(r => r.Slot == "a");
        Assert.Equal("포즈 c · 표정 02", lead.Value);
        Assert.Same(file.Lines[1], lead.Source);
        Assert.Equal("face_swap", lead.Change.Name);
        var last = history.After(file.Lines[3]).Single(r => r.Slot == "a");
        Assert.Equal("dain", last.Target);
        Assert.Equal("포즈 a · 표정 1", last.Value);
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
        Assert.Contains("줌 3", Shot(1).Value);
        Assert.Equal("달리 2 · 트랙 X -0.75u Y 0u", Shot(2).Value);
        Assert.Equal("기본 구도", Shot(3).Value);
        Assert.Equal("last/start/camera/0", Shot(3).Address.ToString());
    }
}
