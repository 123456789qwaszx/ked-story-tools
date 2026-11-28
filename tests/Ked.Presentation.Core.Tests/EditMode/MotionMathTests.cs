using Ked.Presentation.Core;
using NUnit.Framework;

// 모션 샘플링·합성·타깃 — 정본이 코어라는 것을 값으로 못 박는다.
// 재생 샘플러·툴 프리뷰·리듀서가 전부 이 함수를 지난다. mode는 채널이 아니라 호출부가 준다(motions/2).
public class MotionMathTests
{
    private const float Eps = 1e-4f;

    // 0초 0 → 1초 10, 탄젠트 0 (ease-in-out 모양)
    private static CurveKey[] Rise10 => new[] { new CurveKey(0f, 0f, 0f, 0f), new CurveKey(1f, 10f, 0f, 0f) };

    // 0초 5 → 1초 7
    private static CurveKey[] From5To7 => new[] { new CurveKey(0f, 5f, 0f, 0f), new CurveKey(1f, 7f, 0f, 0f) };

    private const MotionChannelMode Rel = MotionChannelMode.Relative;
    private const MotionChannelMode Abs = MotionChannelMode.Absolute;

    private static MotionChannel Channel(MotionChannelKind kind, CurveKey[] x = null, CurveKey[] y = null, CurveKey[] z = null)
        => new() { Node = "CharacterPortrait_Track_Move", Kind = kind, X = x, Y = y, Z = z };

    [Test]
    public void 샘플은_성분마다_CurveFunctions이고_없는_성분은_0이다()
    {
        MotionChannel ch = Channel(MotionChannelKind.Position, y: Rise10);

        for (int i = 0; i <= 8; i++)
        {
            float t = i / 8f;
            Vec3 v = MotionMath.Sample(ch, t);

            Assert.AreEqual(0f, v.X, 0f, "X는 없다 → 중립값 0");
            Assert.AreEqual(CurveFunctions.Evaluate(Rise10, t), v.Y, 0f, $"t={t}");
            Assert.AreEqual(0f, v.Z, 0f);
        }
    }

    [Test]
    public void 범위_밖은_끝값으로_클램프된다()
    {
        MotionChannel ch = Channel(MotionChannelKind.Position, x: Rise10);

        Assert.AreEqual(0f, MotionMath.Sample(ch, -1f).X, Eps);
        Assert.AreEqual(10f, MotionMath.Sample(ch, 5f).X, Eps);
    }

    [Test]
    public void relative는_시작값에_더하고_없는_성분은_시작값을_둔다()
    {
        MotionChannel ch = Channel(MotionChannelKind.Position, x: Rise10);
        Vec3 start = new(100f, 50f, 0f);

        Vec3 v = MotionMath.Compose(ch, Rel, start, 1f);

        Assert.AreEqual(110f, v.X, Eps);
        Assert.AreEqual(50f, v.Y, Eps, "Y는 없다 → 시작값");
    }

    [Test]
    public void 같은_채널을_relative로도_absolute로도_읽는다_첫_키가_중립값이_아니면_첫_프레임부터_움직인다()
    {
        // 0프레임 x=140 → 1초 x=360. absolute면 140→360, relative면 지금 값+140 → 지금 값+360.
        CurveKey[] from140 = { new CurveKey(0f, 140f, 0f, 0f), new CurveKey(1f, 360f, 0f, 0f) };
        MotionChannel ch = Channel(MotionChannelKind.Position, x: from140);
        Vec3 start = new(20f, 0f, 0f);

        Assert.AreEqual(140f, MotionMath.Compose(ch, Abs, start, 0f).X, Eps);
        Assert.AreEqual(360f, MotionMath.Compose(ch, Abs, start, 1f).X, Eps);
        Assert.AreEqual(160f, MotionMath.Compose(ch, Rel, start, 0f).X, Eps, "지금 값 + 140");
        Assert.AreEqual(380f, MotionMath.Compose(ch, Rel, start, 1f).X, Eps);
        Assert.IsTrue(MotionModeToken.TryParse(null, out MotionChannelMode omitted) && omitted == Rel, "생략은 relative");
        Assert.IsTrue(MotionModeToken.TryParse(" ABSOLUTE ", out MotionChannelMode abs) && abs == Abs);
        Assert.IsFalse(MotionModeToken.TryParse("offset", out _));
    }

    [Test]
    public void absolute는_값_그_자체이고_없는_성분은_시작값을_둔다()
    {
        MotionChannel ch = Channel(MotionChannelKind.Euler, z: From5To7);
        Vec3 start = new(1f, 2f, 30f);

        Vec3 v0 = MotionMath.Compose(ch, Abs, start, 0f);
        Vec3 v1 = MotionMath.Compose(ch, Abs, start, 1f);

        Assert.AreEqual(5f, v0.Z, Eps, "t=0부터 키 값이다 — 시작값 30은 무시된다");
        Assert.AreEqual(7f, v1.Z, Eps);
        Assert.AreEqual(1f, v1.X, Eps, "X는 없다 → 시작값");
        Assert.AreEqual(2f, v1.Y, Eps);
    }

    [Test]
    public void relative_배율은_곱셈이고_없는_성분은_1이라_시작값_그대로다()
    {
        // 1 → 1.5 (relative 배율의 첫 키는 중립값 1)
        CurveKey[] up = { new CurveKey(0f, 1f, 0f, 0f), new CurveKey(1f, 1.5f, 0f, 0f) };
        MotionChannel ch = Channel(MotionChannelKind.Scale, x: up);
        Vec3 start = new(2f, 3f, 1f);

        Vec3 v = MotionMath.Compose(ch, Rel, start, 1f);

        Assert.AreEqual(3f, v.X, Eps, "2 × 1.5");
        Assert.AreEqual(3f, v.Y, Eps, "Y는 없다 → ×1");
        Assert.AreEqual(1f, v.Z, Eps);
        Assert.AreEqual(1f, MotionMath.Neutral(MotionChannelKind.Scale), 0f);
        Assert.AreEqual(0f, MotionMath.Neutral(MotionChannelKind.Position), 0f);
        Assert.AreEqual(0f, MotionMath.Neutral(MotionChannelKind.Euler), 0f);
    }

    [Test]
    public void 끝값은_마지막_키를_합성한_것이고_길이에서의_Compose와_같다()
    {
        MotionChannel offset = Channel(MotionChannelKind.Position, x: Rise10, y: Rise10);
        MotionChannel absolute = Channel(MotionChannelKind.Scale, x: From5To7);
        Vec3 start = new(3f, 4f, 1f);

        Assert.AreEqual(MotionMath.Compose(offset, Rel, start, 1f), MotionMath.EndValue(offset, Rel, start));
        Assert.AreEqual(MotionMath.Compose(absolute, Abs, start, 1f), MotionMath.EndValue(absolute, Abs, start));
        Assert.AreEqual(13f, MotionMath.EndValue(offset, Rel, start).X, Eps);
        Assert.AreEqual(1f, MotionMath.EndValue(absolute, Abs, start).Z, Eps, "Scale의 z는 시작값 그대로");
    }

    [Test]
    public void 타깃은_종류대로_나가고_값은_끝값이다()
    {
        Vec3 start = new(1f, 2f, 3f);

        NodeTarget pos = MotionMath.TargetFor(Channel(MotionChannelKind.Position, x: Rise10), Rel, "c1/N", start);
        NodeTarget scale = MotionMath.TargetFor(Channel(MotionChannelKind.Scale, x: From5To7, y: From5To7), Abs, "c1/N", start);
        NodeTarget euler = MotionMath.TargetFor(Channel(MotionChannelKind.Euler, z: From5To7), Abs, "c1/N", start);

        Assert.AreEqual(NodeTargetKind.AnchoredPosition, pos.Kind);
        Assert.AreEqual(new Vec2(11f, 2f), pos.Value.XY);

        Assert.AreEqual(NodeTargetKind.LocalScaleXY, scale.Kind);
        Assert.AreEqual(new Vec2(7f, 7f), scale.Value.XY);

        Assert.AreEqual(NodeTargetKind.LocalEulerAngles, euler.Kind);
        Assert.AreEqual(new Vec3(1f, 2f, 7f), euler.Value);
        Assert.AreEqual("c1/N", euler.NodeKey);
    }

    [Test]
    public void 시작값은_종류에_맞는_노드_상태다()
    {
        RectNodeState state = RectNodeState.StretchFull
            .WithAnchoredPosition(new Vec2(10f, 20f))
            .WithLocalScale(new Vec3(2f, 3f, 1f))
            .WithLocalEuler(new Vec3(0f, 0f, 45f));

        Assert.AreEqual(new Vec3(10f, 20f, 0f), MotionMath.StartOf(Channel(MotionChannelKind.Position), state));
        Assert.AreEqual(new Vec3(2f, 3f, 1f), MotionMath.StartOf(Channel(MotionChannelKind.Scale), state));
        Assert.AreEqual(new Vec3(0f, 0f, 45f), MotionMath.StartOf(Channel(MotionChannelKind.Euler), state));
    }

    // ── 세기 — 화면 흔들림이 같은 클립을 세기만 바꿔 튼다 ───────────────

    [Test]
    public void 세기는_중립에서_벗어난_만큼에_곱한다()
    {
        MotionChannel position = Channel(MotionChannelKind.Position, x: Rise10);
        MotionChannel scale = Channel(MotionChannelKind.Scale, x: From5To7);

        // 위치 · 회전의 중립은 0 — v × 세기.
        Assert.AreEqual(MotionMath.Sample(position, 0.5f).X * 0.5f, MotionMath.SampleScaled(position, 0.5f, 0.5f).X, Eps);
        Assert.AreEqual(20f, MotionMath.SampleScaled(position, 1f, 2f).X, Eps);

        // 배율의 중립은 1 — 1 + (v − 1) × 세기. 5배의 절반 세기는 3배다(2.5배가 아니다).
        Assert.AreEqual(3f, MotionMath.SampleScaled(scale, 0f, 0.5f).X, Eps);

        // 없는 성분은 세기와 무관하게 중립이다.
        Assert.AreEqual(0f, MotionMath.SampleScaled(position, 1f, 3f).Y, 0f);
        Assert.AreEqual(1f, MotionMath.SampleScaled(scale, 1f, 3f).Y, 0f);
    }

    [Test]
    public void 세기_1은_원시_값_그대로이고_0은_중립이다()
    {
        MotionChannel position = Channel(MotionChannelKind.Position, x: Rise10, y: From5To7);
        MotionChannel scale = Channel(MotionChannelKind.Scale, x: From5To7);

        for (int i = 0; i <= 4; i++)
        {
            float t = i / 4f;

            Assert.AreEqual(MotionMath.Sample(position, t), MotionMath.SampleScaled(position, t, 1f), $"t={t}");
            Assert.AreEqual(new Vec3(0f, 0f, 0f), MotionMath.SampleScaled(position, t, 0f), $"t={t}");
            Assert.AreEqual(new Vec3(1f, 1f, 1f), MotionMath.SampleScaled(scale, t, 0f), $"t={t}");
        }
    }

    // ── 트는 법(MotionPlay) — 길이 · 세기 · 좌우 ─────────────────────────────────

    [Test]
    public void 트는_법이_기본이면_mode만_준_것과_비트까지_같다()
    {
        MotionChannel position = Channel(MotionChannelKind.Position, x: Rise10, y: From5To7);
        MotionChannel scale = Channel(MotionChannelKind.Scale, x: From5To7);
        Vec3 start = new(3f, 4f, 1f);

        foreach (MotionChannelMode mode in new[] { Rel, Abs })
        {
            MotionPlay play = new(mode);

            for (int i = 0; i <= 8; i++)
            {
                float t = i / 8f;

                Assert.AreEqual(MotionMath.Compose(position, mode, start, t), MotionMath.Compose(position, play, start, t), $"{mode} t={t}");
                Assert.AreEqual(MotionMath.Compose(scale, mode, start, t), MotionMath.Compose(scale, play, start, t), $"{mode} t={t}");
            }

            Assert.AreEqual(MotionMath.EndValue(position, mode, start), MotionMath.EndValue(position, play, start));
            Assert.AreEqual(MotionMath.EndValue(scale, mode, start), MotionMath.EndValue(scale, play, start));
        }
    }

    [Test]
    public void 길이_배율은_시각을_나눈다_종점은_그대로다()
    {
        MotionChannel ch = Channel(MotionChannelKind.Position, x: Rise10);
        MotionPlay slow = new(Rel, length: 2f);
        Vec3 start = new(100f, 0f, 0f);

        for (int i = 0; i <= 8; i++)
        {
            float t = i / 4f; // 0 ~ 2초 — 1초짜리 클립이 2초 동안 돈다

            Assert.AreEqual(MotionMath.Compose(ch, Rel, start, t / 2f).X, MotionMath.Compose(ch, slow, start, t).X, Eps, $"t={t}");
        }

        Assert.AreEqual(110f, MotionMath.Compose(ch, slow, start, 2f).X, Eps);
        Assert.AreEqual(MotionMath.EndValue(ch, Rel, start), MotionMath.EndValue(ch, slow, start), "길이는 종점에 관여하지 않는다");
    }

    [Test]
    public void 세기_배율은_움직인_만큼에_곱한다_배율은_1에서_벗어난_만큼이다()
    {
        MotionChannel position = Channel(MotionChannelKind.Position, x: Rise10);
        MotionChannel scale = Channel(MotionChannelKind.Scale, x: From5To7);
        MotionPlay half = new(Rel, strength: 0.5f);

        Assert.AreEqual(100f + 5f, MotionMath.Compose(position, half, new Vec3(100f, 0f, 0f), 1f).X, Eps);
        Assert.AreEqual(100f + 5f, MotionMath.EndValue(position, half, new Vec3(100f, 0f, 0f)).X, Eps);

        // 7배의 절반 세기는 4배다(1 + 6 × 0.5) — 시작값 2에 곱해 8.
        Assert.AreEqual(8f, MotionMath.EndValue(scale, half, new Vec3(2f, 2f, 1f)).X, Eps);
        Assert.AreEqual(2f, MotionMath.EndValue(scale, half, new Vec3(2f, 2f, 1f)).Y, Eps, "없는 성분은 그대로");
    }

    [Test]
    public void flip은_위치의_가로와_회전의_부호를_뒤집는다_세로와_배율은_그대로다()
    {
        MotionChannel position = Channel(MotionChannelKind.Position, x: Rise10, y: From5To7);
        MotionChannel euler = Channel(MotionChannelKind.Euler, z: Rise10);
        MotionChannel scale = Channel(MotionChannelKind.Scale, x: From5To7);
        MotionPlay flip = new(Rel, flip: true);
        Vec3 zero = new(0f, 0f, 0f);

        for (int i = 0; i <= 4; i++)
        {
            float t = i / 4f;
            Vec3 plain = MotionMath.Compose(position, Rel, zero, t);
            Vec3 flipped = MotionMath.Compose(position, flip, zero, t);

            Assert.AreEqual(-plain.X, flipped.X, Eps, $"t={t}");
            Assert.AreEqual(plain.Y, flipped.Y, Eps, $"t={t}");
            Assert.AreEqual(-MotionMath.Compose(euler, Rel, zero, t).Z, MotionMath.Compose(euler, flip, zero, t).Z, Eps, $"t={t}");
        }

        Vec3 one = new(1f, 1f, 1f);
        Assert.AreEqual(MotionMath.EndValue(scale, Rel, one), MotionMath.EndValue(scale, flip, one), "배율에는 좌우가 없다");

        // 세기와 함께 — 뒤집은 뒤에도 크기는 세기를 따른다.
        Assert.AreEqual(-20f, MotionMath.EndValue(position, new MotionPlay(Rel, strength: 2f, flip: true), zero).X, Eps);
    }

    [Test]
    public void 트는_법을_입힌_타깃은_종점과_같은_값이다()
    {
        MotionChannel ch = Channel(MotionChannelKind.Position, x: Rise10);
        MotionPlay play = new(Rel, length: 1.5f, strength: 0.5f, flip: true);
        Vec3 start = new(100f, 20f, 0f);

        NodeTarget target = MotionMath.TargetFor(ch, play, "c1/CharacterPortrait_Track_Move", start);

        Assert.AreEqual(NodeTargetKind.AnchoredPosition, target.Kind);
        Assert.AreEqual(95f, target.Value.X, Eps);
        Assert.AreEqual(20f, target.Value.Y, Eps);
    }
}
