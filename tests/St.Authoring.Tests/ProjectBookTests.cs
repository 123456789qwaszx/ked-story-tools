using St.Authoring.Reading;
using St.TestSupport;

namespace St.Authoring.Tests;

/// <summary>
/// 도감(docs/PLAN.md §2.15 — N1) — 이름 칸의 이름이 프로젝트의 어느 그림 · 소리를 가리키는가. 이름 → 파일의 규칙은 플레이어와 같다.
/// 프로젝트는 지어낸 폴더 · 그림은 지어낸 작은 PNG다.
/// </summary>
public class ProjectBookTests : IDisposable
{
    private readonly string _root = FakeAssets.Project("st-book-");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // 임시 폴더다.
        }
    }

    private string Script => Path.Combine(_root, "stories", "s1", "staging", "a.yarn");

    private ProjectBook Book() => ProjectBook.For(Script);

    [Fact]
    public void 그림의_이름은_종류_폴더_아래의_경로이고_대소문자를_가리지_않는다()
    {
        FakeAssets.Png(_root, "assets/backgrounds/Hall.png", 16, 9);
        FakeAssets.Png(_root, "assets/backgrounds/ep1/dusk.png", 32, 18);
        FakeAssets.Text(_root, "assets/backgrounds/memo.txt", "그림이 아니다");
        FakeAssets.Png(_root, "assets/cutin-panels/p_ask.png", 20, 10);

        ProjectBook book = Book();

        Assert.True(book.InProject);
        Assert.Equal(new[] { "Hall", "ep1/dusk" }, book.Names()["background"]);

        // 대본에 적힌 글로 찾는다 — 대소문자를 가리지 않고, 칸의 글은 적힌 그대로다. 크기는 PNG의 머리에서.
        BookItem hall = book.Find("background", "hall")!;
        Assert.Equal("hall", hall.Key);
        Assert.EndsWith("Hall.png", hall.File);
        Assert.Equal((16, 9), (hall.Width, hall.Height));
        Assert.Equal((32, 18), (book.Find("background", "EP1/Dusk")!.Width, book.Find("background", "ep1\\dusk")!.Height));

        // 종류가 다르면 다른 폴더다.
        Assert.Null(book.Find("cutin_panel", "hall"));
        Assert.NotNull(book.Find("cutin_panel", "p_ask"));
        Assert.Null(book.Find("background", "memo"));
    }

    [Fact]
    public void 후보를_도감의_칸으로_바꾸고_파일이_없는_이름은_빈_칸이다()
    {
        FakeAssets.Png(_root, "assets/backgrounds/hall.png", 16, 9);

        IReadOnlyList<BookItem> items = Book().Items("background", ["old_well", "hall"]);

        Assert.Equal(new[] { "old_well", "hall" }, items.Select(i => i.Key));
        Assert.True(items[0].Missing);
        Assert.False(items[1].Missing);

        // 도감이 모르는 목록(슬롯 · 모션 …)은 빈 목록 — 그 칸은 이름 딱지만이다.
        Assert.Empty(Book().Items("motion", ["nod"]));
        Assert.Null(Book().ShapeOf("motion"));
        Assert.Equal(BookShape.Wide, Book().ShapeOf("popup"));
        Assert.Equal(BookShape.Portrait, Book().ShapeOf("character"));
        Assert.Equal(BookShape.Emoji, Book().ShapeOf("emoji"));
        Assert.Equal(BookShape.Sound, Book().ShapeOf("sfx"));
    }

    [Fact]
    public void 인물의_그림은_옷_a의_표정_01이고_없으면_첫_옷의_첫_표정이다()
    {
        FakeAssets.Png(_root, "assets/portraits/maru/a/02.png", 10, 12);
        FakeAssets.Png(_root, "assets/portraits/maru/a/01.png", 10, 12);
        FakeAssets.Png(_root, "assets/portraits/maru/b/01.png", 10, 12);
        FakeAssets.Png(_root, "assets/portraits/Dain/c/05.png", 10, 12);
        FakeAssets.Png(_root, "assets/portraits/Dain/c/04.png", 10, 12);

        ProjectBook book = Book();

        Assert.Equal(new[] { "Dain", "maru" }, book.Names()["character"]);
        Assert.EndsWith(Path.Combine("maru", "a", "01.png"), book.Find("character", "MARU")!.File);
        Assert.EndsWith(Path.Combine("Dain", "c", "04.png"), book.Find("character", "dain")!.File);
        Assert.Null(book.Find("character", "nobody"));
    }

    [Fact]
    public void 표정은_인물_옷마다_번호_차례이고_이름을_곁에_단다()
    {
        FakeAssets.Png(_root, "assets/portraits/maru/a/10.png", 10, 12);
        FakeAssets.Png(_root, "assets/portraits/maru/a/2.png", 10, 12);
        FakeAssets.Png(_root, "assets/portraits/maru/a/01.png", 10, 12);
        FakeAssets.Png(_root, "assets/portraits/maru/a/smile.png", 10, 12);      // 번호가 아니다 — 플레이어도 찾지 못한다
        FakeAssets.Png(_root, "assets/portraits/maru/a/old/03.png", 10, 12);     // 두 마디가 아니다
        FakeAssets.Png(_root, "assets/portraits/maru/B/01.png", 10, 12);
        FakeAssets.Text(_root, "assets/portraits/maru/character.json",
            "{ \"format\": \"ked-character/1\", \"expressions\": { \"1\": \"기본\", \"02\": \" 웃음 \", \"x\": \"버린다\", \"10\": 3 } }");

        ProjectBook book = Book();

        IReadOnlyList<BookItem> faces = book.Faces("Maru", null)!;
        Assert.Equal(new[] { "01", "02", "10" }, faces.Select(f => f.Key));
        Assert.Equal(new[] { "기본", "웃음", null }, faces.Select(f => f.Note));
        Assert.EndsWith("2.png", faces[1].File);

        // 옷은 대소문자를 가리지 않는다. 그 옷에 없는 번호가 칸에 적혀 있으면 끝에 빈 칸으로.
        Assert.Equal(new[] { "01", "07" }, book.Faces("maru", "b", "07")!.Select(f => f.Key));
        Assert.True(book.Faces("maru", "b", "07")![1].Missing);
        Assert.Equal(new[] { "01" }, book.Faces("maru", "b", "1")!.Select(f => f.Key));

        // 인물 · 옷을 모르면 null — 칸은 대본에 쓰인 번호로 남는다.
        Assert.Null(book.Faces(null, "a"));
        Assert.Null(book.Faces("nobody", "a"));
        Assert.Null(book.Faces("maru", "z"));
    }

    [Fact]
    public void 옷은_그_인물의_옷_폴더이고_첫_표정의_그림과_표정의_수를_단다()
    {
        FakeAssets.Png(_root, "assets/portraits/maru/a/03.png", 10, 12);
        FakeAssets.Png(_root, "assets/portraits/maru/a/02.png", 10, 12);
        FakeAssets.Png(_root, "assets/portraits/maru/b/05.png", 10, 12);

        IReadOnlyList<BookItem> outfits = Book().Outfits("maru", "c")!;

        Assert.Equal(new[] { "a", "b", "c" }, outfits.Select(o => o.Key));
        Assert.EndsWith(Path.Combine("a", "02.png"), outfits[0].File);
        Assert.Equal(new[] { "표정 2", "표정 1", null }, outfits.Select(o => o.Note));
        Assert.True(outfits[2].Missing);
        Assert.Equal(2, Book().Outfits("maru", "A")!.Count);
        Assert.Null(Book().Outfits(""));
    }

    [Fact]
    public void 이모지는_이름으로_찾고_첫_리그의_그림을_보인다()
    {
        FakeAssets.Png(_root, "assets/emojis/speechless_1.png", 8, 8);
        FakeAssets.Png(_root, "assets/emojis/Sweat.png", 8, 8);
        FakeAssets.Text(_root, "game/emojis.json", """
            { "format": "emojis/2", "emojis": [
              { "name": "speechless", "rigs": [ { "sprite": "speechless_1" }, { "sprite": "speechless_2" } ] },
              { "name": "sweat", "rigs": [ { "sprite": "sweat" } ] },
              { "name": "Angry", "rigs": [ { "sprite": "angry" } ] },
              { "name": "plain" }
            ] }
            """);

        ProjectBook book = Book();

        // 이름은 파일에 적힌 차례 — 후보에 더한다.
        Assert.Equal(new[] { "speechless", "sweat", "Angry", "plain" }, book.Names()["emoji"]);
        Assert.EndsWith("speechless_1.png", book.Find("emoji", "speechless")!.File);
        Assert.EndsWith("Sweat.png", book.Find("emoji", "sweat")!.File);

        // 이름은 대소문자를 가린다(플레이어가 가린다). 그림이 없으면 빈 칸이다.
        Assert.Null(book.Find("emoji", "angry"));
        Assert.True(book.Find("emoji", "Angry")!.Missing);
        Assert.True(book.Find("emoji", "plain")!.Missing);
    }

    [Fact]
    public void 소리는_assets에서_본_이름이고_길이를_단다()
    {
        FakeAssets.Wav(_root, "assets/audio/step.wav", 0.4);
        FakeAssets.Wav(_root, "assets/audio/ep1/Wind.wav", 8.5);
        FakeAssets.Text(_root, "assets/audio/broken.wav", "WAV가 아니다");

        ProjectBook book = Book();

        Assert.Equal(new[] { "audio/broken", "audio/ep1/Wind", "audio/step" }, book.Names()["sfx"]);
        Assert.Equal("0.4s", book.Find("sfx", "audio/step")!.Note);
        Assert.Equal("8.5s", book.Find("bgm", "AUDIO/ep1/wind")!.Note);
        Assert.Null(book.Find("voice", "audio/broken")!.Note);
        Assert.Null(book.Find("sfx", "audio/none"));
    }

    [Fact]
    public void 프로젝트_밖이면_아무것도_모르고_폴더가_바뀌면_표지가_달라진다()
    {
        Assert.False(ProjectBook.For(Path.Combine(Path.GetTempPath(), "st-book-outside", "a.yarn")).InProject);
        Assert.Empty(ProjectBook.Empty.Items("background", ["hall"]));
        Assert.Null(ProjectBook.Empty.ShapeOf("background"));

        long before = Book().Stamp;
        Assert.Equal(before, ProjectBook.StampOf(_root));

        FakeAssets.Png(_root, "assets/backgrounds/new.png", 4, 4);
        Assert.NotEqual(before, ProjectBook.StampOf(_root));
        Assert.Equal(ProjectBook.StampOf(_root), Book().Stamp);
    }

    [Fact]
    public void 표정_번호는_한두_자리_숫자를_두_자리로()
    {
        Assert.Equal("01", ProjectBook.NormalizeFace("1"));
        Assert.Equal("12", ProjectBook.NormalizeFace(" 12 "));
        Assert.Null(ProjectBook.NormalizeFace("123"));
        Assert.Null(ProjectBook.NormalizeFace("f1"));
    }
}
