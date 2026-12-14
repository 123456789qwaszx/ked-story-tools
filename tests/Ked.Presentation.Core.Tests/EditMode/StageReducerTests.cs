using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Ked.Presentation.Core;

namespace Ked.Presentation.Tests
{
    /// <summary>
    /// 리듀서 폴드 골든.
    ///
    /// 리그는 실제 캐릭터 스키마와 같은 부모 사슬의 합성 22노드다 — 실제 덤프와의
    /// 대조는 UnityParity·등가성 하네스의 일이고, 여기서는 폴드 규율을 고정한다.
    /// 기본값·표적은 전부 브리지 실측에서 왔다(각 테스트 주석).
    /// </summary>
    public sealed class StageReducerTests
    {
        private const float Eps = 1e-3f;

        // 1920 / 48 = 40px. 1u 환산 검증의 기준.
        private const float PixelsPerUnit = 40f;

        // ── 합성 리그 (실제 스키마의 부모 사슬 그대로) ───────────────

        private static Float2Dto F2(float x, float y) => new() { x = x, y = y };
        private static Float3Dto F3(float x, float y, float z) => new() { x = x, y = y, z = z };

        private static RigSchemaNodeDto Node(
            string id, string parent, bool bottomPivot = false, float? canvasGroupAlpha = null)
        {
            return new RigSchemaNodeDto
            {
                id = id,
                parent = parent,
                anchoredPosition = F2(0f, 0f),
                anchorMin = F2(0f, 0f),
                anchorMax = F2(1f, 1f),
                pivot = bottomPivot ? F2(0.5f, 0f) : F2(0.5f, 0.5f),
                sizeDelta = F2(0f, 0f),
                localScale = F3(1f, 1f, 1f),
                localEulerAngles = F3(0f, 0f, 0f),
                measuredRectSize = F2(0f, 0f),
                hasCanvasGroup = canvasGroupAlpha.HasValue,
                canvasGroupAlpha = canvasGroupAlpha ?? 1f,
            };
        }

        private static RigSchemaRigDto CharacterRig()
        {
            return new RigSchemaRigDto
            {
                rigKind = "character",
                sourcePrefab = "",
                nodes = new List<RigSchemaNodeDto>
                {
                    Node("__root", ""),
                    Node("CharFocus_Track", "__root"),
                    Node("CharSlot_Track", "CharFocus_Track"),
                    Node("CharSlot_Move_X", "CharSlot_Track"),
                    Node("CharSlot_Move_Y", "CharSlot_Move_X"),
                    Node("CharFocus_Rotation", "CharSlot_Move_Y", bottomPivot: true),
                    Node("CharFocus_Scale", "CharFocus_Rotation", bottomPivot: true),
                    Node("CharSlot_Rotation", "CharFocus_Scale"),
                    Node("CharSlot_SwayPivot", "CharSlot_Rotation", bottomPivot: true),
                    Node("CharacterPortrait_DepthOffset", "CharSlot_SwayPivot"),
                    Node("CharacterPortrait_DepthScale", "CharacterPortrait_DepthOffset", bottomPivot: true),
                    Node("CharacterPortrait_VisualOffset", "CharacterPortrait_DepthScale", bottomPivot: true),
                    Node("CharacterPortrait_Track", "CharacterPortrait_VisualOffset"),
                    Node("CharacterPortrait_Rotation", "CharacterPortrait_Track"),
                    Node("CharacterPortrait_Track_Move", "CharacterPortrait_Rotation"),
                    Node("CharacterPortrait_SwayPivot", "CharacterPortrait_Track_Move", bottomPivot: true),
                    Node("CharacterPortrait_Shake", "CharacterPortrait_SwayPivot"),
                    Node("CharacterPortrait_ActingScale", "CharacterPortrait_Shake"),
                    Node("CharacterPortrait_Mirror", "CharacterPortrait_ActingScale"),
                    // 실제 스키마: NeedsCanvasGroup + InitialCanvasGroupAlpha = 0.
                    Node("CharacterPortraitSprite_Root", "CharacterPortrait_Mirror", canvasGroupAlpha: 0f),
                    Node("CharacterPortraitSprite_Image", "CharacterPortraitSprite_Root"),
                    Node("EmojiSlot00_Root", "__root", canvasGroupAlpha: 0f),
                },
            };
        }

        private const int RigNodeCount = 22;

        private static StageReducerTuning NewTuning()
        {
            return new StageReducerTuning
            {
                RigSchemas = new RigSchemasFileDto
                {
                    capturedUnderParentSize = F2(1920f, 1080f),
                    rigs = new List<RigSchemaRigDto> { CharacterRig() },
                },
                ReferenceStageWidth = 1920f,
                BaseResolution = new Vec2(1920f, 1080f),
                RoleAnchors = new RoleAnchorTuningBodyDto
                {
                    entries = new List<RoleAnchorEntryDto>
                    {
                        // 실제 덤프의 비기본값 엔트리.
                        new() { key = "tyrant", offset = F2(-30f, -800f), visualScale = 5f },
                    },
                },
                PortraitDimensions = NewPortraitDimensions(),
            };
        }

        /// <summary>
        /// 초상은 원본 픽셀 크기 그대로라 그려지는 폭이 곧 여기 적은 width다.
        /// tyrant는 변형·표정마다 폭이 다르다: **크기가 캐릭터당 하나라는 가정을 깨는 자리**다.
        /// hana만 높이가 부모 rect(1080)와 다르다 — 높이 맞춤이 아니라는 것을 가르는 자리다.
        /// </summary>
        private static PortraitDimensionsFileDto NewPortraitDimensions()
        {
            return new PortraitDimensionsFileDto
            {
                entries = new List<PortraitDimensionDto>
                {
                    new() { character = "tyrant", variant = "a", emotion = "01", width = 620f, height = 1080f },
                    new() { character = "tyrant", variant = "a", emotion = "02", width = 540f, height = 1080f },
                    new() { character = "tyrant", variant = "b", emotion = "01", width = 810f, height = 1080f },
                    new() { character = "parkeunseol", variant = "a", emotion = "01", width = 432f, height = 1080f },
                    new() { character = "hana", variant = "a", emotion = "01", width = 1745f, height = 2170f },
                },
            };
        }

        /// <summary>그려지는 폭 = 그림 노드 rect의 가로(부모 크기 × 앵커 간격 + sizeDelta).</summary>
        private static float PortraitWidthOf(StageState state, string slotKey)
            => state.Nodes.GetRectSize(StageState.NodeKeyOf(slotKey, "CharacterPortraitSprite_Image")).X;

        private static StageCommand Cmd(string name, params string[] args)
            => new(name, args, "test.yarn:1");

        private static StageState Fold(StageReducerTuning tuning, params StageCommand[] commands)
            => StageReducer.ApplyAll(StageReducer.CreateInitialState(tuning), commands, tuning);

        private static StageState Fold(params StageCommand[] commands)
            => Fold(NewTuning(), commands);

        // ── 스폰 ─────────────────────────────────────────────────────

        [Test]
        public void slot은_리그를_prefix_키로_세우고_부착을_기록한다()
        {
            StageState state = Fold(Cmd("slot", "c1"));

            Assert.That(state.HasSlot("c1"), Is.True);
            Assert.That(state.Nodes.Count, Is.EqualTo(RigNodeCount));
            Assert.That(state.Nodes.Contains("c1/__root"), Is.True);
            Assert.That(state.Nodes.GetParentKey("c1/CharSlot_Track"), Is.EqualTo("c1/CharFocus_Track"));

            // 브리지 기본값: stage00 / 처음 깊이 mid(14).
            Assert.That(state.TryGetAttachment("c1", out SlotAttachment attachment), Is.True);
            Assert.That(attachment.StageKey, Is.EqualTo("stage00"));
            Assert.That(state.GetSlotDepth("c1"), Is.EqualTo(DepthLevelLabels.Mid));

            Assert.That(state.Unhandled, Is.Empty);
        }

        [Test]
        public void slot은_둘째_인자의_무대에_붙는다()
        {
            StageState state = Fold(Cmd("slot", "c1", "stage01", "16"));

            state.TryGetAttachment("c1", out SlotAttachment attachment);
            Assert.That(attachment.StageKey, Is.EqualTo("stage01"));
            Assert.That(state.GetSlotDepth("c1"), Is.EqualTo(DepthLevelLabels.Front));
        }

        [Test]
        public void 같은_슬롯_재선언은_리그를_새로_세운다()
        {
            // 런타임 SetupCharRigCommand는 매번 새 리그를 짓고, Register가 옛 리그를 부순다.
            // 노드는 스키마 초기값·α는 스키마 α로 돌아가고, 배역(CastRegistry)은 남는다.
            // (예전 이 테스트는 "재사용한다 — 좌표도 유지"를 고정했다. 런타임과 다른 가정이었다.)
            StageState state = Fold(
                Cmd("slot", "c1"),
                Cmd("cast", "c1", "tyrant"),
                Cmd("place", "c1", "-2u", "0u", "0fr"),
                Cmd("left", "c1", "1u"),
                Cmd("fade_in", "c1"),
                Cmd("slot", "c1", "stage02", "10"));

            Assert.That(state.Nodes.Count, Is.EqualTo(RigNodeCount), "노드가 늘지 않는다 — 같은 키를 덮는다");

            state.TryGetAttachment("c1", out SlotAttachment attachment);
            Assert.That(attachment.StageKey, Is.EqualTo("stage02"));

            Assert.That(state.Nodes.GetState("c1/CharSlot_Track").AnchoredPosition, Is.EqualTo(Vec2.Zero),
                "좌표는 스키마 초기값으로");
            Assert.That(state.Nodes.GetState("c1/CharSlot_Move_X").AnchoredPosition, Is.EqualTo(Vec2.Zero),
                "쌓인 움직임도 — 새 리그다(docs/PLAN_move-axes.md M7)");
            Assert.That(state.Nodes.GetState("c1/CharacterPortraitSprite_Image").SizeDelta, Is.EqualTo(Vec2.Zero),
                "초상 사이징도 새 리그의 값으로");
            Assert.That(state.GetAlpha("c1/CharacterPortraitSprite_Root"), Is.EqualTo(0f),
                "가시성은 스키마 α로 — 새 리그는 숨은 채 선다");
            Assert.That(state.TryGetCharacter("c1", out string character), Is.True);
            Assert.That(character, Is.EqualTo("tyrant"), "배역은 리그가 아니라 CastRegistry 쪽이라 남는다");
        }

        [Test]
        public void 슬롯_둘은_키가_섞이지_않는다()
        {
            StageState state = Fold(
                Cmd("slot", "c1"),
                Cmd("slot", "c2"),
                Cmd("left", "c1", "1u"));

            Assert.That(state.Nodes.Count, Is.EqualTo(RigNodeCount * 2));
            Assert.That(state.Nodes.GetState("c1/CharSlot_Move_X").AnchoredPosition.X,
                Is.EqualTo(-PixelsPerUnit).Within(Eps));
            Assert.That(state.Nodes.GetState("c2/CharSlot_Move_X").AnchoredPosition.X,
                Is.EqualTo(0f).Within(Eps));
        }

        // ── 순수성 ───────────────────────────────────────────────────

        [Test]
        public void Apply는_입력_상태를_바꾸지_않는다()
        {
            StageReducerTuning tuning = NewTuning();
            StageState before = Fold(tuning, Cmd("slot", "c1"));

            Vec2 positionBefore = before.Nodes.GetState("c1/CharSlot_Move_X").AnchoredPosition;
            int unhandledBefore = before.Unhandled.Count;

            StageState after = StageReducer.Apply(before, Cmd("right", "c1", "3u"), tuning);

            Assert.That(before.Nodes.GetState("c1/CharSlot_Move_X").AnchoredPosition, Is.EqualTo(positionBefore));
            Assert.That(before.Unhandled.Count, Is.EqualTo(unhandledBefore));
            Assert.That(after.Nodes.GetState("c1/CharSlot_Move_X").AnchoredPosition.X,
                Is.EqualTo(3f * PixelsPerUnit).Within(Eps));
        }

        // ── 배역·별칭 ────────────────────────────────────────────────

        [Test]
        public void cast와_actor를_거치면_별칭으로_커맨드가_풀린다()
        {
            // 브리지: cast(slot, characterKey, variant="a", emotion="1") / actor(alias, target).
            StageState state = Fold(
                Cmd("slot", "c1"),
                Cmd("cast", "c1", "parkeunseol"),
                Cmd("actor", "@3", "parkeunseol"),
                Cmd("left", "@3", "2u"));

            Assert.That(state.Nodes.GetState("c1/CharSlot_Move_X").AnchoredPosition.X,
                Is.EqualTo(-2f * PixelsPerUnit).Within(Eps));

            // 캐릭터 키로도 풀린다.
            StageState byCharacter = StageReducer.Apply(
                state, Cmd("right", "parkeunseol", "1u"), NewTuning());

            Assert.That(byCharacter.Nodes.GetState("c1/CharSlot_Move_X").AnchoredPosition.X,
                Is.EqualTo(-PixelsPerUnit).Within(Eps));
        }

        [Test]
        public void cast는_배역과_변형을_앉히고_초상_폭까지_접는다()
        {
            // 브리지 팬아웃: 배역 → pose(variant="a") → face(emotion="1" → "01").
            StageState state = Fold(Cmd("slot", "c1"), Cmd("cast", "c1", "tyrant"));

            Assert.That(state.TryGetCharacter("c1", out string character), Is.True);
            Assert.That(character, Is.EqualTo("tyrant"));
            Assert.That(state.GetVariant("c1"), Is.EqualTo("a"));

            Assert.That(PortraitWidthOf(state, "c1"), Is.EqualTo(620f).Within(Eps));
            Assert.That(state.Unhandled, Is.Empty);
        }

        [Test]
        public void cast의_변형_표정_인자가_초상_폭을_고른다()
        {
            StageState state = Fold(
                Cmd("slot", "c1"),
                Cmd("cast", "c1", "tyrant", "b", "1"));

            Assert.That(state.GetVariant("c1"), Is.EqualTo("b"));
            Assert.That(PortraitWidthOf(state, "c1"), Is.EqualTo(810f).Within(Eps));
        }

        [Test]
        public void 초상_치수가_없으면_배역은_접히고_사이징만_기록된다()
        {
            StageReducerTuning tuning = NewTuning();
            tuning.PortraitDimensions = null;

            StageState state = Fold(tuning, Cmd("slot", "c1"), Cmd("cast", "c1", "tyrant"));

            Assert.That(state.TryGetCharacter("c1", out _), Is.True, "배역은 접혔다");
            Assert.That(state.Unhandled.Count, Is.EqualTo(1));
            Assert.That(state.Unhandled[0].Reason, Does.Contain("초상 치수"));
        }

        // ── 초상 축 (변형 · 표정 · 사이징) ───────────────────────────

        [Test]
        public void 초상은_원본_픽셀_크기_그대로_선다()
        {
            // 높이 맞춤을 걷었다(2026-11-09) — 부모 높이(1080)와 다른 그림도 늘이거나 줄이지 않는다.
            // 화면에 서는 크기는 역할 앵커 visualScale이 정한다(CharacterPortrait_VisualOffset).
            StageState state = Fold(Cmd("slot", "c1"), Cmd("cast", "c1", "hana"));

            Vec2 sizeDelta = state.Nodes.GetState("c1/CharacterPortraitSprite_Image").SizeDelta;
            Vec2 rect = state.Nodes.GetRectSize("c1/CharacterPortraitSprite_Image");

            Assert.That(sizeDelta.X, Is.EqualTo(1745f - 1920f).Within(Eps), "그림 크기 − 부모 크기");
            Assert.That(sizeDelta.Y, Is.EqualTo(2170f - 1080f).Within(Eps), "그림 크기 − 부모 크기");
            Assert.That(rect.X, Is.EqualTo(1745f).Within(Eps));
            Assert.That(rect.Y, Is.EqualTo(2170f).Within(Eps));
            Assert.That(state.Unhandled, Is.Empty);
        }

        [Test]
        public void face는_표정마다_폭을_다시_접는다()
        {
            // 브리지: face(target, emotion) — 표정은 상태가 아니라 인자다.
            StageState state = Fold(
                Cmd("slot", "c1"),
                Cmd("cast", "c1", "tyrant"),
                Cmd("face", "c1", "2"));

            Assert.That(PortraitWidthOf(state, "c1"), Is.EqualTo(540f).Within(Eps));

            StageState back = StageReducer.Apply(state, Cmd("face", "c1", "1"), NewTuning());
            Assert.That(PortraitWidthOf(back, "c1"), Is.EqualTo(620f).Within(Eps));
        }

        [Test]
        public void face_swap도_같은_사이징을_탄다()
        {
            StageState state = Fold(
                Cmd("slot", "c1"),
                Cmd("cast", "c1", "tyrant"),
                Cmd("face_swap", "c1", "2", "8fr"));

            Assert.That(PortraitWidthOf(state, "c1"), Is.EqualTo(540f).Within(Eps));
            Assert.That(state.Unhandled, Is.Empty);
        }

        [Test]
        public void pose는_폭을_건드리지_않고_다음_표정_커맨드가_바꾼다()
        {
            // 런타임 실동작: SetPortraitPoseCommandCharR의 스프라이트 교체가 비활성이라
            // pose 시점에는 sizeDelta가 그대로다.
            StageState posed = Fold(
                Cmd("slot", "c1"),
                Cmd("cast", "c1", "tyrant"),
                Cmd("pose", "c1", "b"));

            Assert.That(posed.GetVariant("c1"), Is.EqualTo("b"));
            Assert.That(PortraitWidthOf(posed, "c1"), Is.EqualTo(620f).Within(Eps),
                "pose는 폭을 건드리지 않는다");

            StageState faced = StageReducer.Apply(posed, Cmd("face", "c1", "1"), NewTuning());
            Assert.That(PortraitWidthOf(faced, "c1"), Is.EqualTo(810f).Within(Eps),
                "다음 표정 커맨드가 새 변형으로 다시 고른다");
        }

        [Test]
        public void 재배역은_변형을_비운다()
        {
            // 런타임 CastRegistry.CastCharRig이 새 바인딩을 빈 변형으로 만든다.
            StageState state = Fold(
                Cmd("slot", "c1"),
                Cmd("cast", "c1", "tyrant", "b", "1"),
                Cmd("cast", "c1", "parkeunseol"));

            Assert.That(state.GetVariant("c1"), Is.EqualTo("a"));
            Assert.That(PortraitWidthOf(state, "c1"), Is.EqualTo(432f).Within(Eps));
        }

        [Test]
        public void 없는_표정은_기본_변형_01로_물러선다()
        {
            // PortraitResolver의 폴백 규약: (캐릭터, 'a', "01").
            StageState state = Fold(
                Cmd("slot", "c1"),
                Cmd("cast", "c1", "tyrant", "b", "9"));

            Assert.That(PortraitWidthOf(state, "c1"), Is.EqualTo(620f).Within(Eps));
            Assert.That(state.Unhandled, Is.Empty);
        }

        [Test]
        public void 치수에_없는_캐릭터는_사이징이_Unhandled다()
        {
            StageState state = Fold(Cmd("slot", "c1"), Cmd("cast", "c1", "amber"));

            Assert.That(state.Unhandled.Count, Is.EqualTo(1));
            Assert.That(state.Unhandled[0].Reason, Does.Contain("초상 치수가 없다"));
        }

        [Test]
        public void 배역이_없으면_face는_Unhandled다()
        {
            StageState state = Fold(Cmd("slot", "c1"), Cmd("face", "c1", "2"));

            Assert.That(state.Unhandled.Count, Is.EqualTo(1));
            Assert.That(state.Unhandled[0].Reason, Does.Contain("배역이 없다"));
        }

        // ── 이동 계열 (1u = 기준 폭 / 48) ────────────────────────────

        [Test]
        public void 움직임의_마지막_이징_인자는_폴드에_무해하다()
        {
            // 이징은 경로의 모양만 정한다 — 종점은 그대로다.
            // 지키는 것은 인자 자리다: 이징 토큰이 붙어도 거리를 읽는 인덱스가 밀리면 안 된다.
            StageState plain = Fold(
                Cmd("slot", "c1"), Cmd("left", "c1", "2u", "8fr"), Cmd("up", "c1", "1.5u", "8fr"));

            StageState eased = Fold(
                Cmd("slot", "c1"), Cmd("left", "c1", "2u", "8fr", "InOutSine"), Cmd("up", "c1", "1.5u", "8fr", "InOutSine"));

            Assert.That(eased.Unhandled, Is.Empty);
            Assert.That(PositionOf(eased, "CharSlot_Move_X"), Is.EqualTo(PositionOf(plain, "CharSlot_Move_X")));
            Assert.That(PositionOf(eased, "CharSlot_Move_Y"), Is.EqualTo(PositionOf(plain, "CharSlot_Move_Y")));

            // 1u = 기준 폭 / 48.
            Assert.That(PositionOf(eased, "CharSlot_Move_X"), Is.EqualTo(new Vec2(-80f, 0f)));
            Assert.That(PositionOf(eased, "CharSlot_Move_Y"), Is.EqualTo(new Vec2(0f, 60f)));
        }

        [Test]
        public void 걷은_이름은_Unhandled로_드러난다()
        {
            // 슬롯의 배율 노드를 걷었다(docs/PLAN_rig-layers.md L7) — 그 커맨드도 함께 사라졌다. 남은 대본의 것은 모르는 이름으로 남는다.
            // move_by · slide_in · slide_out도 걷었다 — 별칭을 두지 않는다(docs/PLAN_move-axes.md M4 · M8 · M9).
            // (left · right · up · down은 슬롯의 움직임으로 돌아왔다.)
            StageState state = Fold(
                Cmd("slot", "c1"),
                Cmd("scale_by", "c1", "1.5"), Cmd("scale_reset", "c1"),
                Cmd("move_by", "c1", "1u", "0u"), Cmd("slide_in", "c1", "left", "2u"), Cmd("slide_out", "c1"));

            Assert.That(state.Unhandled.Count, Is.EqualTo(5));
            Assert.That(state.Unhandled.All(u => u.Reason.Contains("이관되지 않은")), Is.True);
        }

        // ── 슬롯의 움직임 — left · right · up · down (docs/PLAN_move-axes.md) ──

        private static Vec2 PositionOf(StageState state, string node, string slotKey = "c1")
            => state.Nodes.GetState(slotKey + "/" + node).AnchoredPosition;

        [Test]
        public void 넷은_제_노드를_상대값으로_쌓는다()
        {
            // 가로는 Move_X, 세로는 Move_Y. 본래 자리(Track)는 place만 놓는다.
            StageState state = Fold(
                Cmd("slot", "c1"),
                Cmd("place", "c1", "2u", "1u", "0fr"),
                Cmd("right", "c1", "3u"),
                Cmd("left", "c1", "1u", "12fr", "Linear"),
                Cmd("up", "c1", "2u"),
                Cmd("down", "c1", "0.5u"));

            Assert.That(state.Unhandled, Is.Empty);
            Assert.That(PositionOf(state, "CharSlot_Track"), Is.EqualTo(new Vec2(80f, 40f)));
            Assert.That(PositionOf(state, "CharSlot_Move_X"), Is.EqualTo(new Vec2(80f, 0f)));
            Assert.That(PositionOf(state, "CharSlot_Move_Y"), Is.EqualTo(new Vec2(0f, 60f)));
        }

        [Test]
        public void 음수_거리는_반대_방향이다()
        {
            StageState negative = Fold(Cmd("slot", "c1"), Cmd("left", "c1", "-2u"), Cmd("down", "c1", "-1u"));
            StageState positive = Fold(Cmd("slot", "c1"), Cmd("right", "c1", "2u"), Cmd("up", "c1", "1u"));

            Assert.That(negative.Unhandled, Is.Empty);
            Assert.That(PositionOf(negative, "CharSlot_Move_X"), Is.EqualTo(PositionOf(positive, "CharSlot_Move_X")));
            Assert.That(PositionOf(negative, "CharSlot_Move_Y"), Is.EqualTo(PositionOf(positive, "CharSlot_Move_Y")));
        }

        [Test]
        public void 거리를_적지_않거나_읽지_못하면_접지_않는다()
        {
            // 거리에는 생략값이 없다 — 파서도 아무것도 내지 않는다.
            StageState state = Fold(Cmd("slot", "c1"), Cmd("left", "c1"), Cmd("up", "c1", "멀리"));

            Assert.That(state.Unhandled.Count, Is.EqualTo(2));
            Assert.That(state.Unhandled.All(u => u.Reason.Contains("거리")), Is.True);
            Assert.That(PositionOf(state, "CharSlot_Move_X"), Is.EqualTo(Vec2.Zero));
            Assert.That(PositionOf(state, "CharSlot_Move_Y"), Is.EqualTo(Vec2.Zero));
        }

        [Test]
        public void move_reset은_움직임만_걷고_본래_자리는_그대로다()
        {
            // M6 — Move_X · _Y만 0으로. 본래 자리(Track)는 place의 것 그대로다.
            StageState moved = Fold(
                Cmd("slot", "c1"),
                Cmd("place", "c1", "2u", "1u", "0fr"),
                Cmd("right", "c1", "3u"),
                Cmd("down", "c1", "1u"));

            StageState reset = StageReducer.Apply(moved, Cmd("move_reset", "c1", "0fr"), NewTuning());

            Assert.That(reset.Unhandled, Is.Empty);
            Assert.That(PositionOf(reset, "CharSlot_Track"), Is.EqualTo(new Vec2(80f, 40f)));
            Assert.That(PositionOf(reset, "CharSlot_Move_X"), Is.EqualTo(Vec2.Zero));
            Assert.That(PositionOf(reset, "CharSlot_Move_Y"), Is.EqualTo(Vec2.Zero));
        }

        [Test]
        public void place는_쌓인_움직임을_걷지_않는다()
        {
            // 커맨드 하나가 한 노드를 놓는다 — 다시 세울 때는 move_reset을 먼저 적는다(M10 · §4.3).
            StageState state = Fold(
                Cmd("slot", "c1"),
                Cmd("right", "c1", "3u"),
                Cmd("place", "c1", "1u", "0u", "0fr"));

            Assert.That(PositionOf(state, "CharSlot_Track"), Is.EqualTo(new Vec2(40f, 0f)));
            Assert.That(PositionOf(state, "CharSlot_Move_X"), Is.EqualTo(new Vec2(120f, 0f)));
        }

        [Test]
        public void 움직임은_기울기와_크기에_곱해지지_않는다()
        {
            // M2 — Move_X · _Y는 포커스 · 슬롯의 회전과 깊이보다 위다. 어느 기울기 · 크기에서도 화면 값 그대로 옮긴다.
            StageCommand[] posed =
            {
                Cmd("slot", "c1"),
                Cmd("depth", "c1", "20"),
                Cmd("rotate_by", "c1", "30"),
                Cmd("focus_rotate", "c1", "-12"),
                Cmd("focus_scale", "c1", "1.5"),
            };

            StageState before = Fold(NewTuningWithDepthLevel(), posed);
            StageState after = StageReducer.ApplyAll(before, new[] { Cmd("right", "c1", "3u"), Cmd("up", "c1", "1u") }, NewTuning());

            Assert.That(after.Unhandled, Is.Empty);

            Vec3 a = before.Nodes.TransformPoint("c1/CharacterPortrait_VisualOffset", Vec3.Zero);
            Vec3 b = after.Nodes.TransformPoint("c1/CharacterPortrait_VisualOffset", Vec3.Zero);

            Assert.That(b.X - a.X, Is.EqualTo(120f).Within(Eps));
            Assert.That(b.Y - a.Y, Is.EqualTo(40f).Within(Eps));
        }

        [Test]
        public void rotate_by는_상대_z_가산이고_rotate_reset은_0이다()
        {
            StageState state = Fold(
                Cmd("slot", "c1"),
                Cmd("rotate_by", "c1", "15"),
                Cmd("rotate_by", "c1", "-40"));

            Assert.That(state.Nodes.GetState("c1/CharSlot_SwayPivot").LocalEulerAngles.Z,
                Is.EqualTo(-25f).Within(Eps));

            StageState reset = StageReducer.Apply(state, Cmd("rotate_reset", "c1"), NewTuning());

            Assert.That(reset.Nodes.GetState("c1/CharSlot_SwayPivot").LocalEulerAngles, Is.EqualTo(Vec3.Zero));
        }

        // ── cast의 역할 앵커 (런타임 파서: cast → pose → face → SetAnchor) ──

        [Test]
        public void role_anchor_튜닝이_없으면_cast가_소리를_낸다()
        {
            StageReducerTuning tuning = NewTuning();
            tuning.RoleAnchors = null;

            StageState state = Fold(tuning, Cmd("slot", "c1"), Cmd("cast", "c1", "tyrant"));

            Assert.That(state.Unhandled.Any(u => u.Reason.Contains("role-anchor")), Is.True,
                "실측 덤프에 비기본값 엔트리(tyrant·Amber)가 있다 — 침묵하면 그 장면이 어긋난다");
        }

        [Test]
        public void cast는_배역_앵커를_입힌다()
        {
            // 런타임 파서가 cast를 SetAnchor까지 팬아웃한다(StageCommandBridge.CharRigSetup.EnqueueCastCharacterSpec).
            // 인물은 이 앵커로 선다.
            StageState state = Fold(Cmd("slot", "c1"), Cmd("cast", "c1", "tyrant"));

            RectNodeState anchor = state.Nodes.GetState("c1/CharacterPortrait_VisualOffset");
            Assert.That(anchor.AnchoredPosition, Is.EqualTo(new Vec2(-30f, -800f)));
            Assert.That(anchor.LocalScale.XY, Is.EqualTo(new Vec2(5f, 5f)));
            Assert.That(state.Unhandled, Is.Empty);
        }

        [Test]
        public void 움직인_뒤의_cast는_연기_축을_되돌린다()
        {
            // 런타임 cast의 SetAnchor는 두 리셋 플래그가 모두 켜진 채 나간다(EnqueueSetAnchorSpecs 기본값).
            // 항목이 없는 캐릭터(parkeunseol)는 앵커가 기본값(0/1)이다.
            StageState state = Fold(
                Cmd("slot", "c1"),
                Cmd("cast", "c1", "tyrant"),
                Cmd("place", "c1", "3u", "0u", "0fr"),
                Cmd("right", "c1", "2u"),
                Cmd("up", "c1", "1u"),
                Cmd("rotate_by", "c1", "20"),   // SwayPivot — cast가 되돌리지 않는 축
                Cmd("char_scale_to", "c1", "2"),
                Cmd("cast", "c1", "parkeunseol"));

            Assert.That(state.Nodes.GetState("c1/CharSlot_Track").AnchoredPosition, Is.EqualTo(Vec2.Zero));
            // 슬롯의 움직임도 본래 자리와 함께 되돌린다(docs/PLAN_move-axes.md M7).
            Assert.That(state.Nodes.GetState("c1/CharSlot_Move_X").AnchoredPosition, Is.EqualTo(Vec2.Zero));
            Assert.That(state.Nodes.GetState("c1/CharSlot_Move_Y").AnchoredPosition, Is.EqualTo(Vec2.Zero));
            Assert.That(state.Nodes.GetState("c1/CharacterPortrait_ActingScale").LocalScale.XY, Is.EqualTo(Vec2.One));
            Assert.That(state.Nodes.GetState("c1/CharSlot_Rotation").LocalEulerAngles, Is.EqualTo(Vec3.Zero));

            // 런타임 실동작: rotate_by의 표적(CharSlot_SwayPivot)은 리셋 목록에 없다.
            Assert.That(state.Nodes.GetState("c1/CharSlot_SwayPivot").LocalEulerAngles.Z,
                Is.EqualTo(20f).Within(Eps));

            RectNodeState anchor = state.Nodes.GetState("c1/CharacterPortrait_VisualOffset");
            Assert.That(anchor.AnchoredPosition, Is.EqualTo(Vec2.Zero));
            Assert.That(anchor.LocalScale.XY, Is.EqualTo(Vec2.One));
            Assert.That(state.Unhandled, Is.Empty);
        }

        [Test]
        public void 역할_앵커_키는_대소문자를_가리지_않고_나중_항목이_이긴다()
        {
            // 런타임 RoleAnchorTuningDBSO: 키를 정규화해(Trim · 소문자) 사전에 덮는다.
            var anchors = new RoleAnchorTuningBodyDto
            {
                entries = new List<RoleAnchorEntryDto>
                {
                    new() { key = "Hana", offset = F2(1f, 2f), visualScale = 0.5f },
                    new() { key = " hana ", offset = F2(3f, 4f), visualScale = 0.25f },
                },
            };

            Assert.That(anchors.TryGet("HANA", "a", out NodeTargets.RoleAnchorTuning tuning), Is.True);
            Assert.That(tuning.Offset, Is.EqualTo(new Vec2(3f, 4f)));
            Assert.That(tuning.VisualScale, Is.EqualTo(0.25f).Within(Eps));
        }

        // ── 옷마다의 앵커 (N3 — docs/PLAN_player.md §7.9) ──
        //
        // 찾는 차례: 그 옷의 항목 → 인물의 항목(옷 칸이 빈 것). 옷이 비면 기본 옷(a).
        // 대본 중간의 pose는 그 옷의 앵커로 다시 선다 — 되돌리기 없이(런타임: pose → SetAnchor(리셋 꺼짐)).

        private static StageReducerTuning NewOutfitTuning()
        {
            StageReducerTuning tuning = NewTuning();

            tuning.RoleAnchors.entries.Add(
                new RoleAnchorEntryDto { key = "tyrant", variant = "b", offset = F2(0f, -600f), visualScale = 4f });

            return tuning;
        }

        [Test]
        public void 옷의_항목이_있으면_그_옷의_앵커를_쓰고_없으면_인물의_앵커를_쓴다()
        {
            RoleAnchorTuningBodyDto anchors = NewOutfitTuning().RoleAnchors;

            Assert.That(anchors.TryGet("tyrant", " B ", out NodeTargets.RoleAnchorTuning b), Is.True);
            Assert.That(b.Offset, Is.EqualTo(new Vec2(0f, -600f)));
            Assert.That(b.VisualScale, Is.EqualTo(4f).Within(Eps));

            Assert.That(anchors.TryGet("tyrant", "c", out NodeTargets.RoleAnchorTuning c), Is.True);
            Assert.That(c.VisualScale, Is.EqualTo(5f).Within(Eps), "옷 항목이 없는 옷은 인물의 값");

            Assert.That(anchors.TryGet("tyrant", "", out NodeTargets.RoleAnchorTuning none), Is.True);
            Assert.That(none.VisualScale, Is.EqualTo(5f).Within(Eps), "옷이 비면 기본 옷(a) — 항목이 없으니 인물의 값");

            Assert.That(anchors.TryGet("nobody", "b", out _), Is.False);
        }

        [Test]
        public void 옷만_적힌_인물은_다른_옷에서_기본값이다()
        {
            var anchors = new RoleAnchorTuningBodyDto
            {
                entries = new List<RoleAnchorEntryDto>
                {
                    new() { key = "hana", variant = "b", offset = F2(1f, 2f), visualScale = 0.5f },
                },
            };

            Assert.That(anchors.TryGet("hana", "a", out NodeTargets.RoleAnchorTuning tuning), Is.False);
            Assert.That(tuning.VisualScale, Is.EqualTo(1f).Within(Eps));
        }

        [Test]
        public void cast는_그_옷의_앵커로_선다()
        {
            StageState state = Fold(NewOutfitTuning(), Cmd("slot", "c1"), Cmd("cast", "c1", "tyrant", "b"));

            RectNodeState anchor = state.Nodes.GetState("c1/CharacterPortrait_VisualOffset");
            Assert.That(anchor.AnchoredPosition, Is.EqualTo(new Vec2(0f, -600f)));
            Assert.That(anchor.LocalScale.XY, Is.EqualTo(new Vec2(4f, 4f)));
            Assert.That(state.Unhandled, Is.Empty);
        }

        [Test]
        public void 대본_중간의_pose는_그_옷의_앵커로_다시_서고_옮긴_것은_남긴다()
        {
            StageReducerTuning tuning = NewOutfitTuning();

            StageState moved = Fold(
                tuning,
                Cmd("slot", "c1"),
                Cmd("cast", "c1", "tyrant"),
                Cmd("place", "c1", "3u", "0u", "0fr"),
                Cmd("right", "c1", "2u"),
                Cmd("char_scale_to", "c1", "2"));

            StageState posed = StageReducer.Apply(moved, Cmd("pose", "c1", "b"), tuning);

            RectNodeState anchor = posed.Nodes.GetState("c1/CharacterPortrait_VisualOffset");
            Assert.That(anchor.AnchoredPosition, Is.EqualTo(new Vec2(0f, -600f)));
            Assert.That(anchor.LocalScale.XY, Is.EqualTo(new Vec2(4f, 4f)));

            foreach (string node in new[] { "CharSlot_Track", "CharSlot_Move_X", "CharSlot_Move_Y" })
            {
                Assert.That(posed.Nodes.GetState("c1/" + node).AnchoredPosition,
                    Is.EqualTo(moved.Nodes.GetState("c1/" + node).AnchoredPosition), node + " — 옮긴 자리는 남는다");
            }

            Assert.That(posed.Nodes.GetState("c1/CharacterPortrait_ActingScale").LocalScale.XY,
                Is.EqualTo(new Vec2(2f, 2f)), "대본이 키운 크기는 남는다");
            Assert.That(posed.Unhandled, Is.Empty);

            // 옷을 되돌리면 인물의 앵커로 돌아온다.
            StageState back = StageReducer.Apply(posed, Cmd("pose", "c1", "a"), tuning);
            Assert.That(back.Nodes.GetState("c1/CharacterPortrait_VisualOffset").AnchoredPosition,
                Is.EqualTo(new Vec2(-30f, -800f)));
        }

        [Test]
        public void 옷_항목이_없는_인물의_pose는_앵커를_바꾸지_않는다()
        {
            // 지금 대본의 모습이 바뀌지 않는다 — 같은 앵커를 다시 놓을 뿐이다.
            StageState cast = Fold(Cmd("slot", "c1"), Cmd("cast", "c1", "tyrant"));
            StageState posed = StageReducer.Apply(cast, Cmd("pose", "c1", "b"), NewTuning());

            Assert.That(posed.Nodes.GetState("c1/CharacterPortrait_VisualOffset").AnchoredPosition,
                Is.EqualTo(cast.Nodes.GetState("c1/CharacterPortrait_VisualOffset").AnchoredPosition));
            Assert.That(posed.Nodes.GetState("c1/CharacterPortrait_VisualOffset").LocalScale,
                Is.EqualTo(cast.Nodes.GetState("c1/CharacterPortrait_VisualOffset").LocalScale));
            Assert.That(posed.Unhandled, Is.Empty);
        }

        // ── 초기 가시성 (첫 리포트의 최대 불일치 클래스) ────────────

        [Test]
        public void 스폰은_덤프의_초기_alpha를_반영한다()
        {
            // 실제 리그에서 초상·오버레이·이모지 루트는 alpha 0으로 태어난다.
            // 기본값 1로 두면 fade_in 전 구간이 전부 어긋난다.
            StageState state = Fold(Cmd("slot", "c1"));

            Assert.That(state.GetAlpha("c1/CharacterPortraitSprite_Root"), Is.EqualTo(0f));
            Assert.That(state.GetAlpha("c1/EmojiSlot00_Root"), Is.EqualTo(0f));

            // CanvasGroup이 없는 노드는 기록하지 않는다 — 기본값 1이 곧 답이다.
            Assert.That(state.GetAlpha("c1/CharSlot_Track"), Is.EqualTo(1f));
            Assert.That(state.GetAlpha("c1/__root"), Is.EqualTo(1f));
        }

        [Test]
        public void hasCanvasGroup이_false면_alpha를_건드리지_않는다()
        {
            // 구덤프 호환: JsonUtility가 없는 필드를 0으로 채우므로 bool 게이트가 필요하다.
            // 게이트 없이 canvasGroupAlpha만 보면 전 노드가 alpha 0이 된다.
            StageReducerTuning tuning = NewTuning();

            foreach (RigSchemaNodeDto node in tuning.RigSchemas.rigs[0].nodes)
            {
                node.hasCanvasGroup = false;
                node.canvasGroupAlpha = 0f;   // 구덤프가 읽히는 모양
            }

            StageState state = Fold(tuning, Cmd("slot", "c1"));

            Assert.That(state.GetAlpha("c1/CharacterPortraitSprite_Root"), Is.EqualTo(1f),
                "게이트가 false면 기본값이 답이다");
        }

        [Test]
        public void fade_in은_초기_alpha_0을_1로_올린다()
        {
            // 스폰 직후 0 → fade_in이 1. 첫 리포트에서 Sprite_Root만 419건이었던 이유다.
            StageState spawned = Fold(Cmd("slot", "c1"));
            Assert.That(spawned.GetAlpha("c1/CharacterPortraitSprite_Root"), Is.EqualTo(0f));

            StageState shown = StageReducer.Apply(spawned, Cmd("fade_in", "c1"), NewTuning());
            Assert.That(shown.GetAlpha("c1/CharacterPortraitSprite_Root"), Is.EqualTo(1f));

            // fade_in이 안 건드리는 이모지 루트는 0 그대로 — 캡처도 0이다.
            Assert.That(shown.GetAlpha("c1/EmojiSlot00_Root"), Is.EqualTo(0f));
        }

        [Test]
        public void fade는_초상_스프라이트_루트의_가시성이다()
        {
            // 브리지 표적: CharacterPortraitSprite_Root.
            StageState state = Fold(
                Cmd("slot", "c1"),
                Cmd("fade_in", "c1"),
                Cmd("fade_out", "c1"));

            Assert.That(state.GetAlpha("c1/CharacterPortraitSprite_Root"), Is.EqualTo(0f));
            Assert.That(state.GetAlpha("c1/__root"), Is.EqualTo(1f), "리그 루트는 그대로");

            StageState back = StageReducer.Apply(state, Cmd("fade_in", "c1"), NewTuning());
            Assert.That(back.GetAlpha("c1/CharacterPortraitSprite_Root"), Is.EqualTo(1f));
        }

        [Test]
        public void fade는_목표_alpha까지_접고_범위_밖은_자른다()
        {
            StageState state = Fold(Cmd("slot", "c1"), Cmd("fade_in", "c1"));

            StageState half = StageReducer.Apply(state, Cmd("fade", "c1", "0.5", "12fr"), NewTuning());
            Assert.That(half.GetAlpha("c1/CharacterPortraitSprite_Root"), Is.EqualTo(0.5f));
            Assert.That(half.GetAlpha("c1/__root"), Is.EqualTo(1f), "리그 루트는 그대로");

            StageState over = StageReducer.Apply(state, Cmd("fade", "c1", "1.5"), NewTuning());
            Assert.That(over.GetAlpha("c1/CharacterPortraitSprite_Root"), Is.EqualTo(1f), "[0,1] 밖은 자른다");
        }

        // ── shot ─────────────────────────────────────────────────────

        [Test]
        public void shot_계열은_샷_축에_접힌다()
        {
            // shot_<축>은 그 축 하나를 절대값으로 놓는다 — 같은 명령을 두 번 적어도 더해지지 않는다.
            StageState state = Fold(
                Cmd("shot_zoom", "3"),
                Cmd("shot_pan", "2u", "-0.5u"),
                Cmd("shot_focus", "6u", "1u"),
                Cmd("shot_track", "1u", "-0.5u"),
                Cmd("shot_track", "1u", "0u"),
                Cmd("shot_dolly", "4"),
                Cmd("shot_roll", "-8"));

            Assert.That(state.Unhandled, Is.Empty);
            Assert.That(state.Shot.Zoom, Is.EqualTo(3f));
            Assert.That(state.Shot.PanInRigSpace, Is.EqualTo(new Vec2(80f, -20f)));
            Assert.That(state.Shot.FocusPointInRigSpace, Is.EqualTo(new Vec2(240f, 40f)), "초점은 무대 좌표의 절대값이다");
            Assert.That(state.Shot.Track, Is.EqualTo(new Vec2(40f, 0f)), "트랙은 절대값이다 — 마지막 것이 남는다");
            Assert.That(state.Shot.Dolly, Is.EqualTo(4f));
            Assert.That(state.Shot.Roll, Is.EqualTo(-8f));

            // 줌과 팬을 나란히 적으면 둘 다 남는다 — 몸은 건드리지 않는다.
            StageState to = StageReducer.Apply(
                StageReducer.Apply(state, Cmd("shot_zoom", "5"), NewTuning()), Cmd("shot_pan", "-2u", "1u"), NewTuning());
            Assert.That(to.Shot.Zoom, Is.EqualTo(5f));
            Assert.That(to.Shot.PanInRigSpace, Is.EqualTo(new Vec2(-80f, 40f)));
            Assert.That(to.Shot.Track, Is.EqualTo(new Vec2(40f, 0f)), "렌즈 명령은 몸을 건드리지 않는다");
            Assert.That(to.Shot.FocusPointInRigSpace, Is.EqualTo(new Vec2(240f, 40f)), "줌 · 팬은 초점을 건드리지 않는다");

            // shot_reset은 렌즈만 — 카메라의 몸과 롤은 그대로다.
            StageState reset = StageReducer.Apply(to, Cmd("shot_reset"), NewTuning());
            Assert.That(reset.Shot.Zoom, Is.EqualTo(0f));
            Assert.That(reset.Shot.PanInRigSpace, Is.EqualTo(Vec2.Zero));
            Assert.That(reset.Shot.FocusPointInRigSpace, Is.EqualTo(Vec2.Zero), "초점도 렌즈다");
            Assert.That(reset.Shot.Track, Is.EqualTo(new Vec2(40f, 0f)));
            Assert.That(reset.Shot.Dolly, Is.EqualTo(4f));
            Assert.That(reset.Shot.Roll, Is.EqualTo(-8f));

            StageState all = StageReducer.Apply(reset, Cmd("shot_reset_all"), NewTuning());
            Assert.That(all.Shot.ToString(), Is.EqualTo(ShotIntentState.Default.ToString()));
        }

        [Test]
        public void shot_계열의_값_인자에는_생략값이_없다()
        {
            // 값이 빠졌거나 읽지 못하면 접지 않고 남긴다 — 뜻 없는 생략값(zoom 1 · x 2.5u)으로 조용히 가지 않는다.
            StageState state = Fold(
                Cmd("shot_zoom"),
                Cmd("shot_zoom", "abc"),
                Cmd("shot_pan", "1u"),
                Cmd("shot_focus", "1u"),
                Cmd("shot_track"),
                Cmd("shot_dolly"),
                Cmd("shot_roll", "x"));

            Assert.That(state.Unhandled.Count, Is.EqualTo(7), string.Join("\n", state.Unhandled));
            Assert.That(state.Shot.ToString(), Is.EqualTo(ShotIntentState.Default.ToString()), "아무것도 접히지 않았다");
        }

        // ── 시간 커맨드 (접을 것이 없다) ─────────────────────────────

        [Test]
        public void pause는_무해하게_접힌다()
        {
            // 무대 상태를 하나도 건드리지 않으므로 Unhandled 작업 목록에 넣지 않는다.
            StageState state = Fold(Cmd("slot", "c1"), Cmd("pause"));

            Assert.That(state.Unhandled, Is.Empty);
        }

        [TestCase("12fr")]
        [TestCase("0.5")]
        public void pause의_시간_토큰도_무해하게_접힌다(string duration)
        {
            StageState state = Fold(Cmd("slot", "c1"), Cmd("pause", duration));

            Assert.That(state.Unhandled, Is.Empty);
        }

        [TestCase("1fr")]
        [TestCase("24fr")]
        [TestCase("48fr")]
        [TestCase("49fr")]
        [TestCase("frame")]
        public void 프레임_별칭은_모르는_이름으로_Unhandled다(string name)
        {
            // <<Nfr>> 별칭은 걷었다(docs/PLAN_line-beat.md D4) — <<pause 12fr>>로 쓴다. 비슷하게 생겼다고 삼키지 않는다.
            StageState state = Fold(Cmd(name));

            Assert.That(state.Unhandled.Count, Is.EqualTo(1));
            Assert.That(state.Unhandled[0].Reason, Does.Contain("이관되지 않은"));
        }

        // ── Unhandled 규율 네 갈래 ───────────────────────────────────

        [Test]
        public void 모르는_커맨드는_출처와_함께_남는다()
        {
            StageState state = Fold(Cmd("bg_show", "room01"));

            Assert.That(state.Unhandled.Count, Is.EqualTo(1));
            Assert.That(state.Unhandled[0].Command.Name, Is.EqualTo("bg_show"));
            Assert.That(state.Unhandled[0].Command.Source, Is.EqualTo("test.yarn:1"));
            Assert.That(state.Unhandled[0].Reason, Does.Contain("이관되지 않은"));
        }

        [Test]
        public void 잘못된_인자는_이유와_함께_남는다()
        {
            StageState state = Fold(
                Cmd("slot", "c1"),
                Cmd("char_scale_to", "c1", "숫자아님"),
                Cmd("place", "c1", "거리아님", "0u"));

            Assert.That(state.Unhandled.Count, Is.EqualTo(2));
            Assert.That(state.Unhandled[0].Reason, Does.Contain("배율"));
            Assert.That(state.Unhandled[1].Reason, Does.Contain("거리 토큰"));

            // 실패한 커맨드는 상태를 바꾸지 않는다.
            Assert.That(state.Nodes.GetState("c1/CharacterPortrait_ActingScale").LocalScale.XY, Is.EqualTo(Vec2.One));
            Assert.That(state.Nodes.GetState("c1/CharSlot_Track").AnchoredPosition, Is.EqualTo(Vec2.Zero));
        }

        [Test]
        public void 미스폰_슬롯은_남는다()
        {
            StageState state = Fold(Cmd("right", "c9", "2u"));

            Assert.That(state.Unhandled.Count, Is.EqualTo(1));
            Assert.That(state.Unhandled[0].Reason, Does.Contain("c9"));
        }

        [Test]
        public void 스키마_없는_tuning으로는_슬롯을_세울_수_없다()
        {
            StageReducerTuning tuning = NewTuning();
            tuning.RigSchemas = null;

            StageState state = Fold(tuning, Cmd("slot", "c1"));

            Assert.That(state.HasSlot("c1"), Is.False);
            Assert.That(state.Unhandled.Count, Is.EqualTo(1));
            Assert.That(state.Unhandled[0].Reason, Does.Contain("리그 스키마"));
        }

        [Test]
        public void 폴드_중_예외는_기록이_되고_이전_상태는_무사하다()
        {
            // VisualOffset이 없는 손상 리그: cast의 앵커 타깃이 트리에서 터진다.
            StageReducerTuning tuning = NewTuning();
            tuning.RigSchemas.rigs[0].nodes.RemoveAll(n => n.id == "CharacterPortrait_VisualOffset");
            tuning.RigSchemas.rigs[0].nodes.RemoveAll(n => n.parent == "CharacterPortrait_VisualOffset");
            tuning.RigSchemas.rigs[0].nodes.RemoveAll(n => n.id.StartsWith("CharacterPortrait_"));
            tuning.RigSchemas.rigs[0].nodes.RemoveAll(n => n.id.StartsWith("CharacterPortraitSprite_"));

            StageState before = Fold(tuning, Cmd("slot", "c1"));
            int unhandledBefore = before.Unhandled.Count;

            StageState after = StageReducer.Apply(before, Cmd("cast", "c1", "tyrant"), tuning);

            Assert.That(after.Unhandled.Count, Is.GreaterThan(unhandledBefore));
            Assert.That(after.Unhandled.Any(u => u.Reason.Contains("폴드 중 예외")), Is.True);

            // 원본(이전 상태)은 무사하다 — Apply가 클론 위에서 돌았다.
            Assert.That(before.Unhandled.Count, Is.EqualTo(unhandledBefore));
        }

        [Test]
        public void 실패한_커맨드도_폴드를_멈추지_않는다()
        {
            // 예외로 폴드가 멈추면 그 뒤 라인을 하나도 판정할 수 없다.
            StageState state = Fold(
                Cmd("slot", "c1"),
                Cmd("모르는커맨드"),
                Cmd("left", "c1", "1u"));

            Assert.That(state.Unhandled.Count, Is.EqualTo(1));
            Assert.That(state.Nodes.GetState("c1/CharSlot_Move_X").AnchoredPosition.X,
                Is.EqualTo(-PixelsPerUnit).Within(Eps));
        }

        // ── motion — 채널마다 마지막 키가 타깃 ─────────────────────

        private static MotionChannel MotionChannelOf(
            string node, MotionChannelKind kind, float duration,
            (float v0, float v1)? x = null, (float v0, float v1)? y = null, (float v0, float v1)? z = null)
        {
            CurveKey[] Keys((float v0, float v1)? c)
                => c.HasValue ? new[] { new CurveKey(0f, c.Value.v0, 0f, 0f), new CurveKey(duration, c.Value.v1, 0f, 0f) } : null;

            return new MotionChannel { Node = node, Kind = kind, X = Keys(x), Y = Keys(y), Z = Keys(z) };
        }

        private static StageReducerTuning TuningWithMotions(params MotionClip[] clips)
        {
            StageReducerTuning tuning = NewTuning();
            tuning.Motions = clips.ToDictionary(c => c.Name, c => c);
            return tuning;
        }

        [Test]
        public void shot_shake는_아무것도_남기지_않는다()
        {
            // 흔들림은 구도 위에 얹혔다가 0으로 돌아온다 — 접을 것이 없다. 못 접는 것(Unhandled)이 아니다.
            MotionClip hit = new()
            {
                Name = "hit", Rig = MotionRules.CameraRig, Duration = 0.3f, End = MotionEnd.Restore,
                Channels = new[] { MotionChannelOf(MotionRules.CameraShakeNode, MotionChannelKind.Position, 0.3f, x: (0f, 0f)) },
            };

            StageReducerTuning tuning = TuningWithMotions(hit);

            StageState before = Fold(tuning, Cmd("shot_track", "2u", "0u"), Cmd("shot_zoom", "3"));
            StageState after = Fold(tuning, Cmd("shot_track", "2u", "0u"), Cmd("shot_zoom", "3"), Cmd("shot_shake", "hit", "1.5"));

            Assert.That(after.Unhandled, Is.Empty);
            Assert.That(after.Shot.ToString(), Is.EqualTo(before.Shot.ToString()), "샷 의도는 그대로다");
        }

        [Test]
        public void 틀_수_없는_shot_shake는_Unhandled로_남는다()
        {
            // 런타임이 틀지 않는 줄이다 — 모르는 이름, 카메라 리그가 아닌 클립, 이름 없음.
            MotionClip nod = new()
            {
                Name = "nod", Rig = MotionRules.CharacterRig, Duration = 0.6f, End = MotionEnd.Restore,
                Channels = new[] { MotionChannelOf("CharacterPortrait_Track_Move", MotionChannelKind.Position, 0.6f, y: (0f, 0f)) },
            };

            StageState state = Fold(TuningWithMotions(nod), Cmd("shot_shake", "nope"), Cmd("shot_shake", "nod"), Cmd("shot_shake"));

            Assert.That(state.Unhandled.Count, Is.EqualTo(3), string.Join("\n", state.Unhandled));
        }

        [Test]
        public void motion은_채널마다_마지막_키를_접는다_mode는_세_번째_인자다_relative는_더하고_absolute는_그_값이다()
        {
            MotionClip walk = new()
            {
                Name = "walk", Rig = "character", Duration = 0.5f, End = MotionEnd.Commit,
                // 걷기: 배치 축 +80. 클립은 mode를 모른다 — 커맨드가 정한다.
                Channels = new[] { MotionChannelOf("CharSlot_Track", MotionChannelKind.Position, 0.5f, x: (0f, 80f)) },
            };

            MotionClip tilt = new()
            {
                Name = "tilt", Rig = "character", Duration = 0.5f, End = MotionEnd.Commit,
                // 기울기: 연기 축 3 → 15도.
                Channels = new[] { MotionChannelOf("CharacterPortrait_SwayPivot", MotionChannelKind.Euler, 0.5f, z: (3f, 15f)) },
            };

            StageReducerTuning tuning = TuningWithMotions(walk, tilt);

            StageState state = Fold(tuning,
                Cmd("slot", "c1"),
                Cmd("place", "c1", "-1u", "0u", "0fr"),         // Track x = -40
                Cmd("char_rotate_to", "c1", "40"),              // SwayPivot z = 40
                Cmd("motion", "c1", "walk"),                    // 생략 = relative
                Cmd("motion", "c1", "walk", "relative"),        // 두 번 — relative는 누적
                Cmd("motion", "c1", "tilt", "absolute"));       // absolute — 시작값이 무엇이든 15

            Assert.That(state.Unhandled, Is.Empty);
            Assert.That(state.Nodes.GetState("c1/CharSlot_Track").AnchoredPosition.X, Is.EqualTo(-40f + 160f).Within(Eps));
            Assert.That(state.Nodes.GetState("c1/CharacterPortrait_SwayPivot").LocalEulerAngles.Z, Is.EqualTo(15f).Within(Eps));

            // 같은 tilt를 relative로 — 지금 15 + 마지막 키 15 = 30. 모르는 mode 낱말은 Unhandled.
            StageState relative = StageReducer.Apply(state, Cmd("motion", "c1", "tilt", "relative"), tuning);
            Assert.That(relative.Nodes.GetState("c1/CharacterPortrait_SwayPivot").LocalEulerAngles.Z, Is.EqualTo(30f).Within(Eps));

            StageState bad = StageReducer.Apply(state, Cmd("motion", "c1", "tilt", "offset"), tuning);
            Assert.That(bad.Unhandled.Count, Is.EqualTo(1));
            StringAssert.Contains("mode", bad.Unhandled[0].Reason);
        }

        [Test]
        public void motion의_세기와_flip은_종점에_들고_길이는_들지_않는다()
        {
            MotionClip walk = new()
            {
                Name = "walk", Rig = "character", Duration = 0.5f, End = MotionEnd.Commit,
                Channels = new[] { MotionChannelOf("CharSlot_Track", MotionChannelKind.Position, 0.5f, x: (0f, 80f)) },
            };

            StageReducerTuning tuning = TuningWithMotions(walk);
            StageState root = Fold(tuning, Cmd("slot", "c1"), Cmd("place", "c1", "0u", "0u", "0fr"));

            float X(params string[] tail)
            {
                string[] args = new string[2 + tail.Length];
                args[0] = "c1";
                args[1] = "walk";
                tail.CopyTo(args, 2);

                StageState after = StageReducer.Apply(root, Cmd("motion", args), tuning);
                Assert.That(after.Unhandled, Is.Empty, string.Join(" ", tail));
                return after.Nodes.GetState("c1/CharSlot_Track").AnchoredPosition.X;
            }

            Assert.That(X(), Is.EqualTo(80f).Within(Eps));
            Assert.That(X("2"), Is.EqualTo(80f).Within(Eps), "길이 배율은 종점에 관여하지 않는다");
            Assert.That(X("1", "0.5"), Is.EqualTo(40f).Within(Eps));
            Assert.That(X("flip"), Is.EqualTo(-80f).Within(Eps));
            Assert.That(X("relative", "flip", "1.5", "0.5"), Is.EqualTo(-40f).Within(Eps));
            Assert.That(X("1", "5"), Is.EqualTo(160f).Within(Eps), "범위 밖의 세기는 재생과 같이 2로 잘라 접는다");

            // 읽지 못하는 것 · absolute에 세기나 flip — 접지 않는다.
            foreach (string[] bad in new[] { new[] { "absolute", "flip" }, new[] { "absolute", "1", "0.5" }, new[] { "1", "x" }, new[] { "1", "1", "flip" } })
            {
                string[] args = new string[2 + bad.Length];
                args[0] = "c1";
                args[1] = "walk";
                bad.CopyTo(args, 2);

                StageState after = StageReducer.Apply(root, Cmd("motion", args), tuning);
                Assert.That(after.Unhandled.Count, Is.EqualTo(1), string.Join(" ", bad));
                Assert.That(after.Nodes.GetState("c1/CharSlot_Track").AnchoredPosition.X, Is.EqualTo(0f).Within(Eps));
            }
        }

        [Test]
        public void restore_모션은_무변이고_relative_배율은_곱셈이다()
        {
            MotionClip nod = new()
            {
                Name = "nod", Rig = "character", Duration = 0.6f, End = MotionEnd.Restore,
                Channels = new[] { MotionChannelOf("CharacterPortrait_Track_Move", MotionChannelKind.Position, 0.6f, y: (0f, -18f)) },
            };

            MotionClip grow = new()
            {
                Name = "grow", Rig = "character", Duration = 0.4f, End = MotionEnd.Commit,
                Channels = new[] { MotionChannelOf("CharacterPortrait_ActingScale", MotionChannelKind.Scale, 0.4f, x: (1f, 1.5f), y: (1f, 1.5f)) },
            };

            StageState scaled = Fold(TuningWithMotions(grow), Cmd("slot", "c1"), Cmd("char_scale_to", "c1", "2"), Cmd("motion", "c1", "grow"));
            Assert.That(scaled.Nodes.GetState("c1/CharacterPortrait_ActingScale").LocalScale.XY, Is.EqualTo(new Vec2(3f, 3f)), "2 × 1.5");

            // restore는 마지막 키가 무엇이든 무변이다 — 재생이 끝에서 시작값을 되쓴다.
            StageState before = Fold(TuningWithMotions(nod), Cmd("slot", "c1"));
            StageState after = StageReducer.Apply(before, Cmd("motion", "c1", "nod", "absolute"), TuningWithMotions(nod));

            Assert.That(after.Unhandled, Is.Empty);
            Assert.That(after.Nodes.GetState("c1/CharacterPortrait_Track_Move").AnchoredPosition,
                Is.EqualTo(before.Nodes.GetState("c1/CharacterPortrait_Track_Move").AnchoredPosition));
        }

        [Test]
        public void 모르는_모션과_없는_노드는_Unhandled이고_반만_접지_않는다()
        {
            MotionClip bad = new()
            {
                Name = "bad", Rig = "character", Duration = 0.5f, End = MotionEnd.Commit,
                Channels = new[]
                {
                    MotionChannelOf("CharSlot_Track", MotionChannelKind.Position, 0.5f, x: (0f, 80f)),
                    MotionChannelOf("NoSuchNode", MotionChannelKind.Position, 0.5f, x: (0f, 80f)),
                },
            };

            StageState state = Fold(TuningWithMotions(bad),
                Cmd("slot", "c1"),
                Cmd("motion", "c1", "unknown"),
                Cmd("motion", "c1", "bad"));

            Assert.That(state.Unhandled.Count, Is.EqualTo(2));
            StringAssert.Contains("모른다", state.Unhandled[0].Reason);
            StringAssert.Contains("NoSuchNode", state.Unhandled[1].Reason);
            Assert.That(state.Nodes.GetState("c1/CharSlot_Track").AnchoredPosition.X, Is.EqualTo(0f), "첫 채널만 접히면 안 된다");

            StageState noTuning = Fold(NewTuning(), Cmd("slot", "c1"), Cmd("motion", "c1", "bad"));
            StringAssert.Contains("motions.json", noTuning.Unhandled[0].Reason);
        }

        // ── 슬롯의 깊이 (docs/PLAN_slot-depth.md) ────────────────────

        // 직선 둘 — 값이 손으로 세어진다: Y = −10 × 레벨, 배율 = 1 + 0.1 × 레벨.
        private static StageReducerTuning NewTuningWithDepthLevel()
        {
            StageReducerTuning tuning = NewTuning();

            // 앵커 둘이면 직선이다.
            tuning.DepthLevel = new DepthLevelTuningDto
            {
                anchors = new List<DepthAnchorDto>
                {
                    new() { depth = 0f, scale = 1f, y = 0f },
                    new() { depth = 20f, scale = 3f, y = -200f },
                },
            };

            return tuning;
        }

        [Test]
        public void 스폰은_깊이의_기본값을_남긴다_인물은_mid_배경은_far()
        {
            StageState state = Fold(Cmd("slot", "c1"), Cmd("bg_spawn", "bg", "room"));

            Assert.That(state.GetSlotDepth("c1"), Is.EqualTo(DepthLevelLabels.Mid));
            Assert.That(state.GetSlotDepth("bg"), Is.EqualTo(DepthLevelLabels.Far));
        }

        [Test]
        public void 스폰의_깊이_칸은_숫자로_처음_깊이를_정한다()
        {
            // 층과 자리 라벨은 걷었다 — slot의 셋째 칸 · bg_spawn의 넷째 칸은 처음 깊이(level 눈금)의 숫자다.
            // 읽지 못하면 생략값(인물 mid · 배경 far)이다. 런타임 StageKeyParser.ParseSlotDepth와 같은 값.
            StageState state = Fold(
                Cmd("slot", "c1", "stage00", "16"),
                Cmd("slot", "c2", "stage00", "0"),
                Cmd("slot", "c3", "stage00", "front"),
                Cmd("bg_spawn", "bg", "room", "stage00", "10"),
                Cmd("bg_spawn", "bg2", "room", "stage00", "far"));

            Assert.That(state.GetSlotDepth("c1"), Is.EqualTo(DepthLevelLabels.Front));
            Assert.That(state.GetSlotDepth("c2"), Is.EqualTo(DepthLevelLabels.Far));
            Assert.That(state.GetSlotDepth("c3"), Is.EqualTo(DepthLevelLabels.Mid), "라벨은 걷었다 — 인물의 생략값");
            Assert.That(state.GetSlotDepth("bg"), Is.EqualTo(DepthLevelLabels.Back));
            Assert.That(state.GetSlotDepth("bg2"), Is.EqualTo(DepthLevelLabels.Far), "라벨은 걷었다 — 배경의 생략값");
        }

        [Test]
        public void depth는_깊이_숫자를_바꾸고_커브의_크기를_놓는다()
        {
            StageReducerTuning tuning = NewTuningWithDepthLevel();

            StageState byDepth = Fold(tuning, Cmd("slot", "c1"), Cmd("depth", "c1", "16"));

            Assert.That(byDepth.Unhandled, Is.Empty);
            Assert.That(byDepth.GetSlotDepth("c1"), Is.EqualTo(16f));
            Assert.That(PositionOf(byDepth, "CharacterPortrait_DepthOffset").Y, Is.EqualTo(-160f).Within(Eps));
        }

        [Test]
        public void 걷은_size는_접지_않는다()
        {
            // size · size_reset은 걷었다(docs/PLAN_slot-depth.md D4 · D5) — 남은 대본은 Unhandled로 드러난다.
            StageReducerTuning tuning = NewTuningWithDepthLevel();

            StageState state = Fold(tuning, Cmd("slot", "c1"), Cmd("size", "c1", "16"), Cmd("size_reset", "c1"));

            Assert.That(state.Unhandled, Has.Count.EqualTo(2));
            Assert.That(state.GetSlotDepth("c1"), Is.EqualTo(DepthLevelLabels.Mid));
        }

        [Test]
        public void depth는_숫자만_받는다()
        {
            StageReducerTuning tuning = NewTuningWithDepthLevel();

            StageState number = Fold(tuning, Cmd("slot", "c1"), Cmd("depth", "c1", "20"));

            Assert.That(number.Unhandled, Is.Empty);
            Assert.That(number.GetSlotDepth("c1"), Is.EqualTo(DepthLevelLabels.Close));

            // 라벨과 x배율은 걷었다(docs/PLAN_slot-depth.md D5 · 2026-12-12) — 접지 않고 소리를 낸다.
            foreach (string token in new[] { "close", "x1.04" })
            {
                StageState rejected = Fold(tuning, Cmd("slot", "c1"), Cmd("depth", "c1", token));

                Assert.That(rejected.Unhandled, Has.Count.EqualTo(1), token);
                Assert.That(rejected.GetSlotDepth("c1"), Is.EqualTo(DepthLevelLabels.Mid), token);
            }
        }

        [Test]
        public void 덮는_화면을_닫으면_그_안의_슬롯이_사라진다()
        {
            StageReducerTuning tuning = NewTuning();

            StageState state = Fold(
                tuning,
                Cmd("slot", "c1"),
                Cmd("slot", "c2", "win"),
                Cmd("slot", "c3", "side"),
                Cmd("cutin_open", "win", "panel_stars"),
                Cmd("cutin_close", "win"));

            Assert.That(state.Unhandled, Is.Empty);
            Assert.That(state.HasSlot("c1"), Is.True, "본 무대의 슬롯은 남는다");
            Assert.That(state.HasSlot("c2"), Is.False, "닫은 컷인의 슬롯은 사라진다");
            Assert.That(state.HasSlot("c3"), Is.True, "다른 화면의 슬롯은 남는다");
            Assert.That(state.TryGetAttachment("c2", out _), Is.False);

            foreach (string key in state.Nodes.Keys)
                Assert.That(key.StartsWith("c2/"), Is.False, $"노드 '{key}'가 남았다");

            StageState closed = Fold(
                tuning,
                Cmd("slot", "c1"),
                Cmd("slot", "c3", "side"),
                Cmd("insert_open", "side", "o_side_r_in"),
                Cmd("insert_close", "side", "o_side_r_out"));

            Assert.That(closed.Unhandled, Is.Empty);
            Assert.That(closed.HasSlot("c1"), Is.True);
            Assert.That(closed.HasSlot("c3"), Is.False, "닫은 인서트의 슬롯은 사라진다");

            // 닫은 뒤 다시 세우면 새 슬롯이다.
            StageState again = Fold(
                tuning,
                Cmd("slot", "c3", "side"),
                Cmd("insert_close", "side", "o_side_r_out"),
                Cmd("slot", "c3", "side"));

            Assert.That(again.HasSlot("c3"), Is.True);

            Assert.That(Fold(tuning, Cmd("insert_close", "stage00", "o_side_r_out")).Unhandled, Has.Count.EqualTo(1), "본 무대는 닫지 않는다");
        }

        [Test]
        public void 슬롯을_다시_세우면_깊이도_기본값으로_돌아간다()
        {
            StageState state = Fold(
                NewTuningWithDepthLevel(),
                Cmd("slot", "c1"),
                Cmd("depth", "c1", "20"),
                Cmd("slot", "c1"));

            Assert.That(state.GetSlotDepth("c1"), Is.EqualTo(DepthLevelLabels.Mid));
        }

        [Test]
        public void level_눈금의_반응_곡선은_인물_범위에서_평평하고_배경_끝은_far_층의_값이다()
        {
            LayerProfileCurve curve = LayerProfileCurve.DefaultByLevel;
            LayerProfile far = FiveLayerSamples.Curve.Evaluate(FiveLayerSamples.Far);

            Assert.That(curve.Evaluate(DepthLevelLabels.Far).PanResponse, Is.EqualTo(far.PanResponse));
            Assert.That(curve.Evaluate(DepthLevelLabels.Far).DollyScaleResponse, Is.EqualTo(far.DollyScaleResponse));

            foreach (float level in new[] { DepthLevelLabels.Back, DepthLevelLabels.Mid, DepthLevelLabels.Front, DepthLevelLabels.Close, 25f })
            {
                LayerProfile profile = curve.Evaluate(level);

                Assert.That(profile.PanResponse, Is.EqualTo(Vec2.Zero), $"level {level}");
                Assert.That(profile.TrackResponse, Is.EqualTo(Vec2.Zero), $"level {level}");
                Assert.That(profile.ZoomScaleResponse, Is.EqualTo(0f), $"level {level}");
                Assert.That(profile.DollyScaleResponse, Is.EqualTo(0f), $"level {level}");
            }
        }

        [Test]
        public void 세기_0은_어느_깊이나_같은_반응이고_세기_1은_곡선_그대로다()
        {
            LayerProfileCurve curve = LayerProfileCurve.DefaultByLevel;

            LayerProfile off = curve.WithStrength(0f).Evaluate(DepthLevelLabels.Far);

            Assert.That(off.PanResponse, Is.EqualTo(Vec2.Zero));
            Assert.That(off.TrackResponse, Is.EqualTo(Vec2.Zero));
            Assert.That(off.FocusSpreadPerZoom, Is.EqualTo(Vec2.Zero));
            Assert.That(off.ZoomScaleResponse, Is.EqualTo(0f));
            Assert.That(off.DollyScaleResponse, Is.EqualTo(0f));

            LayerProfile same = curve.WithStrength(1f).Evaluate(DepthLevelLabels.Far);
            LayerProfile original = curve.Evaluate(DepthLevelLabels.Far);

            Assert.That(same.PanResponse, Is.EqualTo(original.PanResponse));
            Assert.That(same.DollyScaleResponse, Is.EqualTo(original.DollyScaleResponse));

            LayerProfile half = curve.WithStrength(0.5f).Evaluate(DepthLevelLabels.Far);

            Assert.That(half.TrackResponse.X, Is.EqualTo(original.TrackResponse.X * 0.5f).Within(Eps));
        }
    }
}
