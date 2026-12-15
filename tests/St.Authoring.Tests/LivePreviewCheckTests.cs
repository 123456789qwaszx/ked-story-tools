using System.Text.Json;
using LivePreviewCheck;

namespace St.Authoring.Tests;

public class LivePreviewCheckTests
{
    private static (PlayerReport Report, Sample[] Samples) Fixture()
    {
        var samples = Enumerable.Range(1, SeekWorkload.BeforeMeasurement + SeekWorkload.Measured)
            .Append(SeekWorkload.FinalId)
            .Select(i => new Sample(i, i <= 7 ? SeekWorkload.Positions[i - 1] : 400000, Math.Min(i, 3), 10))
            .ToArray();
        var frames = samples.Select((s, i) => new Frame(s.Id, SeekWorkload.DemoLine, s.AtUs, s.Revision, i + 1,
            4, s.Id > 3, false, false, s.AtUs == 0 ? 1 : 8, 1000, 500, s.Id <= 3 ? -1 : 0,
            s.AtUs == 0 ? 0 : 3000)).ToArray();
        return (new PlayerReport("6000.3.16f1", "WindowsPlayer", "test", frames, false, false, 0), samples);
    }

    [Fact]
    public void 반복_지연에서_시작과_예열과_드래그를_제외하고_빠진_응답을_잡는다()
    {
        var (_, samples) = Fixture();
        for (int i = 0; i < samples.Length; i++)
            samples[i] = samples[i] with { AckMs = i < SeekWorkload.BeforeMeasurement || i == samples.Length - 1
                ? 9999 : i - SeekWorkload.BeforeMeasurement + 1 };
        Assert.Equal(new Latency(50.5, 95), SeekWorkload.RepeatLatency(samples));
        Assert.Throws<InvalidDataException>(() => SeekWorkload.RepeatLatency(samples[..^1]));
        int start = SeekWorkload.BeforeMeasurement;
        var first = samples[start];
        samples[start] = first with { Revision = 4 };
        Assert.Throws<InvalidDataException>(() => SeekWorkload.RepeatLatency(samples));
        samples[start] = first with { Id = first.Id + 1 };
        Assert.Throws<InvalidDataException>(() => SeekWorkload.RepeatLatency(samples));
    }

    [Fact]
    public void CaptureAndRoundTripUseTheSameIdAndTime()
    {
        var (report, samples) = Fixture();
        string json = JsonSerializer.Serialize(report, CheckReport.Json);
        var read = JsonSerializer.Deserialize<PlayerReport>(json, CheckReport.Json)!;
        Assert.Empty(CheckReport.Inspect(read, samples));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PlayerReport>("{}", CheckReport.Json));
        Assert.NotEmpty(CheckReport.Inspect(report with { Platform = "NoUnity" }, samples));
        Assert.NotEmpty(CheckReport.Inspect(report with { Frames = report.Frames[..^1] }, samples));
        Assert.NotEmpty(CheckReport.Inspect(report with { PreviewActive = true }, samples));
        Assert.NotEmpty(CheckReport.Inspect(report with { TweensActive = true }, samples));
        Assert.NotEmpty(CheckReport.Inspect(report with { Problems = 1 }, samples));
    }

    [Fact]
    public void RejectWrongStateAndFramesEvenIfTheSocketAcknowledgedEverything()
    {
        var (report, samples) = Fixture();
        Frame f = report.Frames[3];
        foreach (Frame invalid in new[]
        {
            f with { Reused = false }, f with { AtUs = 400000 }, f with { Revision = 1 },
            f with { Audio = true }, f with { Partial = true }, f with { Glyphs = 9 },
            f with { Different = 501 }, f with { Different = -1 }, f with { Width = 0 },
            f with { FrameNumber = 3 }, f with { Id = 2 }
        })
        {
            report.Frames[3] = invalid;
            Assert.NotEmpty(CheckReport.Inspect(report, samples));
        }
        report.Frames[3] = f with { Different = 500 };
        Assert.Empty(CheckReport.Inspect(report, samples));
        report.Frames[1] = report.Frames[1] with { ChangedFromStart = 0 };
        Assert.NotEmpty(CheckReport.Inspect(report, samples));
    }

    [Fact]
    public void MedianAndNearestRankExcludeNeitherEndOfTheSample()
    {
        Assert.Equal(new Latency(50.5, 95), Latency.Measure(Enumerable.Range(1, 100).Reverse().Select(i => (double)i)));
        Assert.Throws<InvalidDataException>(() => Latency.Measure([]));
        Assert.Throws<InvalidDataException>(() => Latency.Measure([double.NaN]));
    }
}
