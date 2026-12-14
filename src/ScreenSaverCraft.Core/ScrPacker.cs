namespace ScreenSaverCraft.Core;

/// <summary>
/// 런타임 exe 뒤에 프로젝트 ZIP을 붙여 독립 실행 가능한 .scr 파일을 만든다.
/// 푸터: [MAGIC 8bytes][패키지 길이 int64 little-endian]
/// </summary>
public static class ScrPacker
{
    public static readonly byte[] Magic = "WSSCRAFT"u8.ToArray();

    // 이전 브랜드(ABY ScreenForge)로 내보낸 .scr도 그대로 읽을 수 있다.
    private static readonly byte[] LegacyMagic = "ABYSFPRJ"u8.ToArray();
    public const int FooterSize = 16;

    private static bool IsKnownMagic(ReadOnlySpan<byte> footer) =>
        footer[..Magic.Length].SequenceEqual(Magic) ||
        footer[..LegacyMagic.Length].SequenceEqual(LegacyMagic);

    public static void Pack(string sourceExePath, byte[] packageBytes, string outputPath)
    {
        if (!File.Exists(sourceExePath)) throw new FileNotFoundException("원본 실행 파일을 찾을 수 없습니다.", sourceExePath);

        var directory = Path.GetDirectoryName(Path.GetFullPath(outputPath));
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        // 실패 시 잘린 .scr이 남지 않도록 같은 디렉터리의 임시 파일에 쓴 뒤 원자적으로 교체한다.
        var temp = Path.Combine(directory ?? string.Empty,
            Path.GetFileName(outputPath) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var input = File.OpenRead(sourceExePath))
            using (var output = File.Create(temp))
            {
                input.CopyTo(output);
                output.Write(packageBytes, 0, packageBytes.Length);
                output.Write(Magic, 0, Magic.Length);
                output.Write(BitConverter.GetBytes((long)packageBytes.Length), 0, sizeof(long));
            }
            File.Move(temp, outputPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    public static bool HasEmbeddedPackage(string filePath)
    {
        try
        {
            using var stream = File.OpenRead(filePath);
            return TryGetEmbeddedPackageRange(stream, out _, out _);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// .scr 파일에서 임베드된 패키지의 시작 위치와 길이를 구한다.
    /// 전체 패키지를 메모리에 올리지 않고 설정만 읽을 때 사용한다.
    /// </summary>
    public static bool TryGetEmbeddedPackageRange(Stream stream, out long start, out long length)
    {
        start = 0;
        length = 0;
        if (!stream.CanRead || !stream.CanSeek || stream.Length < FooterSize) return false;

        var original = stream.Position;
        try
        {
            stream.Seek(-FooterSize, SeekOrigin.End);
            Span<byte> footer = stackalloc byte[FooterSize];
            stream.ReadExactly(footer);
            if (!IsKnownMagic(footer)) return false;
            var packageLength = BitConverter.ToInt64(footer[Magic.Length..]);
            if (packageLength <= 0 || packageLength > stream.Length - FooterSize) return false;
            start = stream.Length - FooterSize - packageLength;
            length = packageLength;
            return true;
        }
        catch (IOException) { return false; }
        catch (NotSupportedException) { return false; }
        finally
        {
            try { stream.Position = original; } catch { /* 원래 위치 복원 실패는 무시 */ }
        }
    }

    /// <summary>현재 실행 중인 .scr 파일에서 임베드된 패키지를 읽는다.</summary>
    public static byte[]? ReadEmbeddedPackage() => ReadEmbeddedPackage(Environment.ProcessPath ?? string.Empty);

    /// <summary>지정한 파일에서 임베드된 패키지를 읽는다.</summary>
    public static byte[]? ReadEmbeddedPackage(string path)
    {
        if (string.IsNullOrEmpty(path) || !HasEmbeddedPackage(path)) return null;
        try
        {
            using var stream = File.OpenRead(path);
            stream.Seek(-FooterSize, SeekOrigin.End);
            var footer = new byte[FooterSize];
            stream.ReadExactly(footer, 0, FooterSize);
            var length = BitConverter.ToInt64(footer, Magic.Length);
            if (length <= 0 || length > stream.Length - FooterSize) return null;
            stream.Seek(-(FooterSize + length), SeekOrigin.End);
            var package = new byte[length];
            stream.ReadExactly(package, 0, package.Length);
            return package;
        }
        catch
        {
            return null;
        }
    }
}
