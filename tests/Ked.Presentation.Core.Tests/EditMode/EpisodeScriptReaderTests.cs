using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Ked.Presentation.Core;

namespace Ked.Presentation.Tests
{
    /// <summary>
    /// 대본 굽기(EpisodeScriptReader · ScriptBook) — docs/PLAN_runtime-owns-script.md 1단계.
    /// 받는 것(줄 · 바로 실행하는 명령 · 들름 · 에피소드 전체를 감싼 조건)과 받지 않는 것을 가르는지, 줄 ID를 규칙대로 짓는지 본다.
    /// </summary>
    public sealed class EpisodeScriptReaderTests
    {
        private static EpisodeScript ReadOne(string body, string title = "ep01")
        {
            string yarn = $"title: {title}\n---\n{body}\n===\n";
            List<EpisodeScript> episodes = EpisodeScriptReader.Read(yarn, "test.yarn");

            Assert.That(episodes, Has.Count.EqualTo(1));
            return episodes[0];
        }

        [Test]
        public void 줄의_ID_화자_글_꼬리표_앵커를_굽는다()
        {
            EpisodeScript episode = ReadOne(
                "<<at in fade_in s1 18fr>>\n" +
                "<<at start face s1 05>>\n" +
                "레피아: [beat=in/]안녕하세요. #boxfade #line:g001_evl1");

            Assert.That(episode.IsBaked, Is.True, string.Join("\n", episode.Refusals));
            Assert.That(episode.Lines, Has.Count.EqualTo(1));

            EpisodeLine line = episode.Lines[0];

            Assert.That(line.Id, Is.EqualTo("line:g001_evl1"));
            Assert.That(line.HasAuthoredId, Is.True);
            Assert.That(line.Speaker, Is.EqualTo("레피아"));
            Assert.That(line.Body, Is.EqualTo("안녕하세요."));
            Assert.That(line.Tags, Is.EqualTo(new[] { "boxfade" }));

            // 앞 앵커 in · start · end — 명령은 앵커마다.
            LineAnchor pre = line.Anchors.Single(a => a.Kind == LineAnchorKind.Pre);
            LineAnchor start = line.Anchors.Single(a => a.Kind == LineAnchorKind.Start);

            Assert.That(pre.Name, Is.EqualTo("in"));
            Assert.That(pre.Commands.Single().Command.Name, Is.EqualTo("fade_in"));
            Assert.That(start.Commands.Single().Command.Args, Is.EqualTo(new[] { "s1", "05" }));
        }

        [Test]
        public void 화자가_없는_줄은_화자가_빈_글이다()
        {
            EpisodeScript episode = ReadOne("같은 시각 #title #auto=3.00s #line:g008_evl1");

            EpisodeLine line = episode.Lines.Single();

            Assert.That(line.Speaker, Is.EqualTo(string.Empty));
            Assert.That(line.Body, Is.EqualTo("같은 시각"));
            Assert.That(line.Tags, Is.EqualTo(new[] { "title", "auto=3.00s" }));
        }

        [Test]
        public void 태그_없는_줄은_에피소드_이름과_차례로_ID를_짓는다()
        {
            EpisodeScript episode = ReadOne(
                "가: 하나 #line:a01\n" +
                "가: 둘\n" +
                "가: 셋");

            Assert.That(episode.Lines.Select(l => l.Id), Is.EqualTo(new[] { "line:a01", "line:ep01:1", "line:ep01:2" }));
            Assert.That(episode.Lines.Select(l => l.HasAuthoredId), Is.EqualTo(new[] { true, false, false }));
            Assert.That(episode.UntaggedLineCount, Is.EqualTo(2));
            Assert.That(EpisodeScriptReader.GeneratedLineId("ep01", 1), Is.EqualTo("line:ep01:1"));
        }

        [Test]
        public void 바로_실행하는_명령과_들름은_쓴_차례의_칸이다()
        {
            EpisodeScript episode = ReadOne(
                "<<surface_reset>>\n" +
                "가: 하나 #line:a01\n" +
                "<<detour ep01_branch01>>\n" +
                "가: 둘 #line:a02");

            Assert.That(episode.IsBaked, Is.True, string.Join("\n", episode.Refusals));
            Assert.That(episode.Steps.Select(s => s.Kind), Is.EqualTo(new[]
            {
                EpisodeStepKind.Immediate, EpisodeStepKind.Line, EpisodeStepKind.Detour, EpisodeStepKind.Line,
            }));
            Assert.That(episode.Steps[0].Command.Name, Is.EqualTo("surface_reset"));
            Assert.That(episode.Steps[2].DetourTarget, Is.EqualTo("ep01_branch01"));
        }

        [Test]
        public void 에피소드_전체를_감싼_조건은_받는다()
        {
            EpisodeScript episode = ReadOne(
                "<<if stat(\"trust\") >= 1>>\n" +
                "    가: 잠깐. #line:b01\n" +
                "<<endif>>",
                "ep01_branch01");

            Assert.That(episode.IsBaked, Is.True, string.Join("\n", episode.Refusals));
            Assert.That(episode.Condition.Text, Is.EqualTo("stat(\"trust\") >= 1"));
            Assert.That(episode.Condition.IsMet(key => key == "trust" ? 1 : 0), Is.True);
            Assert.That(episode.Condition.IsMet(key => 0), Is.False);
            Assert.That(episode.Steps.Select(s => s.Kind), Is.EqualTo(new[] { EpisodeStepKind.Line }));
        }

        [Test]
        public void 조건은_항을_모두_견준다()
        {
            Assert.That(EpisodeCondition.TryParse("stat(\"a\") >= 3 && stat(\"호감도 (윌로우)\") < 2", out EpisodeCondition condition, out string error), Is.True, error);
            Assert.That(condition.Terms, Has.Count.EqualTo(2));
            Assert.That(condition.Terms[1].Key, Is.EqualTo("호감도 (윌로우)"));

            Dictionary<string, int> stats = new() { ["a"] = 3, ["호감도 (윌로우)"] = 1 };
            Assert.That(condition.IsMet(key => stats[key]), Is.True);

            stats["a"] = 2;
            Assert.That(condition.IsMet(key => stats[key]), Is.False);

            Assert.That(EpisodeCondition.TryParse("stat(\"k\") == -1", out condition, out _), Is.True);
            Assert.That(condition.IsMet(key => -1), Is.True);
            Assert.That(EpisodeCondition.TryParse("stat(\"k\") > 0", out condition, out _) && condition.IsMet(key => 1), Is.True);
            Assert.That(EpisodeCondition.TryParse("stat(\"k\") <= 0", out condition, out _) && condition.IsMet(key => 1), Is.False);
        }

        [Test]
        public void 조건의_true_false는_스탯을_읽지_않는다()
        {
            Assert.That(EpisodeCondition.TryParse("true", out EpisodeCondition yes, out _), Is.True);
            Assert.That(EpisodeCondition.TryParse("false", out EpisodeCondition no, out _), Is.True);
            Assert.That(yes.IsMet(null), Is.True);
            Assert.That(no.IsMet(null), Is.False);
        }

        [Test]
        public void 읽지_못하는_조건의_에피소드는_굽지_않는다()
        {
            Assert.That(EpisodeCondition.TryParse("$trust >= 3", out _, out _), Is.False);
            Assert.That(EpisodeCondition.TryParse("stat(\"a\") >= 3 || stat(\"b\") >= 1", out _, out _), Is.False);
            Assert.That(EpisodeCondition.TryParse("stat(\"a\") != 3", out _, out _), Is.False);
            Assert.That(EpisodeCondition.TryParse("stat(\"a\") >= x", out _, out _), Is.False);

            EpisodeScript episode = ReadOne("<<if visited(\"a\")>>\n    가: 하나 #line:a01\n<<endif>>");
            Assert.That(episode.IsBaked, Is.False);
            Assert.That(episode.Refusals.Single(), Does.Contain("조건을 읽지 못했다"));
        }

        [Test]
        public void 줄_몇_개만_감싼_조건은_받지_않는다()
        {
            EpisodeScript episode = ReadOne(
                "가: 하나 #line:a01\n" +
                "<<if stat(\"trust\") >= 3>>\n" +
                "    가: 둘 #line:a02\n" +
                "<<endif>>");

            Assert.That(episode.IsBaked, Is.False);
            Assert.That(episode.Condition, Is.Null);
            Assert.That(episode.Refusals, Has.Count.EqualTo(2));
        }

        [Test]
        public void elseif와_else도_받지_않는다()
        {
            EpisodeScript episode = ReadOne(
                "<<if stat(\"a\") >= 1>>\n" +
                "    가: 하나 #line:a01\n" +
                "<<elseif stat(\"a\") >= 0>>\n" +
                "    가: 둘 #line:a02\n" +
                "<<endif>>");

            Assert.That(episode.IsBaked, Is.False);
            Assert.That(episode.Refusals.Single(), Does.Contain("elseif"));
        }

        [Test]
        public void 선택지_jump_set_at_없는_무대_명령은_받지_않는다()
        {
            Assert.That(ReadOne("가: 하나 #line:a01\n-> 예\n    가: 둘 #line:a02").IsBaked, Is.False);
            Assert.That(ReadOne("<<jump ep02>>\n가: 하나 #line:a01").IsBaked, Is.False);
            Assert.That(ReadOne("<<set $a = 1>>\n가: 하나 #line:a01").IsBaked, Is.False);
            Assert.That(ReadOne("<<fade_in s1>>\n가: 하나 #line:a01").IsBaked, Is.False);
        }

        [Test]
        public void 붙을_줄이_없는_at은_받지_않는다()
        {
            EpisodeScript episode = ReadOne("가: 하나 #line:a01\n<<at start fade_out s1>>");

            Assert.That(episode.IsBaked, Is.False);
            Assert.That(episode.Refusals.Single(), Does.Contain("<<at>>"));
        }

        [Test]
        public void 글의_역슬래시와_중괄호는_아직_받지_않는다()
        {
            Assert.That(ReadOne("가: 100\\% 맞다 #line:a01").IsBaked, Is.False);
            Assert.That(ReadOne("가: 신뢰 {stat(\"trust\")} #line:a01").IsBaked, Is.False);
        }

        [Test]
        public void 책은_에피소드를_이름으로_줄을_ID로_찾는다()
        {
            ScriptBook book = new();
            book.Add(EpisodeScriptReader.Read(
                "title: ep01\n---\n가: 하나 #line:a01\n<<detour ep01_branch01>>\n===\n" +
                "title: ep01_branch01\n---\n가: 둘 #line:b01\n===\n",
                "test.yarn"));
            book.CheckDetours();

            Assert.That(book.Problems, Is.Empty);
            Assert.That(book.TryGetEpisode("ep01_branch01", out EpisodeScript branch), Is.True);
            Assert.That(branch.Lines.Single().Id, Is.EqualTo("line:b01"));

            Assert.That(book.TryFindLine("line:a01", out EpisodeScript owner, out EpisodeLine line), Is.True);
            Assert.That(owner.Name, Is.EqualTo("ep01"));
            Assert.That(line.Body, Is.EqualTo("하나"));
        }

        [Test]
        public void 없는_에피소드에_들르면_그_에피소드는_굽지_못한다()
        {
            ScriptBook book = new();
            book.Add(EpisodeScriptReader.Read("title: ep01\n---\n가: 하나 #line:a01\n<<detour nowhere>>\n===\n", "test.yarn"));
            book.CheckDetours();

            book.TryGetEpisode("ep01", out EpisodeScript episode);

            Assert.That(episode.IsBaked, Is.False);
            Assert.That(episode.Refusals.Single(), Does.Contain("nowhere"));
        }

        [Test]
        public void 이름과_줄_ID가_겹치면_책의_문제로_적는다()
        {
            ScriptBook book = new();
            book.Add(EpisodeScriptReader.Read("title: ep01\n---\n가: 하나 #line:a01\n===\n", "a.yarn"));
            book.Add(EpisodeScriptReader.Read("title: ep01\n---\n가: 둘 #line:a02\n===\n", "b.yarn"));
            book.Add(EpisodeScriptReader.Read("title: ep02\n---\n가: 셋 #line:a01\n===\n", "c.yarn"));

            Assert.That(book.Episodes, Has.Count.EqualTo(2));
            Assert.That(book.Problems, Has.Count.EqualTo(2));
        }
    }
}
