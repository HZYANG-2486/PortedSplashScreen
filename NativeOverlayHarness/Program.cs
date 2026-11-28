using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using PortedSplashScreen.Services;

namespace NativeOverlayHarness;

/// <summary>
/// 在真实 Windows 桌面上验证 NativeVideoOverlay：
/// 1. 子窗口位置与请求的媒体区域一致；
/// 2. 圆角区域裁剪正确；
/// 3. 主线程（模拟 Avalonia UI 线程）被阻塞时画面仍继续推进。
/// </summary>
internal static class Program
{
    private const int WsOverlappedWindow = 0x00CF0000;
    private const int SwShow = 5;
    private const uint PmRemove = 0x0001;
    private const int PwRenderFullContent = 2;

    private static readonly List<(string Name, bool Passed, string Detail)> Results = [];

    private static int Main(string[] args)
    {
        var videoPath = args.ElementAtOrDefault(0) ?? "sample.mp4";
        var ffmpegPath = args.ElementAtOrDefault(1) ?? "ffmpeg";
        var outputDir = args.ElementAtOrDefault(2) ?? "artifacts";
        var scaleArg = args.ElementAtOrDefault(3) ?? Environment.GetEnvironmentVariable("NATIVE_OVERLAY_SCALE");
        var scaleOverride = 0.0;
        if (!string.IsNullOrWhiteSpace(scaleArg))
        {
            double.TryParse(scaleArg, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out scaleOverride);
        }

        Directory.CreateDirectory(outputDir);
        TryDelete(NativeVideoOverlay.LogPath);
        if (!OperatingSystem.IsWindows())
        {
            Console.WriteLine("SKIP: 非 Windows 环境");
            return 0;
        }

        SetProcessDpiAwarenessContext(new IntPtr(-4));

        var className = "PortedSplashHarness_" + Guid.NewGuid().ToString("N");
        var brush = CreateSolidBrush(0x00FFFFFF);
        var instance = GetModuleHandle(null);
        var classNamePtr = Marshal.StringToHGlobalUni(className);
        IntPtr hwnd = IntPtr.Zero;
        NativeVideoOverlay? overlay = null;
        var exitCode = 1;
        try
        {
            var wndClass = new WndClassEx
            {
                cbSize = (uint)Marshal.SizeOf<WndClassEx>(),
                lpfnWndProc = _wndProcPtr,
                hInstance = instance,
                hbrBackground = brush,
                lpszClassName = classNamePtr
            };
            Require(RegisterClassExW(ref wndClass) != 0, "注册测试窗口类");

            hwnd = CreateWindowExW(0, classNamePtr, "PortedSplashScreen Native Overlay Harness",
                WsOverlappedWindow, 80, 80, 920, 700, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
            Require(hwnd != IntPtr.Zero, "创建测试窗口");
            ShowWindow(hwnd, SwShow);
            UpdateWindow(hwnd);
            Pump(300);

            var actualScaling = GetDpiForWindow(hwnd) / 96.0;
            // 托管运行器无法把系统缩放改成 150%，这里按指定缩放换算 DIP→像素，
            // 用于验证高 DPI 下的取整、尺寸与圆角半径；标签中同时打印真实缩放。
            var scaling = scaleOverride > 0 ? scaleOverride : actualScaling;
            var width = (int)Math.Round(480 * scaling);
            var height = (int)Math.Round(560 * scaling);
            var x = (int)Math.Round(24 * scaling);
            var y = (int)Math.Round(16 * scaling);
            var radius = NativeOverlayGeometry.ComputeCornerRadius(16, scaling);

            var clientOrigin = ClientToScreenPoint(hwnd, 0, 0);
            var origin = new Point(clientOrigin.X + x, clientOrigin.Y + y);
            overlay = NativeVideoOverlay.TryCreate(hwnd, origin.X, origin.Y, width, height, radius,
                videoPath, ffmpegPath, out var overlayError);
            Require(overlay != null, "创建原生播放子窗口", overlayError ?? "");
            if (overlay == null)
            {
                return Finish(outputDir);
            }

            Pump(1500);
            var framesBefore = overlay.PaintedFrames;
            Require(framesBefore > 0, "开始播放后已绘制帧", $"frames={framesBefore}");

            var windowRect = GetWindowRectOf(overlay.WindowHandle);
            Require(Math.Abs(windowRect.Left - origin.X) <= 1 &&
                    Math.Abs(windowRect.Top - origin.Y) <= 1 &&
                    Math.Abs(windowRect.Right - windowRect.Left - width) <= 1 &&
                    Math.Abs(windowRect.Bottom - windowRect.Top - height) <= 1,
                "子窗口位置与尺寸与请求一致",
                $"expected=({origin.X},{origin.Y},{width},{height}) " +
                $"actual=({windowRect.Left},{windowRect.Top},{windowRect.Right - windowRect.Left},{windowRect.Bottom - windowRect.Top})");

            var region = CreateRectRgn(0, 0, 1, 1);
            var regionType = GetWindowRgn(overlay.WindowHandle, region);
            Require(regionType != 0, "子窗口存在圆角区域", $"type={regionType}");
            Require(!PtInRegion(region, 0, 0) && !PtInRegion(region, width - 1, 0) &&
                    !PtInRegion(region, 0, height - 1) && !PtInRegion(region, width - 1, height - 1),
                "四个角被裁掉");
            Require(PtInRegion(region, width / 2, height / 2), "中心区域可见");
            DeleteObject(region);

            // 模拟 ClassIsland 启动时 UI 线程卡死：主线程 Sleep，期间消息循环完全停止
            var beforeImage = Capture(overlay.WindowHandle, width, height, Path.Combine(outputDir, "overlay_before.png"));
            var framesBeforeBlock = overlay.PaintedFrames;
            var stopwatch = Stopwatch.StartNew();
            Thread.Sleep(2000);
            stopwatch.Stop();
            var framesAfterBlock = overlay.PaintedFrames;
            var afterImage = Capture(overlay.WindowHandle, width, height, Path.Combine(outputDir, "overlay_after.png"));

            var advanced = framesAfterBlock - framesBeforeBlock;
            Require(advanced >= 10, "UI 线程阻塞期间画面仍在推进",
                $"blocked={stopwatch.ElapsedMilliseconds}ms frames+={advanced}");
            Require(beforeImage != null && afterImage != null && beforeImage != afterImage,
                "阻塞前后画面内容不同",
                $"hashBefore={beforeImage} hashAfter={afterImage}");

            Console.WriteLine($"SCALING: {scaling:0.##} actual={actualScaling:0.##} radius={radius}px");
            exitCode = Finish(outputDir);
        }
        catch (Exception exception)
        {
            Results.Add(("harness", false, exception.Message));
            Console.WriteLine(exception);
        }
        finally
        {
            overlay?.Dispose();
            if (hwnd != IntPtr.Zero)
            {
                DestroyWindow(hwnd);
            }

            UnregisterClassW(classNamePtr, instance);
            if (brush != IntPtr.Zero)
            {
                DeleteObject(brush);
            }

            Marshal.FreeHGlobal(classNamePtr);
            Pump(200);
        }

        return exitCode;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception)
        {
            // 忽略清理失败
        }
    }

    private static void Require(bool condition, string name, string detail = "")
    {
        Results.Add((name, condition, detail));
        Console.WriteLine($"{(condition ? "PASS" : "FAIL")}: {name} {detail}");
    }

    private static int Finish(string outputDir)
    {
        try
        {
            if (File.Exists(NativeVideoOverlay.LogPath))
            {
                var log = File.ReadAllText(NativeVideoOverlay.LogPath);
                Console.WriteLine("NATIVE LOG:");
                Console.WriteLine(log);
                File.Copy(NativeVideoOverlay.LogPath, Path.Combine(outputDir, "native-window.log"), true);
            }
        }
        catch (Exception)
        {
            // 诊断日志读取失败不影响结果
        }

        var failed = Results.Count(r => !r.Passed);
        var json = JsonSerializer.Serialize(new
        {
            passed = Results.Count - failed,
            failed,
            results = Results.Select(r => new { r.Name, r.Passed, r.Detail })
        }, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(outputDir, "results.json"), json);
        Console.WriteLine(failed == 0 ? "RESULT: PASS" : "RESULT: FAIL");
        return failed == 0 ? 0 : 1;
    }

    private static void Pump(int milliseconds)
    {
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.ElapsedMilliseconds < milliseconds)
        {
            while (PeekMessage(out var message, IntPtr.Zero, 0, 0, PmRemove))
            {
                TranslateMessage(ref message);
                DispatchMessageW(ref message);
            }

            Thread.Sleep(5);
        }
    }

    private static Point ClientToScreenPoint(IntPtr hwnd, int x, int y)
    {
        var point = new PointStruct { X = x, Y = y };
        ClientToScreen(hwnd, ref point);
        return new Point(point.X, point.Y);
    }

    private static RectStruct GetWindowRectOf(IntPtr hwnd)
    {
        GetWindowRect(hwnd, out var rect);
        return rect;
    }

    private static long? Capture(IntPtr hwnd, int width, int height, string path)
    {
        try
        {
            using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using var graphics = Graphics.FromImage(bitmap);
            var hdc = graphics.GetHdc();
            var ok = PrintWindow(hwnd, hdc, PwRenderFullContent);
            graphics.ReleaseHdc(hdc);
            if (!ok)
            {
                return null;
            }

            bitmap.Save(path, ImageFormat.Png);
            return ComputeHash(bitmap);
        }
        catch (Exception exception)
        {
            Console.WriteLine($"CAPTURE FAILED: {exception.Message}");
            return null;
        }
    }

    private static long ComputeHash(Bitmap bitmap)
    {
        long hash = 17;
        for (var y = 0; y < bitmap.Height; y += 7)
        {
            for (var x = 0; x < bitmap.Width; x += 7)
            {
                var color = bitmap.GetPixel(x, y);
                hash = hash * 31 + color.ToArgb();
            }
        }

        return hash;
    }

    private static readonly WndProcDelegate WndProc = (hwnd, message, wParam, lParam) =>
    {
        if (message == 0x0002)
        {
            PostQuitMessage(0);
            return IntPtr.Zero;
        }

        return DefWindowProcW(hwnd, message, wParam, lParam);
    };

    private static readonly IntPtr _wndProcPtr = Marshal.GetFunctionPointerForDelegate(WndProc);

    private delegate IntPtr WndProcDelegate(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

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
    private struct RectStruct
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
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

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassExW(ref WndClassEx wndClass);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool UnregisterClassW(IntPtr className, IntPtr instance);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(int exStyle, IntPtr className, string windowName,
        int style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance,
        IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int command);

    [DllImport("user32.dll")]
    private static extern bool UpdateWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProcW(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern void PostQuitMessage(int exitCode);

    [DllImport("user32.dll")]
    private static extern bool PeekMessage(out Message message, IntPtr hwnd, uint filterMin, uint filterMax,
        uint removeMessage);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref Message message);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessageW(ref Message message);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hwnd, ref PointStruct point);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out RectStruct rect);

    [DllImport("user32.dll")]
    private static extern int GetWindowRgn(IntPtr hwnd, IntPtr region);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport("gdi32.dll")]
    private static extern bool PtInRegion(IntPtr region, int x, int y);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateSolidBrush(int color);

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, int flags);

    [DllImport("user32.dll")]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? moduleName);
}
