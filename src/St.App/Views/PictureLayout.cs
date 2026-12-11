using St.Authoring.Reading;

namespace St.App.Views;

/// <summary>
/// 도감 칸의 셈(docs/PLAN.md §2.15 — N1) — 칸의 크기 · 처음에 보일 수 · 표정의 얼굴 쪽 자르기 · 몇 화소로 풀까 · 크게 보기의 크기.
/// 순수 셈이라 화면 없이 시험한다(<c>PictureLayoutTests</c>).
/// </summary>
internal static class PictureLayout
{
    /// <summary>크게 보기의 높이(px) — 마우스를 올리면 뜬다.</summary>
    public const double PreviewHeight = 240;

    /// <summary>크게 보기가 이보다 넓으면 줄인다(가로로 긴 그림).</summary>
    public const double PreviewMaxWidth = 420;

    /// <summary>
    /// 표정의 얼굴 쪽 — 그림 높이의 이만큼 아래에서 시작해, 높이의 <see cref="FaceSide"/>만 한 정사각형을 가운데에서 자른다(소유자 12-11 — 안 B).
    /// 어느 인물이나 같은 비율이다 — 머리가 그림 위쪽 가운데에 있는 초상을 본다. 전체는 크게 보기에서 본다.
    /// </summary>
    public const double FaceTop = 0.05;

    /// <summary>얼굴 쪽 정사각형의 한 변 — 그림 높이에 대한 비율.</summary>
    public const double FaceSide = 0.35;

    // 선명하게 보이도록 칸의 두 배로 푼다.
    private const double Sharpness = 2;

    /// <summary>그림 칸의 크기(px) — 꼴마다. 오른쪽 칸의 기본 너비(이름 열을 빼고 240px쯤)에 넓은 그림은 한 줄에 셋, 초상 · 이모지 · 표정은 넷이 든다.</summary>
    public static (double Width, double Height) Box(BookShape shape) => shape switch
    {
        BookShape.Wide => (68, 38),
        BookShape.Portrait => (48, 54),
        BookShape.Face => (48, 48),
        BookShape.Emoji => (48, 42),
        _ => (0, 0),
    };

    /// <summary>
    /// 처음에 보일 딱지의 수 — 두 줄(소유자 12-11). 나머지는 「… N개 더」로 접는다. 표정은 한 옷의 것이라 접지 않는다(null).
    /// 소리는 글자 딱지라 지금처럼 14개다.
    /// </summary>
    public static int? Shown(BookShape shape) => shape switch
    {
        BookShape.Wide => 6,
        BookShape.Portrait or BookShape.Emoji => 8,
        BookShape.Face => null,
        _ => 14,
    };

    /// <summary>표정의 얼굴 쪽 — 그림(너비 · 높이)의 화소에서 자를 정사각형(왼쪽 · 위 · 한 변). 그림이 좁으면 너비에 맞춘다.</summary>
    public static (int X, int Y, int Side) FaceCrop(int width, int height)
    {
        int side = Math.Max(1, Math.Min(width, (int)Math.Round(height * FaceSide)));
        int y = Math.Min((int)Math.Round(height * FaceTop), Math.Max(0, height - side));
        return ((width - side) / 2, y, side);
    }

    /// <summary>
    /// 그림을 몇 화소 너비로 풀까 — 칸에 들어갈 모습이 칸의 두 배쯤 되게. 표정은 잘라 낸 쪽이 그만큼 되게 더 크게 푼다.
    /// 그림보다 크게 풀지 않는다. 크기를 모르면(머리를 읽지 못했다) 칸의 두 배.
    /// </summary>
    public static int DecodeWidth(BookShape shape, int width, int height)
    {
        (double boxWidth, double boxHeight) = Box(shape);

        if (width <= 0 || height <= 0)
        {
            return (int)Math.Ceiling(Math.Max(boxWidth, boxHeight) * Sharpness);
        }

        double wanted = shape == BookShape.Face
            ? boxWidth * Sharpness * width / FaceCrop(width, height).Side
            : Math.Min(boxWidth / width, boxHeight / height) * width * Sharpness;

        return Math.Clamp((int)Math.Ceiling(wanted), 1, width);
    }

    /// <summary>크게 보기의 크기 — 높이 240, 넓으면 너비 420에 맞춘다. 크기를 모르면 240 정사각형.</summary>
    public static (double Width, double Height) Preview(int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            return (PreviewHeight, PreviewHeight);
        }

        double scale = Math.Min(PreviewHeight / height, PreviewMaxWidth / width);
        return (Math.Round(width * scale), Math.Round(height * scale));
    }

    /// <summary>크게 보기를 몇 화소 너비로 풀까 — 보일 너비의 두 배, 그림보다 크지 않게.</summary>
    public static int PreviewDecodeWidth(int width, int height)
        => Math.Clamp((int)Math.Ceiling(Preview(width, height).Width * Sharpness), 1, width > 0 ? width : int.MaxValue);

    /// <summary>크게 보기 아래의 글 — "dune_dusk · 1920×1080 · 웃음".</summary>
    public static string Caption(BookItem item)
    {
        string text = item.Width > 0 ? $"{item.Key} · {item.Width}×{item.Height}" : item.Key;
        return item.Note is { Length: > 0 } note ? $"{text} · {note}" : text;
    }
}
