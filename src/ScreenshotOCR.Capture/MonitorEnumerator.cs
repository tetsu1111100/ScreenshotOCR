using ScreenshotOCR.Capture.Interop;
using ScreenshotOCR.Core.Models;

namespace ScreenshotOCR.Capture;

/// <summary>
/// 列舉目前所有實體螢幕，包裝 Win32 的 EnumDisplayMonitors／GetMonitorInfo，回傳成專案
/// 自己的 <see cref="MonitorInfo"/> 型別（不外洩 Win32 結構）。
///
/// 重要前提：呼叫端（App 專案）必須是 Per-Monitor V2 DPI-aware（見 App 專案的
/// app.manifest 裡的 dpiAwareness 設定）。如果程式是 DPI-unaware（或只是 System-aware），
/// Windows 會把這裡取得的座標依系統對這個「不知道 DPI」的程式做虛擬化/縮放，導致算出來的
/// 螢幕範圍跟實際實體像素對不上，選取到的範圍跟最終截圖內容就會不一致（跑版），
/// 這正是規格書要求的「所見即所得」原則最容易被破壞的地方。
/// </summary>
public static class MonitorEnumerator
{
    public static IReadOnlyList<MonitorInfo> GetMonitors()
    {
        var monitors = new List<MonitorInfo>();

        // EnumDisplayMonitors 用回呼的方式列舉每一台螢幕；hdc/lprcClip 傳 0 代表列舉全部，不裁切。
        NativeMethods.EnumDisplayMonitors(0, 0, (nint hMonitor, nint _, ref NativeMethods.RECT rect, nint _) =>
        {
            var info = new NativeMethods.MONITORINFOEX
            {
                // Win32 慣例：呼叫前要先把結構大小填進 cbSize，讓 API 知道呼叫端要的是哪個版本的結構。
                cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MONITORINFOEX>(),
            };

            if (NativeMethods.GetMonitorInfo(hMonitor, ref info))
            {
                var bounds = new ScreenRect(
                    info.rcMonitor.Left,
                    info.rcMonitor.Top,
                    info.rcMonitor.Right - info.rcMonitor.Left,
                    info.rcMonitor.Bottom - info.rcMonitor.Top);

                var isPrimary = (info.dwFlags & NativeMethods.MONITORINFOF_PRIMARY) != 0;
                monitors.Add(new MonitorInfo(hMonitor, bounds, isPrimary));
            }

            return true; // 回傳 true 讓 EnumDisplayMonitors 繼續列舉下一台螢幕
        }, 0);

        return monitors;
    }
}
