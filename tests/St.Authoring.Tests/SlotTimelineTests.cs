using Ked.Presentation.Core;
using St.Authoring.Reading;

namespace St.Authoring.Tests;

/// <summary>줄마다 살아 있는 슬롯을 자리별로 — 코어의 폴드로 센다(docs/PLAN.md §2.7).</summary>
public class SlotTimelineTests
{
    // 지어낸 대본. 1행 title · 2행 --- 다음부터.
    private const string Script =
        "title: A\n---\n" +
        "<<at in bg_spawn bg room>>\n" +                            // 3
        "<<at in slot s1>>\n" +                                     // 4
        "<<at in cast s1 nazuna a 06>>\n" +                         // 5
        "<<at in fade_in s1>>\n" +                                  // 6
        "<<at in actor hero s1>>\n" +                               // 7
        "가: [beat=in/]하나 #line:t1\n\n" +                         // 8
        "<<at start slot s3 win>>\n" +                              // 10
        "<<at start cast s3 leafia a 05>>\n" +                      // 11
        "<<at start cutin_open win o_sparkle -17u 1u 0.94>>\n" +    // 12
        "나: 둘 #line:t2\n\n" +                                      // 13
        "<<at start cutin_close win>>\n" +                          // 15
        "다: 셋 #line:t3\n\n" +                                      // 16
        "<<at start slot s3 win>>\n" +                              // 18
        "<<at start bg_spawn pbg forest win>>\n" +                  // 19
        "<<at start insert_open win o_side_r_in>>\n" +              // 20
        "라: 넷 #line:t4\n\n" +                                      // 21
        "<<at start insert_close win o_side_r_out>>\n" +            // 23
        "마: 다섯 #line:t5\n===\n";                                  // 24

    private static SlotTimeline Build()
        => SlotTimeline.Build(YarnLineReader.ReadFile(Script, "a.yarn", StageCommandSpecTable.Default));

    [Fact]
    public void 본_무대가_앞에_덮는_화면은_이름_아래에_묶인다()
    {
        StageSlots slots = Build().Before(13);

        Assert.Equal(3, slots.Count);
        Assert.Equal(new[] { "stage00", "win" }, slots.Places.Select(p => p.Name).ToArray());
        Assert.Equal(new[] { true, false }, slots.Places.Select(p => p.Main).ToArray());

        // 본 무대 — 인물이 앞, 배경이 뒤. 인물은 fade_in으로 드러났고 배경은 아직 숨어 있다.
        Assert.Equal(
            new[] { new PlacedSlot("s1", "stage00", "nazuna", null, Visible: true, Line: 4), new PlacedSlot("bg", "stage00", null, "room", Visible: false, Line: 3) },
            slots.Places[0].Slots.ToArray());
        Assert.Equal("nazuna", slots.Places[0].Slots[0].Who);
        Assert.Equal("배경 room", slots.Places[0].Slots[1].Who);

        // 덮는 화면 — 세우고 cast했지만 fade_in을 빼먹었다(숨은 채다).
        Assert.Equal(new[] { new PlacedSlot("s3", "win", "leafia", null, Visible: false, Line: 10) }, slots.Places[1].Slots.ToArray());
    }

    [Fact]
    public void 그_줄_앞까지만_센다()
    {
        SlotTimeline timeline = Build();

        Assert.Same(StageSlots.Empty, timeline.Before(3));
        Assert.Equal(new[] { "bg" }, timeline.Before(4).Places.Single().Slots.Select(s => s.Key).ToArray());

        // 10행의 slot 앞에는 덮는 화면이 없고, 바로 뒤에는 아직 아무도 세우지 않은 슬롯이 있다.
        Assert.Null(timeline.Before(10).Find("s3"));
        Assert.Equal(new PlacedSlot("s3", "win", null, null, Visible: false, Line: 10), timeline.Before(11).Find("s3"));
        Assert.Null(timeline.Before(11).Find("s3")!.Who);
    }

    [Fact]
    public void 덮는_화면을_닫으면_그_안의_슬롯이_사라진다()
    {
        SlotTimeline timeline = Build();

        // 닫는 줄(15행) 앞에는 살아 있다.
        Assert.NotNull(timeline.Before(15).Find("s3"));
        Assert.Null(timeline.Before(15).Gone("s3"));

        StageSlots after = timeline.Before(16);

        Assert.Equal(new[] { "stage00" }, after.Places.Select(p => p.Name).ToArray());
        Assert.Null(after.Find("s3"));
        Assert.Equal(new GoneSlot("s3", "win", 15, "cutin_close win"), after.Gone("s3"));

        // 본 무대의 것은 그대로다 — 걷힌 적이 없다.
        Assert.NotNull(after.Find("s1"));
        Assert.Null(after.Gone("s1"));
    }

    [Fact]
    public void 다시_연_화면의_슬롯은_새로_선_것이다()
    {
        SlotTimeline timeline = Build();
        StageSlots reopened = timeline.Before(21);

        // 같은 키로 다시 세웠다 — 앞의 캐릭터는 남지 않고, 걷혔다는 말도 사라진다. 빈 슬롯이 배경보다 앞이다.
        Assert.Equal(
            new[] { new PlacedSlot("s3", "win", null, null, Visible: false, Line: 18), new PlacedSlot("pbg", "win", null, "forest", Visible: false, Line: 19) },
            reopened.Places.Single(p => !p.Main).Slots.ToArray());
        Assert.Null(reopened.Gone("s3"));

        // 인서트를 닫아도 함께 사라진다.
        StageSlots closed = timeline.Before(24);

        Assert.Equal(new[] { "stage00" }, closed.Places.Select(p => p.Name).ToArray());
        Assert.Equal(new GoneSlot("pbg", "win", 23, "insert_close win o_side_r_out"), closed.Gone("pbg"));
        Assert.Equal(23, closed.Gone("s3")!.Line);
    }

    [Fact]
    public void 별칭과_캐릭터_키도_그_슬롯을_가리킨다()
    {
        SlotTimeline timeline = Build();
        StageSlots slots = timeline.Before(13);

        Assert.Equal("s1", slots.Find("hero")!.Key);
        Assert.Equal("s1", slots.Find("nazuna")!.Key);
        Assert.Equal("s3", slots.Find(" leafia ")!.Key);

        // 별칭을 붙이기 전(7행 앞)에는 그 별칭이 아무도 가리키지 않는다.
        Assert.Null(timeline.Before(7).Find("hero"));

        Assert.Null(slots.Find("s9"));
        Assert.Null(slots.Find(" "));
    }

    [Fact]
    public void 넣을_자리는_마지막_커맨드의_다음_줄로_묻는다()
    {
        SlotTimeline timeline = Build();

        // 18행의 slot 바로 뒤에 cast를 넣는다면 — s3이 이미 서 있어야 한다.
        Assert.Null(timeline.Before(18).Find("s3"));
        Assert.Equal("win", timeline.Before(18 + 1).Find("s3")!.Place);
    }

    [Fact]
    public void 칸의_후보는_살아_있는_것을_자리_아래에_없는_것을_따로_둔다()
    {
        SlotTimeline timeline = Build();

        // 대본에 많이 쓰인 차례의 후보 — 슬롯 키와 별칭.
        string[] candidates = ["s3", "s1", "win", "hero", "bg", "pbg"];

        SlotChoices open = SlotChoices.For(timeline.Before(13), candidates);

        Assert.Equal(new[] { "본 무대", "win" }, open.Groups.Select(g => g.Title).ToArray());

        // 본 무대 — 슬롯 곁에 대본이 쓰던 별칭이 선다. 배경은 아직 숨어 있다.
        Assert.Equal(
            new[] { new SlotChoice("s1", "nazuna", true), new SlotChoice("hero", "nazuna", true), new SlotChoice("bg", "배경 room", false) },
            open.Groups[0].Slots.ToArray());
        Assert.Equal(new[] { new SlotChoice("s3", "leafia", false) }, open.Groups[1].Slots.ToArray());

        // 그 줄에 없는 것 — 아직 세우지 않은 슬롯. 슬롯이 아닌 글(화면의 이름)도 여기 남는다.
        Assert.Equal(new[] { "win", "pbg" }, open.Elsewhere.ToArray());

        // 닫힌 뒤에는 덮는 화면의 슬롯이 없는 쪽으로 간다.
        SlotChoices closed = SlotChoices.For(timeline.Before(16), candidates);

        Assert.Equal(new[] { "본 무대" }, closed.Groups.Select(g => g.Title).ToArray());
        Assert.Equal(new[] { "s3", "win", "pbg" }, closed.Elsewhere.ToArray());

        // 아무것도 서지 않은 자리 — 후보가 그대로 남는다.
        Assert.Empty(SlotChoices.For(StageSlots.Empty, candidates).Groups);
        Assert.Equal(candidates, SlotChoices.For(StageSlots.Empty, candidates).Elsewhere.ToArray());
    }

    [Fact]
    public void 화면의_글은_줄을_나눠_자리와_사라진_까닭을_말한다()
    {
        YarnFileRead file = YarnLineReader.ReadFile(Script, "a.yarn", StageCommandSpecTable.Default);
        SlotTimeline timeline = SlotTimeline.Build(file);
        string? At(int line, string slot) => SlotCast.Describe(SlotCast.Before(file, line), timeline.Before(line), slot);
        const string hidden = "\n" + SlotCast.HiddenNote;

        // 첫 줄은 슬롯과 자리, 다음 줄은 누구인지. 별칭도 그 슬롯을 말한다.
        Assert.Equal("s1 — 본 무대\nnazuna · 포즈 a · 표정 06 (5행에서 세웠다)", At(13, "s1"));
        Assert.Equal("hero(= s1) — 본 무대\nnazuna · 포즈 a · 표정 06 (5행에서 세웠다)", At(13, "hero"));

        // 숨은 것은 그 아래에 줄이 붙는다 — 배경은 bg_fade_in 전이다.
        Assert.Equal("bg — 본 무대\n배경 room (3행에서 세웠다)" + hidden, At(13, "bg"));

        // 덮는 화면 — 그 이름을 말한다. cast 전에는 빈 슬롯이다.
        Assert.Equal("s3 — 덮는 화면 win\n빈 슬롯 (10행에서 세웠다)" + hidden, At(11, "s3"));
        Assert.Equal("s3 — 덮는 화면 win\nleafia · 포즈 a · 표정 05 (11행에서 세웠다)" + hidden, At(13, "s3"));

        // 닫혀 사라졌다 — 어느 줄의 무엇이 닫았는가.
        Assert.Equal("s3 — 사라졌다\n15행의 cutin_close win에서 함께 사라졌다(덮는 화면 win에 서 있었다)\n다시 쓰려면 다시 세운다", At(16, "s3"));

        // 같은 키로 다시 섰다 — 옛 사람을 말하지 않는다.
        Assert.Equal("s3 — 덮는 화면 win\n빈 슬롯 (18행에서 세웠다)" + hidden, At(21, "s3"));

        // 폴드가 모르는 슬롯은 앞에서 센 것만으로 한 줄로 말한다.
        Assert.StartsWith("s9 — 이 앞에서 세운 캐릭터가 없다", At(13, "s9"));
        Assert.Null(At(13, " "));
    }

    [Fact]
    public void 가운데의_딱지는_누구와_덮는_화면을_앞세운다()
    {
        SlotTimeline timeline = Build();

        Assert.Equal("nazuna s1", SlotBadge.For(timeline.Before(13), "s1")!.ToString());
        Assert.Equal("nazuna hero", SlotBadge.For(timeline.Before(13), "hero")!.ToString());
        Assert.Equal("배경 room bg (숨음)", SlotBadge.For(timeline.Before(13), "bg")!.ToString());
        Assert.Equal("leafia s3 ▸win (숨음)", SlotBadge.For(timeline.Before(13), "s3")!.ToString());
        Assert.Equal("빈 슬롯 s3 ▸win (숨음)", SlotBadge.For(timeline.Before(11), "s3")!.ToString());

        // 닫혀 사라진 슬롯을 부른다 — 누구는 없고, 서 있던 화면과 사라졌다는 표시.
        SlotBadge gone = SlotBadge.For(timeline.Before(16), "s3")!;
        Assert.True(gone.Gone);
        Assert.Equal("s3 ▸win (사라짐)", gone.ToString());

        // 폴드가 모르는 슬롯 — 딱지를 짓지 않는다(지금 그대로 보인다).
        Assert.Null(SlotBadge.For(timeline.Before(13), "s9"));
        Assert.Null(SlotBadge.For(timeline.Before(13), " "));
    }

    [Fact]
    public void 데모_대본을_끝까지_접는다()
    {
        YarnFileRead file = YarnLineReader.ReadFile(Scripts.Demo, Scripts.DemoPath, StageCommandSpecTable.Default);

        StageSlots end = SlotTimeline.Build(file).Before(int.MaxValue);

        // 데모는 본 무대에 인물을 세운다 — 내장 리그 스키마로 폴드가 슬롯을 세웠다는 뜻이다.
        Assert.Contains(end.Places, p => p.Main && p.Slots.Any(s => s.Character is not null));
    }
}
