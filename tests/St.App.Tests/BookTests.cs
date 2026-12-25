using Avalonia.Controls;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Reading;
using St.TestSupport;

namespace St.App.Tests;

/// <summary>
/// 도감(docs/PLAN.md §2.15 — N1) — 연출 칸에서 배경 · 인물 · 표정 · 이모지 · 컷인 판 · 팝업을 고를 때 그 그림을, 소리는 길이를 함께 본다.
/// 프로젝트는 지어낸 폴더, 그림은 시험 안에서 지은 작은 PNG, 대본은 지어낸 것이다.
/// </summary>
public class BookTests
{
    // 1행 title · 2행 --- 다음부터. t1은 장면을 세우고, t2는 표정 · 옷을 바꾼다.
    private const string Script =
        "title: A\n---\n" +
        "<<at in slot s1>>\n" +                            // 3
        "<<at in bg_spawn bg Dune_Day>>\n" +               // 4 — 대소문자가 달라도 같은 그림이다
        "<<at in cast s1 maru a 02>>\n" +                  // 5
        "<<at in emoji s1 speechless>>\n" +                // 6
        "<<at in sfx audio/step>>\n" +                     // 7
        "가: [beat=in/]하나 #line:t1\n\n" +                 // 8
        "<<at start face s1 03>>\n" +                      // 10
        "<<at start bg_spawn bg2 old_well>>\n" +           // 11 — 대본에만 있다
        "<<at start face s9 05>>\n" +                      // 12 — 세운 적 없는 슬롯
        "나: 둘 #line:t2\n===\n";                           // 13

    private static readonly (string Name, double Hue)[] Backgrounds =
        [("dune_day", 205), ("dune_dusk", 18), ("dune_night", 235), ("market/stall", 120), ("inn_room", 30), ("oasis", 170), ("ruins", 50), ("tower", 280)];

    /// <summary>지어낸 프로젝트 — 배경 여덟 · 인물 셋(maru는 옷 둘) · 이모지 셋 · 소리 둘. 대본은 프로젝트 안의 story/staging/a.yarn.</summary>
    private static string Project(out string script, bool inProject = true)
    {
        string root = inProject ? FakeAssets.Project("st-book-ui-") : Directory.CreateTempSubdirectory("st-book-out-").FullName;
        script = FakeAssets.Text(root, "story/staging/a.yarn", Script);
        if (inProject) L08Project.Script(root, "A");
        FakeAssets.Text(root, "story/exported/yarn/a.yarn", Script);

        if (!inProject)
        {
            return root;
        }

        foreach ((string name, double hue) in Backgrounds)
        {
            FakeAssets.Png(root, $"assets/backgrounds/{name}.png", 192, 108, FakeAssets.Landscape(hue));
        }

        FakeAssets.Png(root, "assets/popups/note.png", 120, 160, FakeAssets.Landscape(60));

        foreach ((string who, double hair) in new[] { ("maru", 25.0), ("dain", 220.0), ("sera", 40.0) })
        {
            for (int face = 1; face <= 6; face++)
            {
                FakeAssets.Png(root, $"assets/portraits/{who}/a/{face:00}.png", 166, 184, FakeAssets.Person(hair, 20, face));
            }
        }

        for (int face = 1; face <= 3; face++)
        {
            FakeAssets.Png(root, $"assets/portraits/maru/b/{face:00}.png", 166, 184, FakeAssets.Person(25, 200, face));
        }

        FakeAssets.Text(root, "assets/portraits/maru/character.json",
            "{ \"format\": \"ked-character/1\", \"expressions\": { \"01\": \"기본\", \"02\": \"웃음\", \"03\": \"곤란\" } }");

        FakeAssets.Png(root, "assets/emojis/speechless_1.png", 64, 64, FakeAssets.Badge(0));
        FakeAssets.Png(root, "assets/emojis/sweat.png", 64, 64, FakeAssets.Badge(200));
        FakeAssets.Text(root, "game/emojis.json", """
            { "format": "emojis/2", "emojis": [
              { "name": "speechless", "rigs": [ { "sprite": "speechless_1" } ] },
              { "name": "sweat", "rigs": [ { "sprite": "sweat" } ] },
              { "name": "Angry", "rigs": [ { "sprite": "angry" } ] }
            ] }
            """);

        FakeAssets.Wav(root, "assets/audio/step.wav", 0.4);
        FakeAssets.Wav(root, "assets/audio/door.wav", 1.2);
        return root;
    }

    // 세우기(slot · cast · bg_spawn)는 접혀 있다 — 그 스텝을 펴고 고른다.
    private static MainWindow Open(string root, string lineId, string? unfold = "in")
    {
        MainWindow window = new(Path.Combine(Directory.CreateTempSubdirectory("st-book-set-").FullName, "settings.json"));
        window.Show();
        window.OpenPath(Path.Combine(root, "story", "staging"));
        Assert.True(window.SelectLine(lineId));

        if (unfold is not null)
        {
            Assert.True(window.ToggleStepFold(unfold));
        }

        return window;
    }

    [Fact]
    public void 배경_칸의_후보가_그림_딱지로_서고_파일이_없는_이름은_빈_칸이다()
    {
        HeadlessUi.Run(() =>
        {
            string root = Project(out string script);
            MainWindow window = Open(root, "t1");
            Assert.True(window.SelectCommand("t1/in/setup/1"));

            Assert.Equal(BookShape.Wide, window.FieldBookShape("배경"));

            // 대본에 쓰인 값이 앞(많이 쓰인 차례), 프로젝트의 이름이 뒤 — 두 줄(여섯)만 보인다.
            IReadOnlyList<(string Key, bool Missing)> shown = window.FieldBook("배경");
            Assert.Equal(6, shown.Count);
            Assert.Equal(("Dune_Day", false), shown[0]);
            Assert.Equal(("old_well", true), shown[1]);
            var menu = Assert.IsType<ContextMenu>(window.FieldBookMenu("배경", "Dune_Day"));
            Assert.Equal("Story Assets에서 보기", Assert.Single(menu.Items.OfType<MenuItem>()).Header);
            Assert.Null(window.FieldBookMenu("배경", "old_well"));

            Assert.True(window.ToggleFieldCandidates("배경"));
            Assert.Equal(1 + Backgrounds.Length, window.FieldBook("배경").Count);   // Dune_Day와 dune_day는 하나다
            Assert.Contains(("market/stall", false), window.FieldBook("배경"));
            RenderShots.Save(window, "n1-background");

            // 마우스를 올리면 큰 그림과 크기.
            Assert.Equal("dune_dusk · 192×108", window.FieldBookCaption("배경", "dune_dusk"));
            Assert.Equal("old_well — 프로젝트에 이 이름의 파일이 없다", window.FieldBookCaption("배경", "old_well"));
            SavePreview(window.FieldBookTip("배경", "dune_dusk"), "n1-preview");

            // 누르면 지금처럼 그 값을 넣는다.
            Assert.True(window.PickFieldBook("배경", "dune_dusk"));
            Assert.Contains("<<at in bg_spawn bg dune_dusk>>\n", File.ReadAllText(script));
            window.Close();
        });
    }

    [Fact]
    public void 캐스팅은_인물_옷_표정을_그림으로_고르고_표정은_그_인물_옷의_격자다()
    {
        HeadlessUi.Run(() =>
        {
            string root = Project(out string script);
            MainWindow window = Open(root, "t1");
            Assert.True(window.SelectCommand("t1/in/setup/2"));

            Assert.Equal(BookShape.Portrait, window.FieldBookShape("캐릭터"));
            Assert.Equal(new[] { "maru", "dain", "sera" }, window.FieldBook("캐릭터").Select(i => i.Key));

            // 옷 — 그 인물의 옷 폴더. 적지 않았으면 a로 선다.
            Assert.Equal(new[] { "a", "b" }, window.FieldBook("포즈").Select(i => i.Key));

            // 표정 — maru · 옷 a의 그림을 번호 차례로, 접지 않는다. 이름은 크게 보기에도.
            Assert.Equal(BookShape.Face, window.FieldBookShape("표정"));
            Assert.Equal(new[] { "01", "02", "03", "04", "05", "06" }, window.FieldBook("표정").Select(i => i.Key));
            Assert.False(window.ToggleFieldCandidates("표정"));
            Assert.Equal("02 · 166×184 · 웃음", window.FieldBookCaption("표정", "02"));
            RenderShots.Save(window, "n1-cast");

            Assert.True(window.PickFieldBook("표정", "04"));
            Assert.Contains("<<at in cast s1 maru a 04>>\n", File.ReadAllText(script));

            // 옷을 b로 고치면 표정이 그 옷의 것이 되고, 적힌 번호가 그 옷에 없으면 빈 칸으로 남는다.
            Assert.True(window.PickFieldBook("포즈", "b"));
            Assert.Equal(new[] { ("01", false), ("02", false), ("03", false), ("04", true) }, window.FieldBook("표정"));
            window.Close();
        });
    }

    [Fact]
    public void 표정_칸은_그_슬롯에_앞서_세운_인물과_옷을_보고_모르면_이름_딱지다()
    {
        HeadlessUi.Run(() =>
        {
            string root = Project(out _);
            MainWindow window = Open(root, "t2", unfold: null);

            Assert.True(window.SelectCommand("t2/start/expression/0"));
            Assert.Equal(new[] { "01", "02", "03", "04", "05", "06" }, window.FieldBook("표정").Select(i => i.Key));

            // 세운 적 없는 슬롯 — 누구인지 모른다. 대본에 쓰인 번호가 지금처럼 이름 딱지로 선다.
            Assert.True(window.SelectCommand("t2/start/expression/1"));
            Assert.Null(window.FieldBookShape("표정"));
            Assert.Empty(window.FieldBook("표정"));
            Assert.True(window.FieldCandidates("표정") > 0);
            window.Close();
        });
    }

    [Fact]
    public void 이모지는_첫_리그의_그림이다()
    {
        HeadlessUi.Run(() =>
        {
            string root = Project(out _);
            MainWindow window = Open(root, "t1", unfold: null);

            Assert.True(window.SelectCommand("t1/in/emoji/0"));
            Assert.Equal(BookShape.Emoji, window.FieldBookShape("이모지"));
            Assert.Equal(new[] { ("speechless", false), ("sweat", false), ("Angry", true) }, window.FieldBook("이모지"));
            RenderShots.Save(window, "n1-emoji");
            window.Close();
        });
    }

    [Fact]
    public void 소리_칸은_이름과_길이의_딱지다()
    {
        HeadlessUi.Run(() =>
        {
            // 소리는 연출가의 종류가 아니라 가운데에 서지 않는다 — 카드에 든 소리를 채울 때 이 칸이 선다. 칸만 세워 본다.
            string root = Project(out string script);
            ProjectBook book = ProjectBook.For(script);
            StageCommandSpecTable.Default.TryGet("sfx", out StageCommandSpec sfx);
            string? picked = null;

            Control cell = ArgField.Create(sfx.Args[0], "audio/step",
                new ArgFieldOptions(Candidates: ["audio/step", "audio/bell"], Book: new BookChoices(BookShape.Sound, _ => book.Items("sfx", ["audio/step", "audio/bell", "audio/door"]))),
                value => picked = value);
            Window host = new() { Width = 360, Height = 120, Content = new Border { Padding = new Avalonia.Thickness(10), Child = cell } };
            host.Show();

            Assert.Equal(new[] { ("audio/step", false), ("audio/bell", true), ("audio/door", false) }, ArgField.BookItems(cell));
            Assert.Equal("audio/door · 1.2s", ArgField.BookCaption(cell, "audio/door"));
            Assert.Equal("audio/bell — 프로젝트에 이 이름의 파일이 없다", ArgField.BookCaption(cell, "audio/bell"));
            RenderShots.Save(host, "n1-sound");

            Assert.True(ArgField.PickBook(cell, "audio/door"));
            Assert.Equal("audio/door", picked);
            host.Close();
        });
    }

    [Fact]
    public void 넣기_전의_캐스팅은_캐릭터를_적으면_표정의_격자가_따라온다()
    {
        HeadlessUi.Run(() =>
        {
            string root = Project(out _);
            MainWindow window = Open(root, "t2", unfold: null);
            window.SelectStep("start");
            window.ChooseAddKind(CommandKind.Setup);
            Assert.True(window.ChooseAdd("cast"));

            // 캐릭터를 적기 전 — 표정은 대본에 쓰인 번호뿐이다.
            Assert.Empty(window.PendingBook(0, "표정"));

            Assert.True(window.TypePending(0, "캐릭터", "dain"));
            Assert.Equal(new[] { "01", "02", "03", "04", "05", "06" }, window.PendingBook(0, "표정").Select(i => i.Key));
            Assert.Equal(new[] { "a" }, window.PendingBook(0, "포즈").Select(i => i.Key));
            RenderShots.Save(window, "n1-pending");
            window.Close();
        });
    }

    [Fact]
    public void 폴더에_그림을_넣고_창으로_돌아오면_도감이_따라온다()
    {
        HeadlessUi.Run(() =>
        {
            string root = Project(out _);
            MainWindow window = Open(root, "t1");
            Assert.True(window.SelectCommand("t1/in/setup/1"));
            Assert.True(window.FieldBook("배경")[1].Missing);

            FakeAssets.Png(root, "assets/backgrounds/old_well.png", 192, 108, FakeAssets.Landscape(90));
            window.RefreshFromDisk();

            Assert.Equal(("old_well", false), window.FieldBook("배경")[1]);
            window.Close();
        });
    }

    [Fact]
    public void 프로젝트_밖의_대본은_지금처럼_이름_딱지만이다()
    {
        HeadlessUi.Run(() =>
        {
            string root = Project(out _, inProject: false);
            MainWindow window = Open(root, "t1");
            Assert.True(window.SelectCommand("t1/in/setup/2"));

            Assert.Null(window.FieldBookShape("캐릭터"));
            Assert.Null(window.FieldBookShape("표정"));
            Assert.Equal(1, window.FieldCandidates("캐릭터"));
            window.Close();
        });
    }

    [Fact]
    public void 작은_그림은_뒤에서_풀고_메모리에만_쥔다()
    {
        HeadlessUi.Run(() =>
        {
            string root = Project(out _);
            string file = Path.Combine(root, "assets", "backgrounds", "dune_day.png");
            Image first = new();
            Image second = new();

            Thumbs.Load(first, file, 40);
            HeadlessUi.Pump(Thumbs.Pending);
            Assert.NotNull(first.Source);

            // 같은 파일 · 같은 너비는 다시 풀지 않고 쥐고 있던 것을 바로 놓는다.
            int held = Thumbs.Cached;
            Thumbs.Load(second, file, 40);
            Assert.Same(first.Source, second.Source);
            Assert.Equal(held, Thumbs.Cached);

            // 파일이 바뀌면 다시 푼다.
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(1));
            Image third = new();
            Thumbs.Load(third, file, 40);
            HeadlessUi.Pump(Thumbs.Pending);
            Assert.NotNull(third.Source);
            Assert.NotSame(first.Source, third.Source);
        });
    }

    // 크게 보기를 창 하나에 얹어 그림으로 뽑는다 — 풍선 글은 창 밖(팝업)에 떠서 창의 그림에 들지 않는다.
    private static void SavePreview(object? tip, string name)
    {
        if (!RenderShots.Enabled || tip is not Control preview)
        {
            return;
        }

        Window host = new() { Width = 460, Height = 300, Content = new Border { Padding = new Avalonia.Thickness(10), Child = preview } };
        host.Show();
        HeadlessUi.Pump(Thumbs.Pending);
        RenderShots.Save(host, name);
        host.Close();
    }
}
