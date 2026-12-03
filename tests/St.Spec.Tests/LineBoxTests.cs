using System.Linq;
using Ked.Presentation.Core;
using NUnit.Framework;

namespace Ked.Presentation.Tests
{
    /// <summary>
    /// 줄 태그가 고르는 대사창의 종류(ked-story-tools docs/PLAN.md §2.11) — 런타임의 읽기(DialogueBoxKindParser)와 같아야 한다.
    /// </summary>
    public sealed class LineBoxTests
    {
        [Test]
        public void 번호는_런타임의_종류와_같다()
        {
            // 런타임 DialogueBoxKind — 대본은 이름으로 적고 에셋 · 기록은 번호로 든다.
            Assert.That((int)LineBoxKind.Portrait, Is.EqualTo(0));
            Assert.That((int)LineBoxKind.Caption, Is.EqualTo(2));
            Assert.That((int)LineBoxKind.Thought, Is.EqualTo(6));
            Assert.That((int)LineBoxKind.Messenger, Is.EqualTo(7));
            Assert.That((int)LineBoxKind.Stack, Is.EqualTo(8));
            Assert.That((int)LineBoxKind.Bare, Is.EqualTo(9));
        }

        [TestCase("caption", LineBoxKind.Caption)]
        [TestCase("#bare", LineBoxKind.Bare)]
        [TestCase("stack", LineBoxKind.Stack)]
        [TestCase("thought", LineBoxKind.Thought)]
        [TestCase("portrait", LineBoxKind.Portrait)]
        [TestCase("Caption", LineBoxKind.Caption)]
        [TestCase("box=bare", LineBoxKind.Bare)]
        [TestCase("box:Surface", LineBoxKind.Surface)]
        [TestCase("surface_box", LineBoxKind.Surface)]
        [TestCase("text", LineBoxKind.OnlyText)]
        [TestCase("only_text", LineBoxKind.OnlyText)]
        [TestCase("msg", LineBoxKind.Messenger)]
        [TestCase("msg=system", LineBoxKind.Messenger)]
        [TestCase("msg_now", LineBoxKind.Messenger)]
        [TestCase("msg_room=늦은 밤의 방", LineBoxKind.Messenger)]
        public void 태그가_종류를_고른다(string tag, LineBoxKind expected)
        {
            Assert.That(LineBoxes.TryParse(tag, out LineBoxKind kind), Is.True, tag);
            Assert.That(kind, Is.EqualTo(expected), tag);
        }

        [TestCase("auto=1.8s")]
        [TestCase("0")]
        [TestCase("9")]
        [TestCase("letterbox")]
        [TestCase("")]
        public void 종류가_아닌_태그는_고르지_않는다(string tag)
        {
            Assert.That(LineBoxes.TryParse(tag, out _), Is.False, tag);
        }

        [Test]
        public void 여럿이면_앞에서부터_처음_읽히는_것이다()
        {
            Assert.That(LineBoxes.Resolve(new[] { "auto=1s", "bare", "caption" }), Is.EqualTo(LineBoxKind.Bare));
            Assert.That(LineBoxes.Resolve(new[] { "auto=1s" }), Is.Null);
            Assert.That(LineBoxes.Resolve(null), Is.Null);
        }

        [Test]
        public void 걷힌_letterbox는_무엇으로_바뀌었는지_안다()
        {
            Assert.That(LineBoxes.Retired("letterbox"), Does.Contain("screen_bars").And.Contain("#caption").And.Contain("#bare"));
            Assert.That(LineBoxes.Retired("LetterBox"), Is.Not.Null);
            Assert.That(LineBoxes.Retired("caption"), Is.Null);
        }

        [Test]
        public void 줄_읽기가_꼬리표와_종류를_든다()
        {
            const string yarn =
                "title: A\n---\n" +
                "하린: 하나 #caption #line:t1\n" +
                "나: 둘 #line:t2\n" +
                "점원: 어서 와 #msg_room=늦은 밤의 방 #msg #line:t3\n" +
                "샤통: 넷 #letterbox #line:t4\n" +
                "===\n";

            YarnFileRead read = YarnLineReader.ReadFile(yarn, "a.yarn");

            Assert.That(read.TryGet("t1", out LineRead t1), Is.True);
            Assert.That(t1.Tags, Is.EqualTo(new[] { "caption" }), "#line:은 꼬리표에 들지 않는다");
            Assert.That(t1.Box, Is.EqualTo(LineBoxKind.Caption));
            Assert.That(t1.Problems, Is.Empty);

            Assert.That(read.TryGet("t2", out LineRead t2), Is.True);
            Assert.That(t2.Tags, Is.Empty);
            Assert.That(t2.Box, Is.Null, "꼬리표가 없으면 기본 모양이다");

            Assert.That(read.TryGet("t3", out LineRead t3), Is.True);
            Assert.That(t3.Tags, Is.EqualTo(new[] { "msg_room=늦은 밤의 방", "msg" }), "꼬리표는 #에서만 끊긴다 — 값에 빈칸이 들어간다");
            Assert.That(t3.Box, Is.EqualTo(LineBoxKind.Messenger));

            Assert.That(read.TryGet("t4", out LineRead t4), Is.True);
            Assert.That(t4.Box, Is.Null, "런타임은 걷힌 태그를 버린다 — 기본 모양이다");
            Assert.That(t4.Problems.Single(), Does.StartWith("#letterbox — 줄 태그 #letterbox는 걷혔다"));
        }
    }
}
