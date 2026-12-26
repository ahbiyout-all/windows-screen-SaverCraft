using System;
using System.IO;
using System.Runtime.InteropServices;

namespace ScreenSaverCraft.App.MediaAi;

/// <summary>
/// Windows Media Foundation(SinkWriter)을 사용해 RGBA 프레임을 MP4(H.264)로 인코딩한다.
/// 추가 외부 라이브러리 없이 OS에 내장된 MF를 사용한다.
/// </summary>
internal static class Mp4Encoder
{
    public static byte[] Encode(IReadOnlyList<GifFrame> frames, int fps = 30, int bitrate = 2_000_000)
    {
        if (frames is null || frames.Count == 0)
            throw new ArgumentException("MP4로 만들 프레임이 없습니다.", nameof(frames));
        if (fps < 1 || fps > 60) fps = 30;

        var width = frames[0].Width;
        var height = frames[0].Height;
        if (width <= 0 || height <= 0) throw new ArgumentException("잘못된 프레임 크기입니다.");
        foreach (var f in frames)
        {
            if (f.Width != width || f.Height != height || f.Rgba == null || f.Rgba.Length != width * height * 4)
                throw new ArgumentException("모든 프레임 크기/형식이 동일해야 합니다.", nameof(frames));
        }
        // H.264 인코더는 짝수 크기를 요구한다.
        var outW = width - (width % 2);
        var outH = height - (height % 2);
        if (outW <= 0 || outH <= 0) throw new ArgumentException("프레임 크기가 너무 작습니다.");

        var tempPath = Path.Combine(Path.GetTempPath(), $"wssc-mp4-{Guid.NewGuid():N}.mp4");
        try
        {
            EncodeToFile(frames, outW, outH, fps, bitrate, tempPath);
            var bytes = File.ReadAllBytes(tempPath);
            if (bytes.Length < 16) throw new InvalidOperationException("MP4 파일 생성에 실패했습니다.");
            return bytes;
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
        }
    }

    private static void EncodeToFile(IReadOnlyList<GifFrame> frames, int width, int height, int fps, int bitrate, string path)
    {
        IMFSinkWriter? writer = null;
        string stage = "startup";
        try
        {
            MFStartup(MF_VERSION, 0);
            try
            {
                stage = "create-writer";
                MFCreateSinkWriterFromURL(path, null, null, out writer);

                IMFMediaType? outType = null;
                IMFMediaType? inType = null;
                var pixelFormat = PixelFormat.Nv12;
                try
                {
                    stage = "out-type";
                    MFCreateMediaType(out outType);
                    SetGuid(outType, MF_MT_MAJOR_TYPE, MFMediaType_Video);
                    SetGuid(outType, MF_MT_SUBTYPE, MFVideoFormat_H264);
                    SetUint(outType, MF_MT_AVG_BITRATE, bitrate);
                    SetUint(outType, MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive);
                    SetSize(outType, MF_MT_FRAME_SIZE, width, height);
                    SetRatio(outType, MF_MT_FRAME_RATE, fps, 1);
                    SetRatio(outType, MF_MT_PIXEL_ASPECT_RATIO, 1, 1);
                    stage = "add-stream";
                    writer.AddStream(outType, out int streamIndex);

                    stage = "set-input";
                    inType = ConfigureInputType(writer, streamIndex, width, height, fps, out pixelFormat);

                    stage = "begin";
                    writer.BeginWriting();

                    long rtStart = 0;
                    long frameDuration = 10_000_000L / fps; // 100-ns 단위
                    var bufferSize = pixelFormat == PixelFormat.Nv12 ? (width * height * 3 / 2) : (width * 4 * height);
                    var frameBuffer = new byte[bufferSize];

                    for (int i = 0; i < frames.Count; i++)
                    {
                        stage = "frame-" + i;
                        if (pixelFormat == PixelFormat.Nv12) FillNv12(frames[i], frameBuffer, width, height);
                        else if (pixelFormat == PixelFormat.Argb32TopDown) FillBgraTopDown(frames[i], frameBuffer, width, height);
                        else FillBgraBottomUp(frames[i], frameBuffer, width, height);
                        WriteFrame(writer, streamIndex, frameBuffer, bufferSize, rtStart, frameDuration);
                        rtStart += frameDuration;
                    }

                    stage = "finalize";
                    writer.Finalize_();
                }
                finally
                {
                    if (inType != null) Marshal.ReleaseComObject(inType);
                    if (outType != null) Marshal.ReleaseComObject(outType);
                }
            }
            finally
            {
                MFShutdown();
            }
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            throw new InvalidOperationException("MP4 인코딩 실패(stage=" + stage + "): " + ex.Message, ex);
        }
        finally
        {
            if (writer != null) Marshal.ReleaseComObject(writer);
        }
    }


    private enum PixelFormat { Nv12, Rgb32BottomUp, Argb32TopDown }

    private static IMFMediaType ConfigureInputType(IMFSinkWriter writer, int streamIndex, int width, int height, int fps, out PixelFormat format)
    {
        Exception? last = null;
        foreach (var candidate in new[] { PixelFormat.Nv12, PixelFormat.Argb32TopDown, PixelFormat.Rgb32BottomUp })
        {
            IMFMediaType? type = null;
            try
            {
                MFCreateMediaType(out type);
                SetGuid(type, MF_MT_MAJOR_TYPE, MFMediaType_Video);
                SetGuid(type, MF_MT_SUBTYPE, candidate switch
                {
                    PixelFormat.Nv12 => MFVideoFormat_NV12,
                    PixelFormat.Argb32TopDown => MFVideoFormat_ARGB32,
                    _ => MFVideoFormat_RGB32
                });
                SetUint(type, MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive);
                SetSize(type, MF_MT_FRAME_SIZE, width, height);
                SetRatio(type, MF_MT_FRAME_RATE, fps, 1);
                SetRatio(type, MF_MT_PIXEL_ASPECT_RATIO, 1, 1);
                SetUint(type, MF_MT_ALL_SAMPLES_INDEPENDENT, 1);
                if (candidate == PixelFormat.Argb32TopDown)
                    SetUint(type, MF_MT_DEFAULT_STRIDE, -(width * 4));
                else if (candidate == PixelFormat.Rgb32BottomUp)
                    SetUint(type, MF_MT_DEFAULT_STRIDE, width * 4);
                writer.SetInputMediaType(streamIndex, type, null);
                format = candidate;
                return type;
            }
            catch (Exception ex)
            {
                last = ex;
                if (type != null) Marshal.ReleaseComObject(type);
            }
        }
        throw new InvalidOperationException("지원되는 MP4 입력 형식(NV12/ARGB32/RGB32)을 찾지 못했습니다.", last);
    }
    private static void FillNv12(GifFrame frame, byte[] dest, int width, int height)
    {
        // NV12: Y 평면(w*h) + 인터리브 UV 평면(w*h/2). BT.601 제한범위 근사.
        var src = frame.Rgba;
        var srcStride = frame.Width * 4;
        var uvOffset = width * height;
        for (int y = 0; y < height; y++)
        {
            var srcRow = y * srcStride;
            var yRow = y * width;
            var uvRow = uvOffset + (y / 2) * width;
            for (int x = 0; x < width; x++)
            {
                var si = srcRow + x * 4;
                int r = src[si];
                int g = src[si + 1];
                int b = src[si + 2];
                int yy = ((66 * r + 129 * g + 25 * b + 128) >> 8) + 16;
                if (yy < 0) yy = 0; else if (yy > 255) yy = 255;
                dest[yRow + x] = (byte)yy;

                if ((y & 1) == 0 && (x & 1) == 0)
                {
                    int u = ((-38 * r - 74 * g + 112 * b + 128) >> 8) + 128;
                    int v = ((112 * r - 94 * g - 18 * b + 128) >> 8) + 128;
                    if (u < 0) u = 0; else if (u > 255) u = 255;
                    if (v < 0) v = 0; else if (v > 255) v = 255;
                    var uvIndex = uvRow + x;
                    dest[uvIndex] = (byte)u;
                    dest[uvIndex + 1] = (byte)v;
                }
            }
        }
    }


    private static void FillBgraTopDown(GifFrame frame, byte[] dest, int width, int height)
    {
        // ARGB32 top-down BGRA.
        var src = frame.Rgba;
        var srcStride = frame.Width * 4;
        for (int y = 0; y < height; y++)
        {
            var srcRow = y * srcStride;
            var dstRow = y * width * 4;
            for (int x = 0; x < width; x++)
            {
                var si = srcRow + x * 4;
                var di = dstRow + x * 4;
                dest[di] = src[si + 2];
                dest[di + 1] = src[si + 1];
                dest[di + 2] = src[si];
                dest[di + 3] = 255;
            }
        }
    }
    private static void FillBgraBottomUp(GifFrame frame, byte[] dest, int width, int height)
    {
        // MF RGB32는 양수 stride 기준 bottom-up BGRA를 기대한다.
        var src = frame.Rgba;
        var srcStride = frame.Width * 4;
        for (int y = 0; y < height; y++)
        {
            var srcY = height - 1 - y;
            var srcRow = srcY * srcStride;
            var dstRow = y * width * 4;
            for (int x = 0; x < width; x++)
            {
                var si = srcRow + x * 4;
                var di = dstRow + x * 4;
                dest[di] = src[si + 2];     // B
                dest[di + 1] = src[si + 1]; // G
                dest[di + 2] = src[si];     // R
                dest[di + 3] = 255;         // A
            }
        }
    }

    private static void WriteFrame(IMFSinkWriter writer, int streamIndex, byte[] rgb, int bufferSize, long rtStart, long duration)
    {
        IMFMediaBuffer? buffer = null;
        IMFSample? sample = null;
        try
        {
            MFCreateMemoryBuffer(bufferSize, out buffer);
            buffer.Lock(out IntPtr ptr, out _, out _);
            try
            {
                Marshal.Copy(rgb, 0, ptr, bufferSize);
            }
            finally
            {
                buffer.Unlock();
            }
            buffer.SetCurrentLength(bufferSize);

            MFCreateSample(out sample);
            sample.AddBuffer(buffer);
            sample.SetSampleTime(rtStart);
            sample.SetSampleDuration(duration);
            writer.WriteSample(streamIndex, sample);
        }
        finally
        {
            if (sample != null) Marshal.ReleaseComObject(sample);
            if (buffer != null) Marshal.ReleaseComObject(buffer);
        }
    }

    private const int MF_VERSION = 0x00020070; // MF SDK version (Win7+), 2<<16 | 70
    private const int MFVideoInterlace_Progressive = 2;

    private static readonly Guid MF_MT_MAJOR_TYPE = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    private static readonly Guid MF_MT_SUBTYPE = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    private static readonly Guid MF_MT_AVG_BITRATE = new("20332624-fb0d-4d9e-bd0d-cbf6786c752e");
    private static readonly Guid MF_MT_INTERLACE_MODE = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
    private static readonly Guid MF_MT_FRAME_SIZE = new("1652c33d-d6b2-4012-b834-72030849a37d");
    private static readonly Guid MF_MT_FRAME_RATE = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
    private static readonly Guid MF_MT_PIXEL_ASPECT_RATIO = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
    private static readonly Guid MF_MT_DEFAULT_STRIDE = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
    private static readonly Guid MF_MT_ALL_SAMPLES_INDEPENDENT = new("c9173739-5e56-461c-b713-46fb995cb95f");
    private static readonly Guid MF_MT_FIXED_SIZE_SAMPLES = new("b8ebefaf-b718-4e04-b0a9-116775e3321b");
    private static readonly Guid MF_MT_SAMPLE_SIZE = new("dad3ab78-1990-408b-bce2-eba673dacc10");
    private static readonly Guid MFMediaType_Video = new("73646976-0000-0010-8000-00aa00389b71");
    private static readonly Guid MFVideoFormat_H264 = new("34363248-0000-0010-8000-00aa00389b71");
    private static readonly Guid MFVideoFormat_RGB32 = new("00000016-0000-0010-8000-00aa00389b71");
    private static readonly Guid MFVideoFormat_ARGB32 = new("00000015-0000-0010-8000-00aa00389b71");
    private static readonly Guid MFVideoFormat_NV12 = new("3231564e-0000-0010-8000-00aa00389b71");

    [DllImport("mfplat.dll", PreserveSig = false)]
    private static extern void MFStartup(int version, int dwFlags);
    [DllImport("mfplat.dll", PreserveSig = false)]
    private static extern void MFShutdown();
    [DllImport("mfplat.dll", PreserveSig = false)]
    private static extern void MFCreateMediaType(out IMFMediaType ppMFType);
    [DllImport("mfplat.dll", PreserveSig = false)]
    private static extern void MFCreateSample(out IMFSample ppIMFSample);
    [DllImport("mfplat.dll", PreserveSig = false)]
    private static extern void MFCreateMemoryBuffer(int cbMaxLength, out IMFMediaBuffer ppBuffer);
    [DllImport("mfreadwrite.dll", PreserveSig = false)]
    private static extern void MFCreateSinkWriterFromURL([MarshalAs(UnmanagedType.LPWStr)] string pwszOutputURL, IMFByteStream? pByteStream, IMFAttributes? pAttributes, out IMFSinkWriter ppSinkWriter);

    private static void SetUint(IMFAttributes attrs, Guid key, int value) => attrs.SetUINT32(ref key, value);
    private static void SetGuid(IMFAttributes attrs, Guid key, Guid value) => attrs.SetGUID(ref key, ref value);
    private static void SetSize(IMFAttributes attrs, Guid key, int width, int height)
    {
        long value = (long)(((ulong)(uint)width << 32) | (uint)height);
        attrs.SetUINT64(ref key, value);
    }
    private static void SetRatio(IMFAttributes attrs, Guid key, int num, int den)
    {
        long value = (long)(((ulong)(uint)num << 32) | (uint)den);
        attrs.SetUINT64(ref key, value);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3")]
    private interface IMFAttributes
    {
        void GetItem([In] ref Guid guidKey, IntPtr pValue);
        void GetItemType([In] ref Guid guidKey, out int pType);
        void CompareItem([In] ref Guid guidKey, IntPtr value, out bool pbResult);
        void Compare(IMFAttributes pTheirs, int matchType, out bool pbResult);
        void GetUINT32([In] ref Guid guidKey, out int punValue);
        void GetUINT64([In] ref Guid guidKey, out long punValue);
        void GetDouble([In] ref Guid guidKey, out double pfValue);
        void GetGUID([In] ref Guid guidKey, out Guid pguidValue);
        void GetStringLength([In] ref Guid guidKey, out int pcchLength);
        void GetString([In] ref Guid guidKey, [Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pwszValue, int cchBufSize, ref int pcchLength);
        void GetAllocatedString([In] ref Guid guidKey, IntPtr ppwszValue, out int pcchLength);
        void GetBlobSize([In] ref Guid guidKey, out int pcbBlobSize);
        void GetBlob([In] ref Guid guidKey, [Out] byte[] pBuf, int cbBufSize, ref int pcbBlobSize);
        void GetAllocatedBlob([In] ref Guid guidKey, out IntPtr ip, out int pcbSize);
        void GetUnknown([In] ref Guid guidKey, [In] ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        void SetItem([In] ref Guid guidKey, IntPtr value);
        void DeleteItem([In] ref Guid guidKey);
        void DeleteAllItems();
        void SetUINT32([In] ref Guid guidKey, int unValue);
        void SetUINT64([In] ref Guid guidKey, long unValue);
        void SetDouble([In] ref Guid guidKey, double fValue);
        void SetGUID([In] ref Guid guidKey, [In] ref Guid guidValue);
        void SetString([In] ref Guid guidKey, [MarshalAs(UnmanagedType.LPWStr)] string wszValue);
        void SetBlob([In] ref Guid guidKey, [In] byte[] pBuf, int cbBufSize);
        void SetUnknown([In] ref Guid guidKey, [MarshalAs(UnmanagedType.IUnknown)] object pUnknown);
        void LockStore();
        void UnlockStore();
        void GetCount(out int pcItems);
        void GetItemByIndex(int unIndex, out Guid pguidKey, IntPtr pValue);
        void CopyAllItems(IMFAttributes pDest);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555")]
    private interface IMFMediaType : IMFAttributes { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("3137f1cd-fe5e-4805-a5d8-fb477448cb3d")]
    private interface IMFSinkWriter
    {
        void AddStream(IMFMediaType pTargetMediaType, out int pdwStreamIndex);
        void SetInputMediaType(int dwStreamIndex, IMFMediaType pInputMediaType, IMFAttributes? pEncodingParameters);
        void BeginWriting();
        void WriteSample(int dwStreamIndex, IMFSample pSample);
        void SendStreamTick(int dwStreamIndex, long llTimestamp);
        void PlaceMarker(int dwStreamIndex, IntPtr pvContext);
        void NotifyEndOfSegment(int dwStreamIndex);
        void Flush(int dwStreamIndex);
        void Finalize_();
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4")]
    private interface IMFSample : IMFAttributes
    {
        void GetSampleFlags(out int pdwSampleFlags);
        void SetSampleFlags(int dwSampleFlags);
        void GetSampleTime(out long phnsSampleTime);
        void SetSampleTime(long hnsSampleTime);
        void GetSampleDuration(out long phnsSampleDuration);
        void SetSampleDuration(long hnsSampleDuration);
        void GetBufferCount(out int pdwBufferCount);
        void GetBufferByIndex(int dwIndex, out IMFMediaBuffer ppBuffer);
        void ConvertToContiguousBuffer(out IMFMediaBuffer ppBuffer);
        void AddBuffer(IMFMediaBuffer pBuffer);
        void RemoveBufferByIndex(int dwIndex);
        void RemoveAllBuffers();
        void GetTotalLength(out int pcbTotalLength);
        void CopyToBuffer(IMFMediaBuffer pBuffer);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("045fa593-8799-42b8-bc8d-8968c6453507")]
    private interface IMFMediaBuffer
    {
        void Lock(out IntPtr ppbBuffer, out int pcbMaxLength, out int pcbCurrentLength);
        void Unlock();
        void GetCurrentLength(out int pcbCurrentLength);
        void SetCurrentLength(int cbCurrentLength);
        void GetMaxLength(out int pcbMaxLength);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("ad4c1b00-4bf7-422f-9175-756693d9130d")]
    private interface IMFByteStream { }
}
