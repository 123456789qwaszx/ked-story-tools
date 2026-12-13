using St.Authoring.Composing;

namespace St.Authoring.Tests;

/// <summary>대사를 낱말로 나눈다(docs/PLAN.md §2.24) — 박자는 낱말의 첫머리에만, 화면에는 문장 부호를 뺀 이름.</summary>
public class BeatWordsTests
{
    private const string Body = "그때까지 자리만 지키면 됩니다. 「손님이」 물으면…  곧";

    [Fact]
    public void 띄어쓰기로_나누고_이름은_문장_부호를_뺀다()
    {
        IReadOnlyList<WordSpot> words = BeatWords.Split(Body);

        Assert.Equal(new[] { "그때까지", "자리만", "지키면", "됩니다.", "「손님이」", "물으면…", "곧" }, words.Select(w => w.Text));
        Assert.Equal(new[] { "그때까지", "자리만", "지키면", "됩니다", "손님이", "물으면", "곧" }, words.Select(w => w.Label));
        Assert.Equal(new[] { 0, 5, 9, 13, 18, 24, 30 }, words.Select(w => w.Position));
        Assert.Equal(Enumerable.Range(0, 7), words.Select(w => w.Index));

        Assert.Empty(BeatWords.Split("   "));
        Assert.Equal("…", Assert.Single(BeatWords.Split("…")).Label);
    }

    [Fact]
    public void 박자의_자리가_든_낱말을_찾는다()
    {
        IReadOnlyList<WordSpot> words = BeatWords.Split(Body);

        Assert.Equal("자리만", BeatWords.WordAt(words, 5)!.Label);
        Assert.Equal("자리만", BeatWords.WordAt(words, 7)!.Label);   // 낱말 가운데
        Assert.Equal("지키면", BeatWords.WordAt(words, 8)!.Label);   // 낱말 사이의 띄어쓰기 → 다음 낱말
        Assert.Equal("곧", BeatWords.WordAt(words, 30)!.Label);
        Assert.Null(BeatWords.WordAt(words, Body.Length));           // 글 끝

        Assert.Equal("손님이", BeatWords.FirstLabel(" 「손님이」 물으면"));
        Assert.Null(BeatWords.FirstLabel(""));
    }
}
