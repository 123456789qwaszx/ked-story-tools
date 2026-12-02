using Ked.Presentation.Core;

namespace Ked.Presentation.Tests
{
    /// <summary>
    /// 샷 식의 시험이 쓰는 견본 곡선 — 표본 다섯(−1 · −0.5 · 0 · 0.5 · 1)이 모두 다른 값을 갖는다.
    /// 층이 있던 때의 기본 곡선 그대로다. 재생의 곡선(LayerProfileCurve.DefaultByLevel)은 인물 범위가 평평해서
    /// 깊이마다 반응이 달라지는 식(산개 · 팬 따라가기 · 배율 · 트랙 · 달리)을 시험하지 못한다 — 그래서 시험만 이것을 쓴다.
    /// 눈금은 이 견본의 것이고 슬롯의 깊이(level 눈금)와는 상관없다.
    /// </summary>
    internal static class FiveLayerSamples
    {
        public const float Far = -1f;
        public const float Back = -0.5f;
        public const float Mid = 0f;
        public const float Front = 0.5f;
        public const float Close = 1f;

        public static readonly string[] Names = { "far", "back", "mid", "front", "close" };

        public static readonly float[] Depths = { Far, Back, Mid, Front, Close };

        public static LayerProfileCurve Curve { get; } = new(
            new[] { Far, Back, Mid, Front, Close },
            new[]
            {
                new LayerProfile(new Vec2(-8f, 0f), new Vec2(-0.04f, 0f), -0.15f, new Vec2(-0.5f, -0.5f), -0.6f),
                new LayerProfile(new Vec2(-4f, 0f), new Vec2(-0.02f, 0f), -0.08f, new Vec2(-0.25f, -0.25f), -0.3f),
                LayerProfile.Identity,
                new LayerProfile(new Vec2(4f, 0f), new Vec2(0.02f, 0f), 0.04f, new Vec2(0.25f, 0.25f), 0.3f),
                new LayerProfile(new Vec2(16f, 0f), new Vec2(0.2f, 0f), 0.16f, new Vec2(0.6f, 0.6f), 0.8f),
            });
    }
}
