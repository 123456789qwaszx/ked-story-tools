using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace St.TestSupport;

/// <summary>
/// 시험 안에서 짓는 프로젝트의 재료 — 지어낸 PNG · WAV뿐이다. 견본이나 다른 작품의 그림 · 소리 · 대본을 쓰지 않는다.
/// 두 시험 프로젝트(St.Authoring.Tests · St.App.Tests)가 이 파일을 함께 쓴다(파일을 잇는다 — 어셈블리를 나누지 않는다).
/// </summary>
internal static class FakeAssets
{
    /// <summary>지어낸 프로젝트의 뿌리 — <c>ked-project.json</c>만 있다.</summary>
    public static string Project(string prefix)
    {
        string root = Directory.CreateTempSubdirectory(prefix).FullName;
        File.WriteAllText(Path.Combine(root, "ked-project.json"), "{ \"format\": \"ked-project/1\", \"name\": \"지어낸 작품\" }\n");
        return root;
    }

    /// <summary>프로젝트의 뿌리에서 본 자리에 PNG를 둔다.</summary>
    public static string Png(string root, string relative, int width, int height, Func<double, double, uint>? paint = null)
    {
        string file = PathOf(root, relative);
        File.WriteAllBytes(file, FakePng.Make(width, height, paint));
        return file;
    }

    /// <summary>프로젝트의 뿌리에서 본 자리에 그 길이의 WAV(고요)를 둔다.</summary>
    public static string Wav(string root, string relative, double seconds, int sampleRate = 8000)
    {
        string file = PathOf(root, relative);
        File.WriteAllBytes(file, FakeWav.Make(sampleRate, (int)Math.Round(seconds * sampleRate)));
        return file;
    }

    /// <summary>프로젝트의 뿌리에서 본 자리에 글을 둔다.</summary>
    public static string Text(string root, string relative, string text)
    {
        string file = PathOf(root, relative);
        File.WriteAllText(file, text);
        return file;
    }

    private static string PathOf(string root, string relative)
    {
        string file = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        return file;
    }

    // ── 눈으로 볼 그림 — 화면 그림(ST_RENDER_DIR)에서 칸마다 달라 보이게. u · v는 0 ~ 1. ──

    /// <summary>들판 — 하늘의 빛깔(0 ~ 360)과 해.</summary>
    public static Func<double, double, uint> Landscape(double hue) => (u, v) =>
    {
        double dune = 0.62 + (0.06 * Math.Sin((u * 6.0) + hue));

        if (v > dune)
        {
            return Rgb(Hsl(hue + 30, 0.45, v > dune + 0.12 ? 0.35 : 0.5));
        }

        double sun = Math.Pow(u - 0.72, 2) + Math.Pow((v - 0.3) * 0.56, 2);
        return sun < 0.006 ? Rgb(Hsl(hue + 40, 0.9, 0.88)) : Rgb(Hsl(hue, 0.55, 0.55 + (0.25 * v)));
    };

    /// <summary>사람 — 머리카락의 빛깔 · 옷의 빛깔 · 표정(입의 모양이 번호마다 다르다).</summary>
    public static Func<double, double, uint> Person(double hair, double cloth, int face) => (u, v) =>
    {
        double x = u - 0.5;
        double head = (x * x) + Math.Pow((v - 0.24) * 0.9, 2);

        if (head < 0.012)
        {
            // 눈 둘과 입.
            if (Math.Abs(v - 0.225) < 0.008 && Math.Abs(Math.Abs(x) - 0.04) < 0.008)
            {
                return Rgb((30, 30, 30));
            }

            double mouth = 0.285 + ((face % 3) - 1) * 0.012 * (x * x * 400 - 1);

            if (Math.Abs(x) < 0.035 && Math.Abs(v - mouth) < 0.006)
            {
                return Rgb((150, 50, 50));
            }

            return v < 0.19 && head > 0.004 ? Rgb(Hsl(hair, 0.5, 0.35)) : Rgb((243, 216, 194));
        }

        if (head < 0.016 && v < 0.24)
        {
            return Rgb(Hsl(hair, 0.5, 0.35));
        }

        double half = 0.12 + ((v - 0.36) * 0.35);
        return v > 0.36 && Math.Abs(x) < half ? Rgb(Hsl(cloth, 0.4, 0.45)) : 0x00000000;
    };

    /// <summary>이모지 — 빛깔 하나의 동그라미와 가운데 점.</summary>
    public static Func<double, double, uint> Badge(double hue) => (u, v) =>
    {
        double r = Math.Pow(u - 0.5, 2) + Math.Pow(v - 0.5, 2);
        return r < 0.01 ? Rgb((255, 255, 255)) : r < 0.2 ? Rgb(Hsl(hue, 0.7, 0.6)) : 0x00000000;
    };

    private static uint Rgb((int R, int G, int B) c) => ((uint)c.R << 24) | ((uint)c.G << 16) | ((uint)c.B << 8) | 0xFF;

    private static (int, int, int) Hsl(double h, double s, double l)
    {
        h = ((h % 360) + 360) % 360 / 360;
        double q = l < 0.5 ? l * (1 + s) : l + s - (l * s);
        double p = (2 * l) - q;

        int Channel(double t)
        {
            t = (t + 1) % 1;
            double c = t < 1.0 / 6 ? p + ((q - p) * 6 * t) : t < 0.5 ? q : t < 2.0 / 3 ? p + ((q - p) * ((2.0 / 3) - t) * 6) : p;
            return (int)Math.Round(c * 255);
        }

        return (Channel(h + (1.0 / 3)), Channel(h), Channel(h - (1.0 / 3)));
    }
}

/// <summary>진짜로 열리는 작은 PNG(RGBA) — 화면을 그림으로 뽑을 때 Skia가 푼다. 색을 주지 않으면 한 가지 색이다.</summary>
internal static class FakePng
{
    private static readonly uint[] CrcTable = BuildCrcTable();

    public static byte[] Make(int width, int height, Func<double, double, uint>? paint = null)
    {
        using MemoryStream packed = new();

        using (ZLibStream zlib = new(packed, CompressionLevel.Fastest, leaveOpen: true))
        {
            byte[] row = new byte[1 + (width * 4)];

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    uint rgba = paint?.Invoke((x + 0.5) / width, (y + 0.5) / height) ?? 0x7FA8C8FF;
                    BinaryPrimitives.WriteUInt32BigEndian(row.AsSpan(1 + (x * 4), 4), rgba);
                }

                zlib.Write(row);
            }
        }

        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4, 4), height);
        header[8] = 8;  // 채널마다 8비트
        header[9] = 6;  // RGBA

        using MemoryStream png = new();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        WriteChunk(png, "IHDR", header);
        WriteChunk(png, "IDAT", packed.ToArray());
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        Span<byte> number = stackalloc byte[4];
        byte[] name = Encoding.ASCII.GetBytes(type);

        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        stream.Write(number);
        stream.Write(name);
        stream.Write(data);

        uint crc = 0xFFFFFFFF;

        foreach (byte value in name.Concat(data))
        {
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        BinaryPrimitives.WriteUInt32BigEndian(number, crc ^ 0xFFFFFFFF);
        stream.Write(number);
    }

    private static uint[] BuildCrcTable()
    {
        uint[] table = new uint[256];

        for (uint n = 0; n < 256; n++)
        {
            uint c = n;

            for (int k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}

/// <summary>WAV(PCM 16비트 모노 · 고요) — 길이만 보면 된다.</summary>
internal static class FakeWav
{
    public static byte[] Make(int sampleRate, int frames)
    {
        using MemoryStream body = new();
        using BinaryWriter write = new(body);
        write.Write("WAVE"u8);
        write.Write("fmt "u8);
        write.Write(16);
        write.Write((ushort)1);
        write.Write((ushort)1);
        write.Write(sampleRate);
        write.Write(sampleRate * 2);
        write.Write((ushort)2);
        write.Write((ushort)16);
        write.Write("data"u8);
        write.Write(frames * 2);
        write.Write(new byte[frames * 2]);
        write.Flush();

        byte[] content = body.ToArray();
        using MemoryStream file = new();
        file.Write("RIFF"u8);
        file.Write(BitConverter.GetBytes(content.Length));
        file.Write(content);
        return file.ToArray();
    }
}
