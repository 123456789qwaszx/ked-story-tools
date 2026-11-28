using Ked.Presentation.Core;
using NUnit.Framework;

// motion의 이름 뒤 인자 — [relative|absolute] [flip] [길이 배율] [세기 배율]. 재생의 파서와 리듀서가 이 한 곳을 지난다.
public class MotionPlayTokenTests
{
    private static MotionPlay Parse(params string[] tail)
    {
        string[] args = new string[2 + tail.Length];
        args[0] = "s1";
        args[1] = "nod";
        tail.CopyTo(args, 2);

        Assert.IsTrue(MotionPlayToken.TryParse(args, 2, out MotionPlay play, out string problem, out string warning), problem);
        Assert.IsNull(problem);
        Assert.IsNull(warning);
        return play;
    }

    private static string Problem(params string[] tail)
    {
        string[] args = new string[2 + tail.Length];
        args[0] = "s1";
        args[1] = "nod";
        tail.CopyTo(args, 2);

        Assert.IsFalse(MotionPlayToken.TryParse(args, 2, out _, out string problem, out _), string.Join(" ", tail));
        Assert.IsNotNull(problem);
        return problem;
    }

    private static void AssertPlay(MotionPlay play, MotionChannelMode mode, float length, float strength, bool flip)
    {
        Assert.AreEqual(mode, play.Mode);
        Assert.AreEqual(length, play.Length, 0f);
        Assert.AreEqual(strength, play.Strength, 0f);
        Assert.AreEqual(flip, play.Flip);
    }

    [Test]
    public void 적지_않으면_relative에_배율_1이다_옛_대본이_그대로_읽힌다()
    {
        AssertPlay(Parse(), MotionChannelMode.Relative, 1f, 1f, false);
        AssertPlay(Parse("relative"), MotionChannelMode.Relative, 1f, 1f, false);
        AssertPlay(Parse("absolute"), MotionChannelMode.Absolute, 1f, 1f, false);
        AssertPlay(Parse("Absolute"), MotionChannelMode.Absolute, 1f, 1f, false);

        // 브리지는 생략한 자리를 null로 넘긴다 — 빈 글도 적지 않은 것이다.
        AssertPlay(Parse(null, null, null, null), MotionChannelMode.Relative, 1f, 1f, false);
        AssertPlay(Parse("1.2", null, "", null), MotionChannelMode.Relative, 1.2f, 1f, false);
    }

    [Test]
    public void 낱말은_적었을_때만_자리를_차지하고_수는_길이_세기의_차례다()
    {
        AssertPlay(Parse("1.2"), MotionChannelMode.Relative, 1.2f, 1f, false);
        AssertPlay(Parse("1.2", "0.8"), MotionChannelMode.Relative, 1.2f, 0.8f, false);
        AssertPlay(Parse("flip"), MotionChannelMode.Relative, 1f, 1f, true);
        AssertPlay(Parse("flip", "1.2", "0.8"), MotionChannelMode.Relative, 1.2f, 0.8f, true);
        AssertPlay(Parse("relative", "flip", "1.5"), MotionChannelMode.Relative, 1.5f, 1f, true);
        AssertPlay(Parse("absolute", "1.5"), MotionChannelMode.Absolute, 1.5f, 1f, false);
    }

    [Test]
    public void 읽지_못하면_틀지_않는다()
    {
        StringAssert.Contains("mode", Problem("offset"), "모르는 낱말 — 옛 오류와 같은 낱말로 알린다");
        StringAssert.Contains("세기 배율", Problem("1.2", "abc"));
        StringAssert.Contains("길이 배율", Problem("flip", "abc"));
        StringAssert.Contains("남는 인자", Problem("1.2", "0.8", "flip"), "낱말은 수 앞에 적는다 — 명세 표의 칸 차례와 같다");
        StringAssert.Contains("남는 인자", Problem("1.2", "0.8", "1"));
        StringAssert.Contains("차례", Problem("flip", "absolute"), "읽는 법이 flip보다 앞이다");
        StringAssert.Contains("차례", Problem("1.2", "flip"), "낱말은 수보다 앞이다");
    }

    [Test]
    public void absolute에는_세기와_flip을_쓸_수_없다()
    {
        StringAssert.Contains("absolute", Problem("absolute", "flip"));
        StringAssert.Contains("absolute", Problem("absolute", "1", "0.8"));

        // 세기 1은 적어도 된다 — 아무것도 바꾸지 않는다.
        AssertPlay(Parse("absolute", "1.5", "1"), MotionChannelMode.Absolute, 1.5f, 1f, false);
    }

    [Test]
    public void 범위_밖의_배율은_잘라_내고_알린다()
    {
        string[] args = { "s1", "nod", "3", "0.1" };

        Assert.IsTrue(MotionPlayToken.TryParse(args, 2, out MotionPlay play, out string problem, out string warning));
        Assert.IsNull(problem);
        AssertPlay(play, MotionChannelMode.Relative, MotionPlay.MaxScale, MotionPlay.MinScale, false);
        StringAssert.Contains("길이 배율", warning);
        StringAssert.Contains("세기 배율", warning);

        // 경계는 범위 안이다.
        AssertPlay(Parse("0.5", "2"), MotionChannelMode.Relative, 0.5f, 2f, false);
    }

    [Test]
    public void 도는_길이는_클립의_길이에_길이_배율을_곱한_것이다()
    {
        MotionPlay play = new(MotionChannelMode.Relative, length: 1.5f);

        Assert.AreEqual(0.9f, play.DurationOf(0.6f), 1e-6f);
        Assert.AreEqual(0.4f, play.ClipTime(0.6f), 1e-6f);
        Assert.AreEqual(0.6f, new MotionPlay(MotionChannelMode.Relative).ClipTime(0.6f), 0f, "배율 1은 나누지 않는다");
    }
}
