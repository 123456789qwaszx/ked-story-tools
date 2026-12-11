using St.App.Views;
using St.Authoring.Reading;

namespace St.App.Tests;

/// <summary>도감 칸의 셈(docs/PLAN.md §2.15 — N1) — 화면 없이.</summary>
public class PictureLayoutTests
{
    [Fact]
    public void 표정은_그림_위쪽_가운데의_정사각형을_자른다()
    {
        // 견본과 같은 비율의 초상 — 높이의 35% 한 변, 5% 아래에서.
        Assert.Equal((507, 92, 646), PictureLayout.FaceCrop(1660, 1845));

        // 좁은 그림은 너비에 맞춘다 · 낮은 그림은 아래로 넘치지 않는다.
        Assert.Equal((0, 10, 50), PictureLayout.FaceCrop(50, 200));
        Assert.Equal((0, 0, 1), PictureLayout.FaceCrop(1, 1));
    }

    [Fact]
    public void 칸의_두_배쯤으로_풀고_그림보다_크게_풀지_않는다()
    {
        // 넓은 그림 — 칸(68×38)의 높이에 맞춘 너비의 두 배.
        Assert.Equal(136, PictureLayout.DecodeWidth(BookShape.Wide, 1920, 1080));

        // 초상 전체 — 칸(48×54)의 너비에 맞춘다.
        Assert.Equal(96, PictureLayout.DecodeWidth(BookShape.Portrait, 1660, 1845));

        // 표정 — 잘라 낸 쪽(646px)이 칸의 두 배(96px)가 되게.
        Assert.Equal(247, PictureLayout.DecodeWidth(BookShape.Face, 1660, 1845));

        // 작은 그림은 그대로 · 크기를 모르면 칸의 두 배.
        Assert.Equal(30, PictureLayout.DecodeWidth(BookShape.Face, 30, 30));
        Assert.Equal(96, PictureLayout.DecodeWidth(BookShape.Emoji, 0, 0));
    }

    [Fact]
    public void 크게_보기는_높이_240이고_넓으면_너비_420에_맞춘다()
    {
        Assert.Equal((216, 240), PictureLayout.Preview(1660, 1845));
        Assert.Equal((420, 236), PictureLayout.Preview(1920, 1080));
        Assert.Equal((240, 240), PictureLayout.Preview(0, 0));
        Assert.Equal(432, PictureLayout.PreviewDecodeWidth(1660, 1845));
        Assert.Equal(10, PictureLayout.PreviewDecodeWidth(10, 10));
    }

    [Fact]
    public void 두_줄만_보이고_표정은_접지_않는다()
    {
        Assert.Equal(6, PictureLayout.Shown(BookShape.Wide));
        Assert.Equal(8, PictureLayout.Shown(BookShape.Portrait));
        Assert.Equal(8, PictureLayout.Shown(BookShape.Emoji));
        Assert.Null(PictureLayout.Shown(BookShape.Face));
        Assert.Equal(14, PictureLayout.Shown(BookShape.Sound));
    }

    [Fact]
    public void 크게_보기_아래의_글은_이름_크기_곁의_글이다()
    {
        Assert.Equal("dune_dusk · 1920×1080", PictureLayout.Caption(new BookItem("dune_dusk", "x.png", null, 1920, 1080)));
        Assert.Equal("02 · 1660×1845 · 웃음", PictureLayout.Caption(new BookItem("02", "x.png", "웃음", 1660, 1845)));
        Assert.Equal("audio/step · 0.4s", PictureLayout.Caption(new BookItem("audio/step", "x.wav", "0.4s")));
    }
}
