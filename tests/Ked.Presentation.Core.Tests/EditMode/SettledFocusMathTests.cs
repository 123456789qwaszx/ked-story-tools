using System;
using NUnit.Framework;
using Ked.Presentation.Core;

namespace Ked.Presentation.Tests
{
    /// <summary>
    /// 정착 focus 수학 — 값이 아니라 **성질**로 고정한다.
    ///
    /// 배치 해는 손으로 기대값을 내기 어렵다(사슬 전체가 개입한다).
    /// 대신 정의가 분명하다:
    ///   명중 = 푼 배치를 적용하면 focus가 원하는 지점
    /// 성질을 고정하면 사슬 모양이 바뀌어도 테스트가 살아 있다.
    /// </summary>
    public sealed class SettledFocusMathTests
    {
        private const float Eps = 1e-3f;

        private static readonly RectSpace Space = RectSpace.Centered(1920f, 1080f);

        // 캐릭터 리그 모양의 체인.
        //   0 이동 축     (초점을 화면 지점에 놓을 때 옮기는 노드 — 이 체인에서는 맨 위)
        //   1 DepthY      (size의 위치 축)
        //   2 DepthScale  (size의 배율 축, 바닥 pivot)
        //   3 Scale       (바닥 pivot)
        //   4 VisualOffset(focus 측정 노드, 바닥 pivot)
        private const int MoveIndex = 0;

        private static RectNodeState[] RigChain(
            Vec2 movePosition = default,
            Vec2 depthY = default,
            float depthScale = 1f,
            float slotScale = 1f)
        {
            return new[]
            {
                RectNodeState.StretchFull.WithAnchoredPosition(movePosition),
                RectNodeState.StretchFull.WithAnchoredPosition(depthY),
                RectNodeState.StretchFull
                    .WithPivot(new Vec2(0.5f, 0f))
                    .WithLocalScale(new Vec3(depthScale, depthScale, 1f)),
                RectNodeState.StretchFull
                    .WithPivot(new Vec2(0.5f, 0f))
                    .WithLocalScale(new Vec3(slotScale, slotScale, 1f)),
                RectNodeState.StretchFull.WithPivot(new Vec2(0.5f, 0f)),
            };
        }

        /// <summary>bust 상당의 focus 오프셋 (덤프 실값).</summary>
        private static readonly Vec2 BustOffset = new(0f, 820f);

        private static void AssertVec2(Vec2 actual, Vec2 expected, string what)
        {
            Assert.That(actual.X, Is.EqualTo(expected.X).Within(Eps), $"{what} X — actual={actual}");
            Assert.That(actual.Y, Is.EqualTo(expected.Y).Within(Eps), $"{what} Y — actual={actual}");
        }

        // ── focus 측정 ───────────────────────────────────────────────

        [Test]
        public void focus는_측정_노드_로컬_오프셋을_rig_space로_옮긴_점이다()
        {
            RectNodeState[] chain = RigChain();

            Vec2 focus = SettledFocusMath.FocusPointInRigSpace(chain, Space, BustOffset);

            // 바닥 pivot 사슬이라 측정 노드의 로컬 원점이 무대 바닥(-540).
            // 거기서 오프셋 820 위 = 280.
            AssertVec2(focus, new Vec2(0f, 280f), "기본 자세의 bust focus");
        }

        [Test]
        public void 조상_스케일이_focus_높이를_늘린다()
        {
            Vec2 plain = SettledFocusMath.FocusPointInRigSpace(RigChain(), Space, BustOffset);
            Vec2 scaled = SettledFocusMath.FocusPointInRigSpace(
                RigChain(slotScale: 2f), Space, BustOffset);

            // 바닥에서 재므로 바닥(-540)은 그대로고 높이만 2배: -540 + 820*2 = 1100
            AssertVec2(plain, new Vec2(0f, 280f), "배율 1");
            AssertVec2(scaled, new Vec2(0f, 1100f), "배율 2");
        }

        // ── 초점을 화면 지점에: 명중 ─────────────────────────────────

        [Test]
        public void 푼_배치를_적용하면_focus가_원하는_지점에_온다()
        {
            RectNodeState[] chain = RigChain(movePosition: new Vec2(37f, -12f));
            Vec2 desired = new(-460.8f, 120f);   // 왼쪽 지점 상당 (1920 * 0.24)

            Vec2 solved = SettledFocusMath.SolveFocusPlacement(
                chain, Space, MoveIndex, BustOffset, desired,
                chain[MoveIndex].AnchoredPosition);

            // 푼 값을 적용한 뒤 다시 재면 원하는 지점이어야 한다 — 이것이 "명중"의 정의다.
            RectNodeState[] applied = (RectNodeState[])chain.Clone();
            applied[MoveIndex] = applied[MoveIndex].WithAnchoredPosition(solved);

            AssertVec2(
                SettledFocusMath.FocusPointInRigSpace(applied, Space, BustOffset),
                desired,
                "화면 지점 명중");
        }

        [Test]
        public void 스케일_조상_아래에서도_명중한다()
        {
            // 이동 축이 스케일 조상 아래 있으면 부모 공간 델타가 배율만큼 줄어야 한다.
            // 그 보정이 빠지면 명중이 어긋난다.
            RectNodeState[] chain =
            {
                RectNodeState.StretchFull.WithLocalScale(new Vec3(1.6f, 1.6f, 1f)),
                RectNodeState.StretchFull.WithAnchoredPosition(new Vec2(20f, 0f)),  // 이동 축
                RectNodeState.StretchFull.WithPivot(new Vec2(0.5f, 0f)),
            };

            Vec2 desired = new(300f, -50f);

            Vec2 solved = SettledFocusMath.SolveFocusPlacement(
                chain, Space, 1, BustOffset, desired, chain[1].AnchoredPosition);

            RectNodeState[] applied = (RectNodeState[])chain.Clone();
            applied[1] = applied[1].WithAnchoredPosition(solved);

            AssertVec2(
                SettledFocusMath.FocusPointInRigSpace(applied, Space, BustOffset),
                desired,
                "스케일 조상 아래 명중");
        }

        [Test]
        public void 회전_조상_아래에서도_명중한다()
        {
            RectNodeState[] chain =
            {
                RectNodeState.StretchFull.WithLocalEuler(new Vec3(0f, 0f, 20f)),
                RectNodeState.StretchFull.WithAnchoredPosition(new Vec2(-15f, 8f)),
                RectNodeState.StretchFull.WithPivot(new Vec2(0.5f, 0f)),
            };

            Vec2 desired = new(-200f, 340f);

            Vec2 solved = SettledFocusMath.SolveFocusPlacement(
                chain, Space, 1, BustOffset, desired, chain[1].AnchoredPosition);

            RectNodeState[] applied = (RectNodeState[])chain.Clone();
            applied[1] = applied[1].WithAnchoredPosition(solved);

            AssertVec2(
                SettledFocusMath.FocusPointInRigSpace(applied, Space, BustOffset),
                desired,
                "회전 조상 아래 명중");
        }

        [Test]
        public void 이미_원하는_지점이면_이동이_없다()
        {
            RectNodeState[] chain = RigChain();
            Vec2 current = SettledFocusMath.FocusPointInRigSpace(chain, Space, BustOffset);

            Vec2 solved = SettledFocusMath.SolveFocusPlacement(
                chain, Space, MoveIndex, BustOffset, current, chain[MoveIndex].AnchoredPosition);

            AssertVec2(solved, chain[MoveIndex].AnchoredPosition, "제자리 배치");
        }

        // ── 거부 ─────────────────────────────────────────────────────

        [Test]
        public void 체인_밖_인덱스는_거부한다()
        {
            RectNodeState[] chain = RigChain();

            // "노드가 측정 체인의 조상이 아니다" — 조용히 어긋나는 대신 터진다.
            Assert.Throws<ArgumentOutOfRangeException>(
                () => SettledFocusMath.SolveFocusPlacement(
                    chain, Space, chain.Length, BustOffset, Vec2.Zero, Vec2.Zero));

            Assert.Throws<ArgumentOutOfRangeException>(
                () => SettledFocusMath.SolveFocusPlacement(
                    chain, Space, -1, BustOffset, Vec2.Zero, Vec2.Zero));
        }
    }
}
