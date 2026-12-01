using System.Text;

namespace ScreenSaverCraft.App.MediaAi;

/// <summary>
/// 생성 결과 바이트가 실제로 재생 가능한 이미지/영상인지 시그니처로 확인한다.
/// 경로는 항상 앱이 만들며, 서버가 준 파일명은 사용하지 않는다.
/// </summary>
internal static class MediaByteValidator
{
    public const long MaxImageBytes = 32L * 1024 * 1024;
    public const long MaxVideoBytes = 300L * 1024 * 1024;

    public static string ValidateAndGetExtension(byte[] bytes, MediaKind kind)
    {
        if (bytes is null || bytes.Length < 16)
            throw new MediaServiceException("생성 결과가 너무 작아 미디어로 사용할 수 없습니다.");

        var limit = kind == MediaKind.Image ? MaxImageBytes : MaxVideoBytes;
        if (bytes.Length > limit)
            throw new MediaServiceException(
                $"생성 결과가 {(kind == MediaKind.Image ? "이미지" : "영상")} 상한 {limit / (1024 * 1024)}MB를 넘었습니다.");

        ReadOnlySpan<byte> png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        ReadOnlySpan<byte> jpeg = [0xFF, 0xD8, 0xFF];
        ReadOnlySpan<byte> gif87 = Encoding.ASCII.GetBytes("GIF87a");
        ReadOnlySpan<byte> gif89 = Encoding.ASCII.GetBytes("GIF89a");
        ReadOnlySpan<byte> riff = Encoding.ASCII.GetBytes("RIFF");
        ReadOnlySpan<byte> webp = Encoding.ASCII.GetBytes("WEBP");
        ReadOnlySpan<byte> bmp = Encoding.ASCII.GetBytes("BM");
        ReadOnlySpan<byte> ftyp = Encoding.ASCII.GetBytes("ftyp");
        ReadOnlySpan<byte> ebml = [0x1A, 0x45, 0xDF, 0xA3];

        if (bytes.AsSpan().StartsWith(png)) return Accept(kind, ".png");
        if (bytes.AsSpan().StartsWith(jpeg)) return Accept(kind, ".jpg");
        if (bytes.AsSpan().StartsWith(gif87) || bytes.AsSpan().StartsWith(gif89)) return Accept(kind, ".gif");
        if (bytes.AsSpan().StartsWith(riff) && bytes.AsSpan(8, 4).SequenceEqual(webp)) return Accept(kind, ".webp");
        if (bytes.AsSpan().StartsWith(bmp)) return Accept(kind, ".bmp");
        if (bytes.AsSpan(4, 4).SequenceEqual(ftyp)) return Accept(kind, ".mp4");
        if (bytes.AsSpan().StartsWith(ebml)) return Accept(kind, ".webm");

        throw new MediaServiceException(kind == MediaKind.Image
            ? "이미지 형식(PNG/JPEG/GIF/WebP/BMP)이 아닌 응답입니다."
            : "영상 형식(MP4/WebM/GIF)이 아닌 응답입니다.");
    }

    private static string Accept(MediaKind kind, string extension)
    {
        if (kind == MediaKind.Image) return extension;
        // GIF는 화면보호기에서 이미지와 영상 모두로 재생할 수 있다.
        if (extension is ".mp4" or ".webm" or ".gif") return extension;
        throw new MediaServiceException($"{extension} 형식은 화면보호기 영상으로 재생할 수 없습니다.");
    }
}
