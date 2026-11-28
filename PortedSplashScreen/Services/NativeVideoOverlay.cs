using System.Diagnostics;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace PortedSplashScreen.Services;

/// <summary>
/// 实验性：在独立线程上创建一个原生子窗口，用 GDI 直接绘制 FFmpeg 解码的视频帧。
/// 它不依赖 Avalonia 的 UI 线程，因此启动阶段界面“未响应”时画面仍能继续播放。
/// 目前仅在 Windows 上实现，且只覆盖指定的媒体区域，不改变启动画面本身的布局与观感。
/// </summary>
public sealed class NativeVideoOverlay : IDisposable
{
    private const int WsVisible = 0x10000000;
    private const int WsPopup = unchecked((int)0x80000000);
    private const int WsExTopmost = 0x00000008;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    private const int WmDestroy = 0x0002;
    private const int WmClose = 0x0010;
    private const int WmPaint = 0x000F;
    private const int WmTimer = 0x0113;
    private const int WmPrintClient = 0x0318;
    private const uint Srccopy = 0x00CC0020;
    private const uint DibRgbColors = 0;
    private const int TimerId = 1;
    private const int FrameIntervalMs = 16;

    private readonly int _width;
    private readonly int _height;
    private readonly int _cornerRadius;
    private readonly Process? _process;
    private readonly LatestFrameBuffer _latest;
    private readonly byte[] _pixels;
    private readonly byte[] _renderPixels;
    private readonly CancellationTokenSource _cancellation = new();
    private readonly ManualResetEventSlim _windowReady = new(false);
    private readonly Thread _windowThread;
    private readonly WndProc _wndProc;

    private IntPtr _hwnd;
    private long _paintedFrames;
    private volatile bool _disposed;
    private volatile bool _failed;

    /// <summary>原生子窗口句柄，创建失败时为 0。供测试与诊断使用。</summary>
    public IntPtr WindowHandle => _hwnd;

    /// <summary>已绘制到窗口的帧数，用于确认播放是否仍在推进。</summary>
    public long PaintedFrames => Interlocked.Read(ref _paintedFrames);

    /// <summary>创建失败时的原因，便于诊断。</summary>
    public string FailureReason { get; private set; } = "";

    private NativeVideoOverlay(Process? process, string? animatedImagePath, int x, int y, int width,
        int height, int cornerRadius, IntPtr parentHandle)
    {
        _process = process;
        _width = width;
        _height = height;
        _cornerRadius = cornerRadius;
        var frameBytes = width * height * 4;
        _pixels = new byte[frameBytes];
        _renderPixels = new byte[frameBytes];
        _latest = new LatestFrameBuffer(frameBytes);
        _wndProc = WindowProc;

        if (_process != null)
        {
            _process.ErrorDataReceived += (_, _) => { };
            _process.BeginErrorReadLine();
        }

        _windowThread = new Thread(() => RunWindowLoop(x, y, cornerRadius, parentHandle))
        {
            IsBackground = true,
            Name = "PortedSplashScreen.NativeVideo"
        };
        _windowThread.Start();

        // 等待窗口创建，避免调用方在拿不到窗口时误以为播放已开始
        _windowReady.Wait(TimeSpan.FromSeconds(3));

        if (_process != null)
        {
            _ = Task.Run(() => ReadLoopAsync(_cancellation.Token));
        }
        else if (animatedImagePath != null)
        {
            _ = Task.Run(() => AnimatedImageLoopAsync(animatedImagePath, _cancellation.Token));
        }
    }

    /// <summary>
    /// 尝试在父窗口的客户区内创建原生播放子窗口。
    /// 非 Windows、参数非法或创建失败时返回 <see langword="null"/>。
    /// </summary>
    /// <param name="ownerHandle">启动画面窗口句柄，用作弹出窗口的拥有者。</param>
    /// <param name="screenX">子窗口左上角的屏幕横坐标（物理像素）。</param>
    /// <param name="screenY">子窗口左上角的屏幕纵坐标（物理像素）。</param>
    /// <param name="width">子窗口宽度（物理像素）。</param>
    /// <param name="height">子窗口高度（物理像素）。</param>
    /// <param name="cornerRadius">圆角半径（物理像素），0 表示直角。</param>
    /// <param name="path">视频文件路径。</param>
    /// <param name="ffmpegPath">FFmpeg 可执行文件路径。</param>
    public static NativeVideoOverlay? TryCreate(IntPtr ownerHandle, int screenX, int screenY, int width,
        int height, int cornerRadius, string path, string ffmpegPath)
        => TryCreate(ownerHandle, screenX, screenY, width, height, cornerRadius, path, ffmpegPath, out _);

    /// <summary>
    /// 尝试创建原生播放窗口，并返回失败原因。
    /// </summary>
    public static NativeVideoOverlay? TryCreate(IntPtr ownerHandle, int screenX, int screenY, int width,
        int height, int cornerRadius, string path, string ffmpegPath, out string? error)
    {
        error = null;
        if (!OperatingSystem.IsWindows())
        {
            error = "not windows";
            return null;
        }

        if (ownerHandle == IntPtr.Zero)
        {
            error = "invalid owner handle";
            return null;
        }

        if (!File.Exists(path))
        {
            error = $"video not found: {path}";
            return null;
        }

        if (!File.Exists(ffmpegPath))
        {
            error = $"ffmpeg not found: {ffmpegPath}";
            return null;
        }

        if (width < 1 || height < 1)
        {
            error = "invalid size";
            return null;
        }

        Process? process = null;
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = ffmpegPath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true
            };
            foreach (var argument in VideoSplashArguments.Build(path, width, height))
            {
                startInfo.ArgumentList.Add(argument);
            }

            process = Process.Start(startInfo);
            if (process == null)
            {
                error = "ffmpeg process start failed";
                return null;
            }

            var overlay = new NativeVideoOverlay(process, null, screenX, screenY, width, height,
                cornerRadius, ownerHandle);
            if (overlay._failed || overlay._hwnd == IntPtr.Zero)
            {
                error = string.IsNullOrEmpty(overlay.FailureReason)
                    ? "window creation failed"
                    : overlay.FailureReason;
                overlay.Dispose();
                return null;
            }

            return overlay;
        }
        catch (Exception exception)
        {
            error = exception.ToString();
            try
            {
                if (process is { HasExited: false })
                {
                    process.Kill(true);
                }
            }
            catch (Exception)
            {
                // 进程可能已退出
            }

            process?.Dispose();
            return null;
        }
    }

    /// <summary>
    /// 尝试用原生窗口播放 GIF / 动态 WebP。与视频实现共用同一套 GDI 绘制窗口，
    /// 只是帧来源改为 SkiaSharp 逐帧解码，因此启动阶段 UI 线程繁忙时也能继续播放。
    /// </summary>
    public static NativeVideoOverlay? TryCreateAnimated(IntPtr ownerHandle, int screenX, int screenY,
        int width, int height, int cornerRadius, string path)
    {
        if (!OperatingSystem.IsWindows() || ownerHandle == IntPtr.Zero ||
            !File.Exists(path) || width < 1 || height < 1)
        {
            return null;
        }

        try
        {
            // 单帧 WebP/GIF 没有动画，交给普通图片控件即可，避免原生窗口盖住内容
            using (var probe = SKCodec.Create(path))
            {
                if (probe == null || probe.FrameCount <= 1)
                {
                    return null;
                }
            }

            var overlay = new NativeVideoOverlay(null, path, screenX, screenY, width, height,
                cornerRadius, ownerHandle);
            if (overlay._failed || overlay._hwnd == IntPtr.Zero)
            {
                overlay.Dispose();
                return null;
            }

            return overlay;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private async Task AnimatedImageLoopAsync(string path, CancellationToken cancellationToken)
    {
        SKCodec? codec = null;
        SKBitmap? frame = null;
        SKBitmap? scaled = null;
        try
        {
            codec = SKCodec.Create(path);
            if (codec == null || codec.FrameCount <= 1)
            {
                return;
            }

            frame = new SKBitmap(new SKImageInfo(codec.Info.Width, codec.Info.Height,
                SKColorType.Bgra8888, SKAlphaType.Premul));
            scaled = new SKBitmap(new SKImageInfo(_width, _height,
                SKColorType.Bgra8888, SKAlphaType.Premul));
            var rowBytes = _width * 4;
            var index = 0;
            while (!cancellationToken.IsCancellationRequested && !_disposed)
            {
                if (index == 0)
                {
                    // 循环回第一帧时清空上一轮残留像素
                    frame.Erase(SKColors.Transparent);
                }

                var options = new SKCodecOptions(index, index - 1);
                var result = codec.GetPixels(frame.Info, frame.GetPixels(), options);
                if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
                {
                    return;
                }

                using (var canvas = new SKCanvas(scaled))
                {
                    canvas.Clear(SKColors.Transparent);
                    canvas.DrawBitmap(frame, new SKRect(0, 0, _width, _height));
                }

                var source = scaled.GetPixels();
                for (var y = 0; y < _height; y++)
                {
                    Marshal.Copy(IntPtr.Add(source, y * scaled.RowBytes), _pixels, y * rowBytes,
                        rowBytes);
                }

                _latest.Write(_pixels);

                var duration = index < codec.FrameInfo.Length
                    ? codec.FrameInfo[index].Duration
                    : (int?)null;
                await Task.Delay(AnimatedImageTiming.GetFrameDelay(duration), cancellationToken);
                index = AnimatedImageTiming.GetNextFrameIndex(index, codec.FrameCount);
            }
        }
        catch (Exception)
        {
            // 取消或文件损坏时结束播放，保留最后一帧
        }
        finally
        {
            scaled?.Dispose();
            frame?.Dispose();
            codec?.Dispose();
        }
    }

    private async Task ReadLoopAsync(CancellationToken cancellationToken)
    {
        if (_process == null)
        {
            return;
        }

        try
        {
            var output = _process.StandardOutput.BaseStream;
            while (!cancellationToken.IsCancellationRequested && !_disposed && !_failed)
            {
                while (!cancellationToken.IsCancellationRequested && !_disposed && _latest.HasPendingFrame)
                {
                    await Task.Delay(10, cancellationToken);
                }

                var read = 0;
                while (read < _pixels.Length)
                {
                    var count = await output.ReadAsync(
                        _pixels.AsMemory(read, _pixels.Length - read), cancellationToken);
                    if (count <= 0)
                    {
                        return;
                    }

                    read += count;
                }

                _latest.Write(_pixels);
            }
        }
        catch (Exception)
        {
            // 取消、进程退出或管道断开时结束播放
        }
    }

    private void RunWindowLoop(int screenX, int screenY, int cornerRadius, IntPtr ownerHandle)
    {
        Trace("thread start");
        var className = "PortedSplashNativeVideo_" + Guid.NewGuid().ToString("N");
        var classNamePtr = Marshal.StringToHGlobalUni(className);
        IntPtr bitmap = IntPtr.Zero;
        IntPtr memDc = IntPtr.Zero;
        try
        {
            var wndClass = new WndClassEx
            {
                cbSize = (uint)Marshal.SizeOf<WndClassEx>(),
                style = 0,
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
                hInstance = GetModuleHandle(null),
                lpszClassName = classNamePtr
            };

            if (RegisterClassExW(ref wndClass) == 0)
            {
                FailureReason = $"RegisterClassEx failed: {Marshal.GetLastWin32Error()}";
                _failed = true;
                return;
            }

            Trace("class registered");

            // 不能把另一个线程的窗口设为父/拥有者：创建时会同步等待该线程处理消息，
            // 而启动阶段它正被占用。这里使用独立的置顶工具窗口，位置由调用方按屏幕坐标给出。
            _hwnd = CreateWindowExW(WsExTopmost | WsExToolWindow | WsExNoActivate,
                classNamePtr, "", WsPopup | WsVisible,
                screenX, screenY, _width, _height, IntPtr.Zero, IntPtr.Zero,
                wndClass.hInstance, IntPtr.Zero);
            Trace($"window created hwnd={_hwnd} err={Marshal.GetLastWin32Error()}");
            if (_hwnd == IntPtr.Zero)
            {
                FailureReason = $"CreateWindowEx failed: {Marshal.GetLastWin32Error()}";
                _failed = true;
                return;
            }

            if (cornerRadius > 0)
            {
                var region = CreateRoundRectRgn(0, 0, _width + 1, _height + 1,
                    cornerRadius * 2, cornerRadius * 2);
                if (region != IntPtr.Zero)
                {
                    SetWindowRgn(_hwnd, region, true);
                }
            }

            Trace("region applied");

            var screenDc = GetDC(_hwnd);
            memDc = CreateCompatibleDC(screenDc);
            bitmap = CreateFrameBitmap(screenDc, _width, _height, out var bits);
            Trace($"dc={screenDc} memDc={memDc} dib={bitmap} bits={bits}");
            ReleaseDC(_hwnd, screenDc);
            SelectObject(memDc, bitmap);
            _frameBits = bits;
            _memDc = memDc;

            SetTimer(_hwnd, TimerId, FrameIntervalMs, IntPtr.Zero);
            Trace("timer set");
            _windowReady.Set();

            while (GetMessageW(out var message, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref message);
                DispatchMessageW(ref message);
            }
        }
        catch (Exception exception)
        {
            FailureReason = exception.ToString();
            Trace("exception: " + exception);
            _failed = true;
            _windowReady.Set();
        }
        finally
        {
            _windowReady.Set();
            if (_hwnd != IntPtr.Zero)
            {
                KillTimer(_hwnd, TimerId);
            }

            if (memDc != IntPtr.Zero)
            {
                DeleteDC(memDc);
            }

            if (bitmap != IntPtr.Zero)
            {
                DeleteObject(bitmap);
            }

            UnregisterClassW(classNamePtr, GetModuleHandle(null));
            Marshal.FreeHGlobal(classNamePtr);
            _memDc = IntPtr.Zero;
            _frameBits = IntPtr.Zero;
        }
    }

    private IntPtr _memDc;
    private IntPtr _frameBits;

    private static void Trace(string message)
    {
        try
        {
            File.AppendAllText(LogPath, $"{DateTime.Now:HH:mm:ss.fff} {message}{Environment.NewLine}");
        }
        catch (Exception)
        {
            // 诊断日志不可写时忽略
        }
    }

    /// <summary>原生窗口创建过程的诊断日志路径，便于在无调试器的机器上定位问题。</summary>
    public static string LogPath { get; } =
        Path.Combine(Path.GetTempPath(), "ported-splash-native.log");

    private static IntPtr CreateFrameBitmap(IntPtr referenceDc, int width, int height, out IntPtr bits)
    {
        var info = new BitmapInfo
        {
            bmiHeader = new BitmapInfoHeader
            {
                biSize = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
                biWidth = width,
                biHeight = -height,
                biPlanes = 1,
                biBitCount = 32,
                biCompression = DibRgbColors,
                biSizeImage = (uint)(width * height * 4)
            }
        };
        return CreateDIBSection(referenceDc, ref info, 0, out bits, IntPtr.Zero, 0);
    }

    private IntPtr WindowProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        switch (message)
        {
            case WmTimer:
                if (!_disposed && _frameBits != IntPtr.Zero && _latest.TryRead(_renderPixels))
                {
                    CopyFrameToBitmap(_renderPixels, _frameBits, _width, _height);
                    Interlocked.Increment(ref _paintedFrames);
                    InvalidateRect(hwnd, IntPtr.Zero, false);
                }

                return IntPtr.Zero;
            case WmPaint:
                Paint(hwnd);
                return IntPtr.Zero;
            case WmPrintClient:
                // 供截图工具捕获窗口内容，也便于自动化验证
                if (_memDc != IntPtr.Zero)
                {
                    BitBlt(wParam, 0, 0, _width, _height, _memDc, 0, 0, Srccopy);
                }

                return IntPtr.Zero;
            case WmClose:
                DestroyWindow(hwnd);
                return IntPtr.Zero;
            case WmDestroy:
                KillTimer(hwnd, TimerId);
                PostQuitMessage(0);
                return IntPtr.Zero;
        }

        return DefWindowProcW(hwnd, message, wParam, lParam);
    }

    private void Paint(IntPtr hwnd)
    {
        var paint = new PaintStruct { rgbReserved = new byte[32] };
        var dc = BeginPaint(hwnd, ref paint);
        if (dc != IntPtr.Zero && _memDc != IntPtr.Zero)
        {
            BitBlt(dc, 0, 0, _width, _height, _memDc, 0, 0, Srccopy);
        }

        EndPaint(hwnd, ref paint);
    }

    private static void CopyFrameToBitmap(byte[] pixels, IntPtr bits, int width, int height)
    {
        var rowBytes = width * 4;
        for (var y = 0; y < height; y++)
        {
            Marshal.Copy(pixels, y * rowBytes, IntPtr.Add(bits, y * rowBytes), rowBytes);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cancellation.Cancel();

        if (_hwnd != IntPtr.Zero)
        {
            PostMessageW(_hwnd, WmClose, IntPtr.Zero, IntPtr.Zero);
        }

        if (_process != null)
        {
            try
            {
                if (!_process.HasExited)
                {
                    _process.Kill(true);
                }
            }
            catch (Exception)
            {
                // 进程可能已经退出
            }

            try
            {
                _process.StandardInput.Close();
            }
            catch (Exception)
            {
                // 管道可能已经断开
            }
        }

        if (_windowThread.IsAlive)
        {
            _windowThread.Join(TimeSpan.FromSeconds(2));
        }

        _process?.Dispose();
        _cancellation.Dispose();
        _windowReady.Dispose();
    }

    private delegate IntPtr WndProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClassEx
    {
        public uint cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public IntPtr lpszMenuName;
        public IntPtr lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PointStruct
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public PointStruct pt;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PaintStruct
    {
        public IntPtr hdc;
        public int fErase;
        public Rect rcPaint;
        public int fRestore;
        public int fIncUpdate;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] rgbReserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public BitmapInfoHeader bmiHeader;
        public uint bmiColors;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassExW(ref WndClassEx wndClass);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool UnregisterClassW(IntPtr className, IntPtr instance);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(int exStyle, IntPtr className, string windowName,
        int style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance,
        IntPtr param);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProcW(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern void PostQuitMessage(int exitCode);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessageW(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr SetTimer(IntPtr hwnd, int id, int interval, IntPtr callback);

    [DllImport("user32.dll")]
    private static extern bool KillTimer(IntPtr hwnd, int id);

    [DllImport("user32.dll")]
    private static extern bool InvalidateRect(IntPtr hwnd, IntPtr rect, bool erase);

    [DllImport("user32.dll")]
    private static extern IntPtr BeginPaint(IntPtr hwnd, ref PaintStruct paint);

    [DllImport("user32.dll")]
    private static extern bool EndPaint(IntPtr hwnd, ref PaintStruct paint);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);

    [DllImport("user32.dll")]
    private static extern int GetMessageW(out Message message, IntPtr hwnd, uint filterMin, uint filterMax);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref Message message);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessageW(ref Message message);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom,
        int widthEllipse, int heightEllipse);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage,
        out IntPtr bits, IntPtr section, uint offset);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(IntPtr destDc, int x, int y, int width, int height, IntPtr srcDc,
        int srcX, int srcY, uint rop);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? moduleName);
}
