using System;
using System.Collections.Generic;
using System.Linq;
using Ked.Presentation.Core;
using NUnit.Framework;

namespace Ked.Presentation.Tests
{
    /// <summary>
    /// 명세 표(ked-story-tools docs/PLAN.md §4.1 · K1) — 표 자체의 모양. 파서 표와의 대조는 StageCommandSpecTableParserTests.
    /// </summary>
    public sealed class StageCommandSpecTableTests
    {
        private static StageCommandSpecTable Table => StageCommandSpecTable.Default;

        private static StageCommandSpec Spec(string name)
        {
            Assert.That(Table.TryGet(name, out StageCommandSpec spec), Is.True, $"<<{name}>>이 표에 없다");
            return spec;
        }

        [Test]
        public void 줄의_구조는_표_밖이다()
        {
            Assert.That(Table.Contains(LineBeatSchedule.AtCommandName), Is.False);
            Assert.That(Table.Contains(LineBeatSchedule.GapCommandName), Is.False);
            Assert.That(Table.Contains("step"), Is.False, "걷은 옛 표기다");
        }

        [Test]
        public void 바로_실행하는_명령을_가린다()
        {
            // 브리지가 쌓지 않고 바로 실행한다 — <<at>>을 붙이지 않는다(2026-11-22 작업공간 이행에서 알게 된 것).
            string[] immediate = Table.All.Where(s => s.Immediate).Select(s => s.Name).ToArray();

            Assert.That(immediate, Is.EquivalentTo(new[] { "surface_layout", "surface_reset" }));
            Assert.That(Table.IsImmediate("surface_layout"), Is.True);
            Assert.That(Table.IsImmediate("place"), Is.False);
            Assert.That(Table.IsImmediate("없는_이름"), Is.False);
            Assert.That(Table.IsImmediate(null), Is.False);
        }

        [Test]
        public void 기다리는_명령은_추출기와_같다()
        {
            foreach (StageCommandSpec spec in Table.All)
                Assert.That(spec.Waits, Is.EqualTo(YarnCommandTextExtractor.IsWaitingCommand(spec.Name)), spec.Name);
        }

        [Test]
        public void 정해진_종류_배정()
        {
            // 소유자가 정한 것(D3)과 리그에서 벗어나게 둔 것만 고정한다 — 나머지는 표가 정본이다.
            Assert.That(Spec("char_visual_dim").Kind, Is.EqualTo(CommandKind.Placement));
            Assert.That(Spec("char_visual").Kind, Is.EqualTo(CommandKind.Placement));
            Assert.That(Spec("fade_in").Kind, Is.EqualTo(CommandKind.Placement));
            Assert.That(Spec("mirror").Kind, Is.EqualTo(CommandKind.Placement));
            Assert.That(Spec("depth").Kind, Is.EqualTo(CommandKind.Placement));
            Assert.That(Spec("shot_shake").Kind, Is.EqualTo(CommandKind.Camera));
            Assert.That(Spec("motion").Kind, Is.EqualTo(CommandKind.Acting));

            // 초상의 얼굴과 감정 아이콘은 연기에서 떼어 제 종류로 둔다(D13).
            Assert.That(Table.OfKind(CommandKind.Expression).Select(s => s.Name), Is.EquivalentTo(new[] { "face", "face_swap" }));
            Assert.That(Table.OfKind(CommandKind.Emoji).Select(s => s.Name), Is.EquivalentTo(new[] { "emoji", "emoji_off" }));
            Assert.That(CommandKinds.All.Where(CommandKinds.IsDirectorKind), Is.EqualTo(new[]
            {
                CommandKind.Camera, CommandKind.Placement, CommandKind.Expression, CommandKind.Acting, CommandKind.Emoji, CommandKind.Screen,
            }));
            Assert.That(Spec("pause").Kind, Is.EqualTo(CommandKind.Time));

            // 시간은 pause 하나다 — 필터에 오르지 않고 뒤 커맨드의 지연으로 보인다.
            Assert.That(Table.OfKind(CommandKind.Time).Select(s => s.Name), Is.EquivalentTo(new[] { "pause" }));
        }

        [Test]
        public void 종류의_이름표는_제_키로_되읽힌다()
        {
            foreach (CommandKind kind in CommandKinds.All)
            {
                Assert.That(CommandKinds.TryParse(CommandKinds.Key(kind), out CommandKind back), Is.True);
                Assert.That(back, Is.EqualTo(kind));
                Assert.That(CommandKinds.Label(kind), Is.Not.Empty);
            }

            foreach (ArgKind kind in ArgKinds.All)
            {
                Assert.That(ArgKinds.TryParse(ArgKinds.Key(kind), out ArgKind back), Is.True);
                Assert.That(back, Is.EqualTo(kind));
            }

            Assert.That(CommandKinds.TryParse("없는_종류", out _), Is.False);
        }

        [Test]
        public void 생략값은_제_갈래로_읽힌다()
        {
            foreach (StageCommandSpec spec in Table.All)
            {
                foreach (CommandArgSpec arg in spec.Args)
                {
                    string where = $"<<{spec.Name}>> {arg.Name}";

                    if (arg.Default != null)
                        Assert.That(arg.Optional, Is.True, where);

                    if (arg.Kind == ArgKind.Name)
                        Assert.That(arg.Catalog, Is.Not.Null.And.Not.Empty, $"{where} — 이름 칸은 어느 목록인지 적는다");

                    if (arg.Kind == ArgKind.Token)
                        Assert.That(arg.Choices, Is.Not.Empty, $"{where} — 토큰 칸은 낱말을 적는다");

                    if (string.IsNullOrEmpty(arg.Default))
                        continue;

                    switch (arg.Kind)
                    {
                        case ArgKind.Duration:
                            Assert.That(DurationToken.TryParseSeconds(arg.Default, out _), Is.True, where);
                            break;

                        case ArgKind.Distance:
                            Assert.That(UnitToken.TryParseSignedPixels(arg.Default, UnitToken.DefaultReferenceStageWidth, out _), Is.True, where);
                            break;

                        case ArgKind.Angle:
                        case ArgKind.Scale:
                        case ArgKind.Level:
                        case ArgKind.Number:
                            Assert.That(NumberToken.TryParseFloat(arg.Default, out _), Is.True, where);
                            break;

                        case ArgKind.Token:
                            Assert.That(arg.Choices, Does.Contain(arg.Default), where);
                            break;
                    }
                }
            }
        }

        [Test]
        public void 슬롯의_움직임_넷은_자리와_구도이고_거리를_꼭_적는다()
        {
            // docs/PLAN_move-axes.md §4 — 슬롯 · 거리 · 길이(0.4s) · 이징.
            foreach (string name in new[] { "left", "right", "up", "down" })
            {
                StageCommandSpec spec = Spec(name);

                Assert.That(spec.Kind, Is.EqualTo(CommandKind.Placement), name);
                Assert.That(spec.Args.Select(a => a.Name), Is.EqualTo(new[] { "slot", "distance", "duration", "ease" }), name);
                Assert.That(spec.Args[1].Kind, Is.EqualTo(ArgKind.Distance), name);
                Assert.That(spec.Args[1].Default, Is.Null, name + " — 거리에는 생략값이 없다");
                Assert.That(spec.Args[2].Default, Is.EqualTo("0.4s"), name);
                Assert.That(spec.DurationArgIndex, Is.EqualTo(2), name);
            }
        }

        [Test]
        public void 길이_칸의_자리()
        {
            Assert.That(Spec("place").DurationArgIndex, Is.EqualTo(3));
            Assert.That(Spec("depth").DurationArgIndex, Is.EqualTo(2));
            Assert.That(Spec("pause").DurationArgIndex, Is.EqualTo(0));
            Assert.That(Spec("motion").DurationArgIndex, Is.EqualTo(-1), "모션의 길이는 대본에 없다");
            Assert.That(Spec("face").DurationArgIndex, Is.EqualTo(-1));
        }

        [Test]
        public void motion의_칸은_낱말_둘이_앞이고_배율_둘에_범위가_있다()
        {
            StageCommandSpec motion = Spec("motion");

            Assert.That(motion.Args.Select(a => a.Name), Is.EqualTo(new[] { "slot", "motion", "mode", "flip", "length", "strength" }));
            Assert.That(motion.Args.Select(a => a.Flag), Is.EqualTo(new[] { false, false, true, true, false, false }));
            Assert.That(motion.Args.Select(a => a.Default), Is.EqualTo(new[] { null, null, null, null, "1", "1" }));
            Assert.That(motion.Args[2].Choices, Is.EqualTo(new[] { MotionModeToken.Relative, MotionModeToken.Absolute }));
            Assert.That(motion.Args[3].Choices, Is.EqualTo(new[] { MotionPlayToken.Flip }));

            foreach (CommandArgSpec scale in new[] { motion.Args[4], motion.Args[5] })
            {
                Assert.That(scale.Kind, Is.EqualTo(ArgKind.Scale));
                Assert.That(scale.Min, Is.EqualTo(MotionPlay.MinScale));
                Assert.That(scale.Max, Is.EqualTo(MotionPlay.MaxScale));
            }

            Assert.That(Spec("face_swap").Args.All(a => a.Min == null && a.Max == null), Is.True, "범위를 정하지 않은 칸은 null이다");

            // 칸에 맞추기 — 파서(MotionPlayToken)와 같은 차례로 읽힌다.
            string[] Tokens(params string[] args)
            {
                List<string> problems = new();
                List<BoundArg> bound = motion.Bind(args, problems);
                Assert.That(problems, Is.Empty, string.Join(" ", args));
                return bound.Select(b => b.Token).ToArray();
            }

            Assert.That(Tokens("s1", "nod"), Is.EqualTo(new[] { "s1", "nod", null, null, null, null }));
            Assert.That(Tokens("s1", "nod", "absolute"), Is.EqualTo(new[] { "s1", "nod", "absolute", null, null, null }));
            Assert.That(Tokens("s1", "nod", "1.2"), Is.EqualTo(new[] { "s1", "nod", null, null, "1.2", null }));
            Assert.That(Tokens("s1", "nod", "flip", "1.2", "0.8"), Is.EqualTo(new[] { "s1", "nod", null, "flip", "1.2", "0.8" }));
            Assert.That(Tokens("s1", "nod", "relative", "flip", "1.5"), Is.EqualTo(new[] { "s1", "nod", "relative", "flip", "1.5", null }));
        }

        [Test]
        public void 슬라이더의_범위는_수로_읽는_칸에만_있고_생략값을_품는다()
        {
            int ranged = 0;

            foreach (StageCommandSpec spec in Table.All)
            {
                foreach (CommandArgSpec arg in spec.Args)
                {
                    if (arg.Min == null)
                        continue;

                    ranged++;
                    Assert.That(arg.Kind, Is.AnyOf(ArgKind.Distance, ArgKind.Angle, ArgKind.Scale, ArgKind.Number, ArgKind.Level), $"<<{spec.Name}>> {arg.Name}");
                    Assert.That(arg.Choices, Is.Empty, $"<<{spec.Name}>> {arg.Name}");

                    // 생략값은 범위 안이다 — 적지 않은 칸의 손잡이가 설 자리다. 단위(u)는 떼고 견준다.
                    if (!string.IsNullOrEmpty(arg.Default))
                    {
                        Assert.That(NumberToken.TryParseFloat(arg.Default.TrimEnd('u'), out float fallback), Is.True, $"<<{spec.Name}>> {arg.Name}");
                        Assert.That(fallback, Is.InRange(arg.Min.Value, arg.Max.Value), $"<<{spec.Name}>> {arg.Name}");
                    }
                }
            }

            Assert.That(ranged, Is.GreaterThan(20));

            // 몇 곳을 값으로 못 박는다 — 자리 · 움직임 · 불투명도 · 카메라.
            Assert.That((Spec("place").Args[1].Min, Spec("place").Args[1].Max), Is.EqualTo((-24f, 24f)));
            Assert.That((Spec("left").Args[1].Min, Spec("left").Args[1].Max), Is.EqualTo((0f, 16f)));
            Assert.That((Spec("fade").Args[1].Min, Spec("fade").Args[1].Max), Is.EqualTo((0f, 1f)));
            Assert.That((Spec("shot_dolly").Args[0].Min, Spec("shot_dolly").Args[0].Max), Is.EqualTo((-2f, 12f)));
            Assert.That(Spec("left").Args[1].Default, Is.Null, "범위를 적어도 거리에는 생략값이 없다");
            Assert.That(Spec("left").Args[1].Optional, Is.False);
            Assert.That(Spec("place").Args.Skip(3).All(a => a.Min == null), Is.True, "길이 · 이징에는 범위가 없다");
        }

        [Test]
        public void 범위는_내보낸_표를_읽어도_남는다()
        {
            List<string> problems = new();
            StageCommandSpecTable back = CommandSpecsFile.FromDto(CommandSpecsFile.ToDto(Table), problems);

            Assert.That(problems, Is.Empty);
            Assert.That(back.TryGet("motion", out StageCommandSpec motion), Is.True);
            Assert.That(motion.Args[4].Min, Is.EqualTo(MotionPlay.MinScale));
            Assert.That(motion.Args[4].Max, Is.EqualTo(MotionPlay.MaxScale));
            Assert.That(motion.Args[0].Min, Is.Null);

            Assert.That(() => new CommandArgSpec("a", "a", ArgKind.Scale, min: 1f), Throws.ArgumentException, "최소 · 최대는 함께 적는다");
            Assert.That(() => new CommandArgSpec("a", "a", ArgKind.Scale, min: 2f, max: 1f), Throws.ArgumentException);
        }

        [Test]
        public void 인자를_칸에_맞춘다()
        {
            List<string> problems = new();
            List<BoundArg> bound = Spec("place").Bind(new[] { "s1", "120u", "", "0.4s" }, problems);

            Assert.That(problems, Is.Empty);
            Assert.That(bound.Select(b => b.Spec.Name), Is.EqualTo(new[] { "slot", "x", "y", "duration", "ease" }));
            Assert.That(bound.Select(b => b.Token), Is.EqualTo(new[] { "s1", "120u", null, "0.4s", null }));
            Assert.That(bound.Select(b => b.Value), Is.EqualTo(new[] { "s1", "120u", "0u", "0.4s", "" }));
            Assert.That(bound.Select(b => b.Index), Is.EqualTo(new[] { 0, 1, -1, 3, -1 }));
            Assert.That(bound[2].Written, Is.False, "빈 글은 적지 않은 것이다");
        }

        [Test]
        public void 깊이는_숫자이고_무대_암전은_세기부터_쓴다()
        {
            Assert.That(Table.Contains("size"), Is.False);
            Assert.That(Table.Contains("size_reset"), Is.False);
            Assert.That(Spec("depth").Args.Select(a => a.Name), Is.EqualTo(new[] { "slot", "level", "duration", "ease" }));
            Assert.That(Spec("depth").Args[2].Default, Is.EqualTo("13fr"));
            Assert.That(Spec("stage_dim").Args.Select(a => a.Name), Is.EqualTo(new[] { "amount", "duration", "ease", "stage" }));
            Assert.That(Spec("stage_dim").DurationArgIndex, Is.EqualTo(1));
        }

        [TestCase("slot", 2, "14")]
        [TestCase("bg_spawn", 3, "0")]
        [TestCase("depth", 1, null)]
        public void 깊이의_자리와_생략값(string name, int index, string fallback)
        {
            CommandArgSpec level = Spec(name).Args[index];
            Assert.That(level.Kind, Is.EqualTo(ArgKind.Level));
            Assert.That(level.Optional, Is.EqualTo(fallback != null));
            Assert.That(level.Default, Is.EqualTo(fallback));
            Assert.That(level.Min, Is.EqualTo(0));
            Assert.That(level.Max, Is.EqualTo(20));
        }

        [Test]
        public void 칸보다_많은_인자는_적어_둔다()
        {
            List<string> problems = new();
            Spec("fade_in").Bind(new[] { "s1", "12fr", "남는_것" }, problems);

            Assert.That(problems, Has.Count.EqualTo(1));
        }

        [Test]
        public void 어휘를_덧붙인_새_표를_만든다()
        {
            StageCommandSpec panel = new(
                "probe_panel", CommandKind.Screen, "지어낸 화면 명령",
                new[] { new CommandArgSpec("stage", "무대", ArgKind.Name, "stage01", catalog: "stage") });
            StageCommandSpec now = new("probe_now", CommandKind.Setup, "지어낸 바로 실행하는 명령", immediate: true);

            StageCommandSpecTable more = Table.With(new[] { panel, now });

            Assert.That(more.All.Count, Is.EqualTo(Table.All.Count + 2));
            Assert.That(more.IsImmediate("probe_now"), Is.True);
            Assert.That(Table.Contains("probe_panel"), Is.False, "본래 표는 바뀌지 않는다");

            // 같은 이름을 조용히 덮지 않는다.
            Assert.Throws<ArgumentException>(() => Table.With(new[] { new StageCommandSpec("place", CommandKind.Screen, "") }));
        }

        [Test]
        public void 띠는_화면이고_기다리지_않는다()
        {
            // 런타임 커맨드 표: screen_bars {시간=0s} {위=0.124} {아래=0.124} {이징} · screen_bars_clear {시간=0s} {이징}(2026-12-03).
            StageCommandSpec bars = Spec("screen_bars");

            Assert.That(bars.Kind, Is.EqualTo(CommandKind.Screen));
            Assert.That(bars.Waits, Is.False, "덮개와 달리 뒤 커맨드를 붙잡지 않는다");
            Assert.That(bars.Args.Select(a => a.Name), Is.EqualTo(new[] { "duration", "top", "bottom", "ease" }));
            Assert.That(bars.Args.Select(a => a.Default), Is.EqualTo(new[] { "0s", "0.124", "0.124", "" }));
            Assert.That((bars.Args[1].Min, bars.Args[1].Max), Is.EqualTo((0f, 1f)), "높이는 화면 높이에 대한 비다");
            Assert.That((bars.Args[2].Min, bars.Args[2].Max), Is.EqualTo((0f, 1f)));

            StageCommandSpec clear = Spec("screen_bars_clear");
            Assert.That(clear.Kind, Is.EqualTo(CommandKind.Screen));
            Assert.That(clear.Args.Select(a => a.Name), Is.EqualTo(new[] { "duration", "ease" }));
            Assert.That(clear.Args[0].Default, Is.EqualTo("0s"));
        }

        [Test]
        public void 큰_카드와_컷인_판은_화면이다()
        {
            // 런타임 커맨드 표: bigcard_open {무대=stage01} {바탕} {left|right} {x=0u} {y=0u} {배율=1} · bigcard_close {무대=stage01}
            // · cutin_panel {무대=stage01} {판}(2026-12-03 — 포크에서 공개 런타임으로 왔다).
            StageCommandSpec open = Spec("bigcard_open");

            Assert.That(open.Kind, Is.EqualTo(CommandKind.Screen));
            Assert.That(open.Args.Select(a => a.Name), Is.EqualTo(new[] { "stage", "background", "side", "x", "y", "scale" }));
            Assert.That(open.Args.Select(a => a.Default), Is.EqualTo(new[] { "stage01", null, null, "0u", "0u", "1" }));
            Assert.That(open.Args[1].Catalog, Is.EqualTo("background"), "바탕은 배경 그림의 목록에서 고른다");
            Assert.That(open.Args[2].Choices, Is.EqualTo(new[] { "left", "right" }));
            Assert.That(open.Args[2].Optional, Is.False, "쪽에는 생략값이 없다");

            Assert.That(Spec("bigcard_close").Args.Select(a => a.Name), Is.EqualTo(new[] { "stage" }));
            Assert.That(Spec("bigcard_close").Kind, Is.EqualTo(CommandKind.Screen));

            StageCommandSpec panel = Spec("cutin_panel");
            Assert.That(panel.Kind, Is.EqualTo(CommandKind.Screen));
            Assert.That(panel.Args.Select(a => a.Name), Is.EqualTo(new[] { "stage", "panel" }));

            // 메신저 구간의 명령은 걷혔다 — 메신저 줄은 줄 태그(#msg …)가 고른다.
            Assert.That(Table.Contains("messenger_open"), Is.False);
            Assert.That(Table.Contains("messenger_close"), Is.False);
        }

        [Test]
        public void 내보낸_표를_되읽으면_같다()
        {
            CommandSpecsFileDto dto = CommandSpecsFile.ToDto(Table);

            Assert.That(dto.schema, Is.EqualTo(CommandSpecsFile.Schema));
            Assert.That(dto.lineStructure, Is.EqualTo(new[] { "at", "gap" }));
            Assert.That(dto.kinds.Count, Is.EqualTo(CommandKinds.All.Length));

            List<string> problems = new();
            StageCommandSpecTable back = CommandSpecsFile.FromDto(dto, problems);

            Assert.That(problems, Is.Empty);
            Assert.That(back.All.Count, Is.EqualTo(Table.All.Count));

            for (int i = 0; i < Table.All.Count; i++)
            {
                StageCommandSpec a = Table.All[i];
                StageCommandSpec b = back.All[i];

                Assert.That(b.Name, Is.EqualTo(a.Name));
                Assert.That(b.Kind, Is.EqualTo(a.Kind), a.Name);
                Assert.That(b.Summary, Is.EqualTo(a.Summary), a.Name);
                Assert.That(b.Waits, Is.EqualTo(a.Waits), a.Name);
                Assert.That(b.Immediate, Is.EqualTo(a.Immediate), a.Name);
                Assert.That(b.Args.Count, Is.EqualTo(a.Args.Count), a.Name);

                for (int k = 0; k < a.Args.Count; k++)
                {
                    string where = $"<<{a.Name}>> {a.Args[k].Name}";

                    Assert.That(b.Args[k].Name, Is.EqualTo(a.Args[k].Name), where);
                    Assert.That(b.Args[k].Label, Is.EqualTo(a.Args[k].Label), where);
                    Assert.That(b.Args[k].Kind, Is.EqualTo(a.Args[k].Kind), where);
                    Assert.That(b.Args[k].Default, Is.EqualTo(a.Args[k].Default), where + " — 없다(null)와 비워 둔다(\"\")가 갈려야 한다");
                    Assert.That(b.Args[k].Optional, Is.EqualTo(a.Args[k].Optional), where);
                    Assert.That(b.Args[k].Flag, Is.EqualTo(a.Args[k].Flag), where);
                    Assert.That(b.Args[k].Catalog, Is.EqualTo(a.Args[k].Catalog), where);
                    Assert.That(b.Args[k].Choices, Is.EqualTo(a.Args[k].Choices), where);
                    Assert.That(b.Args[k].Note, Is.EqualTo(a.Args[k].Note), where);
                }
            }
        }

        [Test]
        public void 되읽을_때_모르는_종류는_건너뛰고_적는다()
        {
            CommandSpecsFileDto dto = new()
            {
                schema = CommandSpecsFile.Schema,
                commands = new List<CommandSpecDto>
                {
                    new() { name = "ok", kind = "camera" },
                    new() { name = "bad", kind = "없는_종류" },
                    new() { name = "ok", kind = "screen" },
                    new() { name = "bad_arg", kind = "camera", args = new List<CommandArgDto> { new() { name = "a", kind = "없는_갈래" } } },
                },
            };

            List<string> problems = new();
            StageCommandSpecTable table = CommandSpecsFile.FromDto(dto, problems);

            Assert.That(table.All.Select(s => s.Name), Is.EqualTo(new[] { "ok" }));
            Assert.That(table.All[0].Kind, Is.EqualTo(CommandKind.Camera), "겹치면 앞의 것");
            Assert.That(problems, Has.Count.EqualTo(3));
        }
    }
}
