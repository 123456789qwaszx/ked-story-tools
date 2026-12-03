using Ked.Presentation.Core;
using St.Authoring.Reading;

namespace St.Authoring.Tests;

/// <summary>점검(K11 M3 — docs/PLAN.md §2.8) — 규칙 다섯과 걸리지 않아야 할 것. 덮는 화면은 컷인 · 큰 카드 · 인서트다.</summary>
public class StagingChecksTests
{
    private static StagingChecks Run(string body)
        => StagingChecks.Run(YarnLineReader.ReadFile($"title: A\n---\n{body}===\n", "a.yarn", StageCommandSpecTable.Default));

    // 새 방식으로 바르게 쓴 컷인과 인서트 — 아무것도 걸리지 않는다. 1행 title · 2행 --- 다음부터.
    private const string Clean =
        "<<at in slot s1>>\n<<at in cast s1 nazuna>>\n<<at in fade_in s1>>\n" +       // 3 ~ 5
        "가: [beat=in/]하나 #line:t1\n\n" +                                            // 6
        "<<at start slot s3 win>>\n<<at start cast s3 leafia a 05>>\n" +              // 8 · 9
        "<<at start cutin_open win o_sparkle -17u 1u 0.94>>\n<<at start fade_in s3 0fr>>\n" + // 10 · 11
        "나: 둘 #line:t2\n\n" +                                                        // 12
        "<<at start cutin_close win>>\n<<at start bg_spawn pbg forest side>>\n<<at start bg_fade_in pbg>>\n<<at start insert_open side o_side_r_in>>\n" + // 14 ~ 17
        "다: 셋 #line:t3\n\n" +                                                        // 18
        "<<at start insert_close side o_side_r_out>>\n<<at start face s1 07>>\n" +          // 20 · 21
        "라: 넷 #line:t4\n";                                                          // 22

    [Fact]
    public void 바르게_쓴_대본은_걸리지_않는다()
    {
        Assert.Empty(Run(Clean).All);
    }

    [Fact]
    public void 사라진_슬롯을_부른다()
    {
        StagingChecks checks = Run(Clean + "\n<<at start face s3 06>>\n<<at start fade_out pbg>>\n마: 다섯 #line:t5\n");   // 24 · 25 · 26

        Assert.Equal(
            new[]
            {
                new CheckFinding(24, 26, CheckRule.GoneSlot, "사라진 슬롯을 부른다 — s3: 14행의 cutin_close win에서 함께 사라졌다"),
                new CheckFinding(25, 26, CheckRule.GoneSlot, "사라진 슬롯을 부른다 — pbg: 20행의 insert_close side o_side_r_out에서 함께 사라졌다"),
            },
            checks.All.ToArray());

        // 대사 줄과 커맨드로 찾는다.
        Assert.Equal(2, checks.ForDialogue(26).Count);
        Assert.Single(checks.At(24));
        Assert.Empty(checks.ForDialogue(22));
    }

    [Fact]
    public void 세우지_않은_슬롯을_부른다_그_파일이_슬롯을_세울_때만()
    {
        Assert.Equal(
            new[] { CheckRule.UnspawnedSlot },
            Run(Clean + "\n<<at start fade_in s7>>\n마: 다섯 #line:t5\n").All.Select(f => f.Rule).ToArray());

        // 슬롯을 하나도 세우지 않는 파일 — 무대는 다른 곳에서 섰다고 본다.
        Assert.Empty(Run("<<at start face s1 07>>\n가: 하나 #line:t1\n").All);

        // 캐릭터 키와 별칭도 그 슬롯을 부른다.
        Assert.Empty(Run(Clean + "\n<<at start actor hero s1>>\n<<at start face hero 03>>\n<<at start face nazuna 04>>\n마: 다섯 #line:t5\n").All);
    }

    [Fact]
    public void 대사창_초상은_portrait가_세운_뒤로_부를_수_있다()
    {
        // portrait는 촬영소에 슬롯 portrait를 세운다(폴드 밖). portrait_close는 흐리게 할 뿐 리그는 남는다.
        Assert.Empty(Run(Clean +
            "\n<<at start portrait nazuna a 1>>\n<<at start face portrait 2>>\n마: 다섯 #line:t5\n" +
            "\n<<at start portrait_close>>\n<<at start face portrait 3>>\n바: 여섯 #line:t6\n").All);

        // 세우기 전에 부르면 걸린다.
        Assert.Equal(
            new[] { CheckRule.UnspawnedSlot },
            Run(Clean + "\n<<at start face portrait 2>>\n<<at start portrait nazuna>>\n마: 다섯 #line:t5\n").All.Select(f => f.Rule).ToArray());
    }

    [Fact]
    public void 덮는_화면을_여는데_안의_것이_숨어_있다()
    {
        // fade_in을 빼먹은 컷인 — 여는 줄에 걸린다.
        StagingChecks checks = Run(
            "<<at start slot s3 win>>\n<<at start cast s3 leafia>>\n<<at start cutin_open win o_sparkle>>\n가: 하나 #line:t1\n\n" +   // 3 ~ 6
            "<<at start cutin_close win>>\n나: 둘 #line:t2\n");

        Assert.Equal(
            new[] { new CheckFinding(5, 6, CheckRule.HiddenInOpenedScreen, "덮는 화면을 여는데 안의 것이 숨어 있다 — win: leafia(s3) · 이 줄에 fade_in(배경은 bg_fade_in)이 없다") },
            checks.All.ToArray());

        // 같은 줄의 뒤 앵커에서 드러나면 괜찮다.
        Assert.Empty(Run(
            "<<at start slot s3 win>>\n<<at start cast s3 leafia>>\n<<at start cutin_open win o_sparkle>>\n<<at in fade_in s3>>\n가: 하나 [beat=in/]둘 #line:t1\n\n" +
            "<<at start cutin_close win>>\n나: 둘 #line:t2\n").All);
    }

    [Fact]
    public void 열지_않은_화면을_닫는다()
    {
        StagingChecks checks = Run("<<at start cutin_close win>>\n<<at start insert_close side o_side_r_out>>\n가: 하나 #line:t1\n");

        Assert.Equal(new[] { CheckRule.CloseUnopened, CheckRule.CloseUnopened }, checks.All.Select(f => f.Rule).ToArray());
        Assert.Equal("열지 않은 화면을 닫는다 — win: 앞에서 cutin_open · insert_open으로 연 적이 없다", checks.All[0].Message);

        // 닫은 뒤에 또 닫아도 걸린다.
        Assert.Equal(new[] { CheckRule.CloseUnopened }, Run(Clean + "\n<<at start cutin_close win>>\n마: 다섯 #line:t5\n").All.Select(f => f.Rule).ToArray());
    }

    [Fact]
    public void 덮는_화면에_세웠는데_열지_않았다()
    {
        // 여는 줄이 없다 · 여는 줄보다 닫는 줄이 먼저다.
        StagingChecks checks = Run(
            "<<at start slot s3 win>>\n가: 하나 #line:t1\n\n" +                    // 3 · 4
            "<<at start slot s4 side>>\n<<at start insert_close side o_out>>\n나: 둘 #line:t2\n");   // 6 · 7 · 8

        Assert.Equal(
            new[]
            {
                new CheckFinding(3, 4, CheckRule.NeverOpened, "덮는 화면에 세웠는데 열지 않았다 — s3 ▸ win: 이 뒤에 그 화면을 여는 줄이 없다"),
                new CheckFinding(6, 8, CheckRule.NeverOpened, "덮는 화면에 세웠는데 열지 않았다 — s4 ▸ side: 이 뒤에 그 화면을 여는 줄이 없다"),
                new CheckFinding(7, 8, CheckRule.CloseUnopened, "열지 않은 화면을 닫는다 — side: 앞에서 cutin_open · insert_open으로 연 적이 없다"),
            },
            checks.All.ToArray());

        // 옛 대본 — stage_mask에 덮는 화면을 적어 연 것은 여는 것으로 본다.
        Assert.DoesNotContain(Run("<<at start slot s4 stage01>>\n<<at start stage_mask o_side_r_in stage01>>\n가: 하나 #line:t1\n").All, f => f.Rule == CheckRule.NeverOpened);
    }

    [Fact]
    public void 큰_카드는_컷인처럼_여닫는다()
    {
        // 런타임 2026-12-03 — bigcard_open 이름 바탕 left|right · bigcard_close 이름. 작업공간의 짝(tools/stage/staging_checks.py e3329b3)과 같은 규칙이다.
        const string Card =
            "<<at start slot s5 card>>\n<<at start cast s5 leafia a 05>>\n<<at start bigcard_open card o_card_fire right>>\n<<at start fade_in s5 0fr>>\n" +   // 3 ~ 6
            "가: 하나 #line:t1\n\n" +                                                     // 7
            "<<at start bigcard_close card>>\n나: 둘 #line:t2\n";                          // 9 · 10

        Assert.Empty(Run(Card).All);

        // ① 닫으면 안의 슬롯이 함께 사라진다.
        Assert.Equal(
            new[] { new CheckFinding(12, 13, CheckRule.GoneSlot, "사라진 슬롯을 부른다 — s5: 9행의 bigcard_close card에서 함께 사라졌다") },
            Run(Card + "\n<<at start face s5 06>>\n다: 셋 #line:t3\n").All.ToArray());

        // ③ 여는 줄에서 안의 인물이 숨어 있다.
        Assert.Equal(
            new[] { new CheckFinding(5, 6, CheckRule.HiddenInOpenedScreen, "덮는 화면을 여는데 안의 것이 숨어 있다 — card: leafia(s5) · 이 줄에 fade_in(배경은 bg_fade_in)이 없다") },
            Run("<<at start slot s5 card>>\n<<at start cast s5 leafia>>\n<<at start bigcard_open card o_card_fire left>>\n가: 하나 #line:t1\n\n" +   // 3 ~ 6
                "<<at start bigcard_close card>>\n나: 둘 #line:t2\n").All.ToArray());

        // ④ 열지 않은 큰 카드를 닫는다 — 이름을 비우면 stage01이다.
        Assert.Equal(
            new[] { "card", "stage01" },
            Run("<<at start bigcard_close card>>\n<<at start bigcard_close>>\n가: 하나 #line:t1\n").All
                .Where(f => f.Rule == CheckRule.CloseUnopened).Select(f => f.Message.Split(" — ")[1].Split(':')[0]).ToArray());

        // ⑤ 큰 카드에 세웠는데 열지 않았다.
        Assert.Equal(
            new[] { CheckRule.NeverOpened },
            Run("<<at start slot s5 card>>\n가: 하나 #line:t1\n").All.Select(f => f.Rule).ToArray());
    }

    [Fact]
    public void 데모_대본을_점검한다()
    {
        // 데모는 옛 방식이다 — 첫 cutin_close stage01에서 c1 ~ c5가 사라지고 뒤 줄이 그 슬롯을 다시 부른다. 그것이 걸린다.
        StagingChecks checks = StagingChecks.Run(YarnLineReader.ReadFile(Scripts.Demo, Scripts.DemoPath, StageCommandSpecTable.Default));

        Assert.Contains(checks.All, f => f.Rule == CheckRule.GoneSlot);
    }
}
