using Ked.Presentation.Core;
using NUnit.Framework;

namespace Ked.Presentation.Tests
{
    /// <summary>
    /// 컷인 — 폴드의 끝 상태(docs/PLAN_cutin.md §6).
    /// </summary>
    public sealed class CutInTests
    {
        private static StageReducerTuning NewTuning()
            => new()
            {
                BaseResolution = new Vec2(1920f, 1080f),
                ReferenceStageWidth = 1920f,
            };

        private static StageCommand Cmd(string name, params string[] args) => new(name, args, "test.yarn:1");

        private static StageState Fold(params StageCommand[] commands)
        {
            StageReducerTuning tuning = NewTuning();
            return StageReducer.ApplyAll(StageReducer.CreateInitialState(tuning), commands, tuning);
        }

        // ── 폴드 ─────────────────────────────────────────────────────

        [Test]
        public void 열면_무대에_열린_컷인이_남는다()
        {
            StageState state = Fold(Cmd("cutin_open", "stage01", "pink_stars", "-16u", "1.25u", "0.86"));

            Assert.That(state.TryGetCutIn("stage01", out CutInState c), Is.True);
            Assert.That(c.IsOpen, Is.True);
            Assert.That(c.PanelKey, Is.EqualTo("pink_stars"));
            Assert.That(c.Center.X, Is.EqualTo(-640f).Within(1e-3f));
            Assert.That(c.Center.Y, Is.EqualTo(50f).Within(1e-3f));
            Assert.That(c.Scale, Is.EqualTo(0.86f).Within(1e-6f));
            Assert.That(state.Unhandled, Is.Empty);
        }

        [Test]
        public void 폴드는_여닫는_모션을_모른다_끝_상태가_같다()
        {
            StageState pop = Fold(
                Cmd("cutin_open", "stage01", "pink_stars", "-16u", "1.25u", "1.3"),
                Cmd("cutin_close", "stage01"));

            StageState flash = Fold(
                Cmd("cutin_open", "stage01", "pink_stars", "-16u", "1.25u", "1.3", "cutin_flash_in"),
                Cmd("cutin_close", "stage01", "cutin_fade_out"));

            Assert.That(flash.Unhandled.Count, Is.EqualTo(0), "모션 인자는 폴드를 막지 않는다");
            Assert.That(flash.TryGetCutIn("stage01", out CutInState a), Is.True);
            Assert.That(pop.TryGetCutIn("stage01", out CutInState b), Is.True);
            Assert.That(a.ToString(), Is.EqualTo(b.ToString()));
            Assert.That(a.IsOpen, Is.False);
        }

        [Test]
        public void 닫으면_자리는_남고_닫힘이_된다()
        {
            StageState state = Fold(
                Cmd("cutin_open", "stage01", "blue_question", "10u", "0u"),
                Cmd("cutin_close", "stage01"));

            Assert.That(state.TryGetCutIn("stage01", out CutInState c), Is.True);
            Assert.That(c.IsOpen, Is.False);
            Assert.That(c.PanelKey, Is.EqualTo("blue_question"));
            Assert.That(state.Unhandled, Is.Empty);
        }

        [Test]
        public void 무대를_생략하면_stage01이다()
        {
            StageState state = Fold(Cmd("cutin_open", "", "pink_stars"));
            Assert.That(state.TryGetCutIn("stage01", out CutInState c) && c.IsOpen, Is.True);
        }

        [Test]
        public void 본_무대에는_열_수_없다()
        {
            StageState state = Fold(Cmd("cutin_open", "stage00", "pink_stars"));

            Assert.That(state.CutIns, Is.Empty);
            Assert.That(state.Unhandled.Count, Is.EqualTo(1));
            Assert.That(state.Unhandled[0].Reason, Does.Contain("본 무대"));
        }

        [Test]
        public void 열지_않은_무대를_닫으면_Unhandled다()
        {
            StageState state = Fold(Cmd("cutin_close", "stage02"));

            Assert.That(state.Unhandled.Count, Is.EqualTo(1));
            Assert.That(state.Unhandled[0].Reason, Does.Contain("열린 컷인이 없다"));
        }

        [Test]
        public void 판이_없거나_배율이_0이면_Unhandled다()
        {
            Assert.That(Fold(Cmd("cutin_open", "stage01")).Unhandled.Count, Is.EqualTo(1));
            Assert.That(Fold(Cmd("cutin_open", "stage01", "pink_stars", "0u", "0u", "0")).Unhandled.Count, Is.EqualTo(1));
        }

        [Test]
        public void cutin_panel은_열린_컷인의_판만_바꾼다()
        {
            StageState state = Fold(
                Cmd("cutin_open", "stage01", "pink_stars", "-16u", "1.25u", "0.86"),
                Cmd("cutin_panel", "stage01", "blue_question"));

            Assert.That(state.Unhandled, Is.Empty);
            Assert.That(state.TryGetCutIn("stage01", out CutInState c), Is.True);
            Assert.That(c.IsOpen, Is.True);
            Assert.That(c.PanelKey, Is.EqualTo("blue_question"));
            Assert.That(c.Center.X, Is.EqualTo(-640f).Within(1e-3f), "자리는 그대로");
            Assert.That(c.Scale, Is.EqualTo(0.86f).Within(1e-6f), "배율은 그대로");
        }

        [Test]
        public void cutin_panel은_열린_컷인이_없거나_판이_없으면_Unhandled다()
        {
            Assert.That(Fold(Cmd("cutin_panel", "stage01", "blue_question")).Unhandled.Count, Is.EqualTo(1));

            Assert.That(
                Fold(Cmd("cutin_open", "stage01", "pink_stars"), Cmd("cutin_close", "stage01"), Cmd("cutin_panel", "stage01", "blue_question"))
                    .Unhandled.Count,
                Is.EqualTo(1));

            Assert.That(Fold(Cmd("cutin_open", "stage01", "pink_stars"), Cmd("cutin_panel", "stage01")).Unhandled.Count, Is.EqualTo(1));
        }

        // ── 큰 카드(bigcard_open — docs/PLAN_cutin.md §5.2) ─────────────

        [Test]
        public void bigcard_open은_큰_카드를_열고_bigcard_close가_닫는다()
        {
            StageState open = Fold(Cmd("bigcard_open", "card", "o_card_fire", "right"));

            Assert.That(open.Unhandled, Is.Empty);
            Assert.That(open.TryGetCutIn("card", out CutInState c), Is.True);
            Assert.That(c.IsOpen, Is.True);
            Assert.That(c.Shape, Is.EqualTo(CutInShape.BigCardRight));
            Assert.That(c.PanelKey, Is.EqualTo("o_card_fire"));
            Assert.That(c.Center.X, Is.EqualTo(0f), "옮긴 만큼의 생략값은 0");
            Assert.That(c.Scale, Is.EqualTo(1f), "배율의 생략값은 1");

            StageState moved = Fold(Cmd("bigcard_open", "card", "o_card_fire", "left", "2u", "-1u", "0.9"));
            Assert.That(moved.TryGetCutIn("card", out CutInState m), Is.True);
            Assert.That(m.Shape, Is.EqualTo(CutInShape.BigCardLeft));
            Assert.That(m.Center.X, Is.EqualTo(80f).Within(1e-3f));
            Assert.That(m.Center.Y, Is.EqualTo(-40f).Within(1e-3f));
            Assert.That(m.Scale, Is.EqualTo(0.9f).Within(1e-6f));

            StageState closed = Fold(Cmd("bigcard_open", "card", "o_card_fire", "right"), Cmd("bigcard_close", "card"));
            Assert.That(closed.Unhandled, Is.Empty);
            Assert.That(closed.TryGetCutIn("card", out CutInState d), Is.True);
            Assert.That(d.IsOpen, Is.False);
        }

        [Test]
        public void bigcard_open은_바탕이_없거나_쪽을_모르면_Unhandled다()
        {
            Assert.That(Fold(Cmd("bigcard_open", "card")).Unhandled.Count, Is.EqualTo(1));
            Assert.That(Fold(Cmd("bigcard_open", "card", "o_card_fire")).Unhandled.Count, Is.EqualTo(1));
            Assert.That(Fold(Cmd("bigcard_open", "card", "o_card_fire", "middle")).Unhandled.Count, Is.EqualTo(1));
            Assert.That(Fold(Cmd("bigcard_open", "stage00", "o_card_fire", "left")).Unhandled.Count, Is.EqualTo(1));
        }

        [Test]
        public void 컷인은_노드를_만들지_않는다()
        {
            // 창은 무대 루트 바깥이다 — 리그 노드 트리(리그 로컬 값)에 들지 않는다.
            StageState state = Fold(Cmd("cutin_open", "stage01", "pink_stars", "-16u", "1u"), Cmd("cutin_close", "stage01"));
            Assert.That(state.Nodes.Count, Is.EqualTo(0));
        }
    }
}
