using Ked.Presentation.Core;

namespace St.App.Tests;

/// <summary>슬롯 칸의 후보(K10 — docs/PLAN.md §2.7) — 그 줄에 살아 있는 슬롯이 선 자리 아래에 서고, 없는 것은 접힌다.</summary>
public class SlotChoiceTests
{
    // 지어낸 대본. 1행 title · 2행 --- 다음부터. 대본에 많이 쓰인 차례는 s1 · s3 · s2다.
    private const string Script =
        "title: A\n---\n" +
        "<<at in slot s1>>\n" +                          // 3
        "<<at in cast s1 nazuna a 06>>\n" +              // 4
        "<<at in fade_in s1>>\n" +                       // 5
        "<<at in slot s2>>\n" +                          // 6
        "<<at in cast s2 kaede>>\n" +                    // 7
        "가: [beat=in/]하나 #line:t1\n\n" +              // 8
        "<<at start slot s3 win>>\n" +                   // 10
        "<<at start cast s3 leafia>>\n" +                // 11
        "<<at start cutin_open win o_sparkle>>\n" +      // 12
        "<<at start face s3 05>>\n" +                    // 13
        "나: 둘 #line:t2\n\n" +                           // 14
        "<<at start cutin_close win>>\n" +               // 16
        "<<at start face s1 07>>\n" +                    // 17
        "다: 셋 #line:t3\n===\n";                         // 18

    private static (MainWindow Window, string Path) Open(string lineId)
    {
        string dir = Directory.CreateTempSubdirectory("st-slots-").FullName;
        string path = Path.Combine(dir, "a.yarn");
        File.WriteAllText(path, Script);

        MainWindow window = new(Path.Combine(Directory.CreateTempSubdirectory("st-slots-set-").FullName, "settings.json"));
        window.Show();
        window.OpenPath(dir);
        window.SelectLine(lineId);
        return (window, path);
    }

    private static string Shown(MainWindow window)
        => string.Join(" / ", window.FieldSlotGroups("슬롯").Select(g => $"{g.Title}: {string.Join(" ", g.Keys)}"));

    [Fact]
    public void 살아_있는_슬롯이_본_무대와_덮는_화면의_이름_아래에_선다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open("t2");

            // 컷인이 열려 있는 줄의 face — 본 무대의 둘과 덮는 화면 win의 하나.
            Assert.True(window.SelectCommand("t2/start/expression/0"));
            Assert.Equal("본 무대: s1 s2 / win: s3", Shown(window));
            Assert.Equal(3, window.FieldCandidates("슬롯"));

            // 모두 살아 있다 — 접힌 것이 없다.
            Assert.False(window.ToggleFieldCandidates("슬롯"));
            RenderShots.Save(window, "k10-slots-open");
            window.Close();
        });
    }

    [Fact]
    public void 닫혀_사라진_슬롯은_접혀_있고_누르면_펴진다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open("t3");

            // 컷인을 닫은 뒤의 face — win의 s3은 이 줄에 없다.
            Assert.True(window.SelectCommand("t3/start/expression/0"));
            Assert.Equal("본 무대: s1 s2", Shown(window));
            Assert.Equal(2, window.FieldCandidates("슬롯"));
            RenderShots.Save(window, "k10-slots-folded");

            Assert.True(window.ToggleFieldCandidates("슬롯"));
            Assert.Equal("본 무대: s1 s2 / 이 줄에 없음: s3", Shown(window));
            RenderShots.Save(window, "k10-slots-unfolded");

            Assert.True(window.ToggleFieldCandidates("슬롯"));
            Assert.Equal("본 무대: s1 s2", Shown(window));
            window.Close();
        });
    }

    [Fact]
    public void 딱지를_누르면_칸에_슬롯_키가_적힌다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open("t3");

            Assert.True(window.SelectCommand("t3/start/expression/0"));

            // 보이지 않는(접힌) 딱지는 누를 수 없다.
            Assert.False(window.PickFieldSlot("슬롯", "s3"));

            Assert.True(window.PickFieldSlot("슬롯", "s2"));
            Assert.Contains("<<at start face s2 07>>\n다:", File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void 가운데의_슬롯_딱지는_누구와_덮는_화면을_앞세운다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open("t2");

            // 컷인 안의 face — 덮는 화면 win의 꼬리표가 붙고, fade_in이 없어 숨어 있다.
            Assert.Equal(new[] { "leafia s3 ▸win (숨음)" }, window.SlotBadgesOf("t2/start/expression/0").Select(b => b.ToString()).ToArray());
            RenderShots.Save(window, "k11-slot-badge");

            // 컷인을 닫은 뒤의 face s1 — 본 무대라 꼬리표가 없다.
            window.SelectLine("t3");
            Assert.Equal(new[] { "nazuna s1" }, window.SlotBadgesOf("t3/start/expression/0").Select(b => b.ToString()).ToArray());
            window.Close();
        });
    }

    [Fact]
    public void 사라진_슬롯을_부르면_가운데의_딱지가_그렇다고_말한다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open("t3");

            // 컷인을 닫은 뒤의 face를 s3으로 고친다 — s3은 함께 사라졌다.
            Assert.True(window.SelectCommand("t3/start/expression/0"));
            Assert.True(window.EditField("슬롯", "s3"));
            Assert.Contains("<<at start face s3 07>>", File.ReadAllText(path));

            Assert.Equal(new[] { "s3 ▸win (사라짐)" }, window.SlotBadgesOf("t3/start/expression/0").Select(b => b.ToString()).ToArray());
            Assert.StartsWith("s3 — 사라졌다\n16행의 cutin_close win에서 함께 사라졌다", window.FieldTip("슬롯"));
            RenderShots.Save(window, "k11-slot-gone");
            window.Close();
        });
    }

    [Fact]
    public void 새_이름을_짓는_칸은_자리별로_묶지_않는다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open("t3");

            // 세우기 종류(slot · cast)는 가운데에 뜨지 않는다 — slot의 칸이 서는 길은 slot이 든 카드를 넣을 때다.
            string catalog = Directory.CreateTempSubdirectory("st-slots-catalog-").FullName;
            File.WriteAllText(Path.Combine(catalog, "kinds.json"),
                """{ "format": "ked-catalog-kinds/1", "classes": { "컷인": "screen" }, "cards": {} }""");
            File.WriteAllText(Path.Combine(catalog, "cards.json"),
                """{ "cards": [ { "id": "C01", "name": "컷인", "class": "컷인", "intent": "끼어든다", "when": "강조할 때", "command": "// 줄 머리\n<<at start slot s9 win>>\n<<at start fade_in s1 0fr>>\n화자: 대사 …" } ] }""");

            Assert.True(window.SetCatalog(catalog));
            Assert.True(window.SelectStep("start"));
            window.ChooseAddSource(cards: true);
            window.ChooseAddKind(CommandKind.Screen);
            Assert.True(window.ChooseAdd("C01"));
            Assert.Equal(new[] { "slot", "fade_in" }, window.Pending.Select(p => p.Spec.Name).ToArray());

            // slot의 슬롯 칸은 새 이름을 짓는다 — 묶지 않는다. 같은 카드의 fade_in은 살아 있는 슬롯을 자리 아래에 보인다.
            Assert.Empty(window.PendingSlotGroups(0, "슬롯"));
            Assert.Equal("본 무대", window.PendingSlotGroups(1, "슬롯")[0].Title);
            window.Close();
        });
    }

    [Fact]
    public void 더하기의_칸은_넣을_자리에_살아_있는_것을_보인다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open("t2");

            // t2의 start에 넣는다 — 그 앵커의 마지막 커맨드 뒤다. 방금 세운 s3이 보인다.
            Assert.True(window.SelectStep("start"));
            window.ChooseAddKind(CommandKind.Expression);
            Assert.True(window.ChooseAdd("face"));

            Assert.Equal(
                new[] { "본 무대: s1 s2", "win: s3" },
                window.PendingSlotGroups(0, "슬롯").Select(g => $"{g.Title}: {string.Join(" ", g.Keys)}").ToArray());
            RenderShots.Save(window, "k10-slots-add");

            // 앞 줄(t1)의 start에 넣는다면 — 컷인은 아직 서지 않았다. win의 s3은 접혀 있다.
            window.SelectLine("t1");
            Assert.True(window.SelectStep("start"));
            window.ChooseAddKind(CommandKind.Expression);
            Assert.True(window.ChooseAdd("face"));

            Assert.Equal(
                new[] { "본 무대: s1 s2" },
                window.PendingSlotGroups(0, "슬롯").Select(g => $"{g.Title}: {string.Join(" ", g.Keys)}").ToArray());
            window.Close();
        });
    }
}
