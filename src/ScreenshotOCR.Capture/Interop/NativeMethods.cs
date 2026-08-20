using System.Runtime.InteropServices;

namespace ScreenshotOCR.Capture.Interop;

/// <summary>
/// user32.dll 的 P/Invoke 宣告，只用來列舉螢幕（EnumDisplayMonitors + GetMonitorInfo）。
/// 這是傳統 Win32 API，跟 Windows.Graphics.Capture 的 WinRT 介面是兩回事，不需要 CsWinRT 投影。
/// </summary>
internal static class NativeMethods
{
    /// <summary>EnumDisplayMonitors 每列舉到一台螢幕就會呼叫一次的回呼函式；回傳 true 代表繼續列舉下一台。</summary>
    public delegate bool MonitorEnumProc(nint hMonitor, nint hdcMonitor, ref RECT lprcMonitor, nint dwData);

    /// <summary>對應 Win32 RECT 結構，單位是實體像素。Right/Bottom 是「不含」的邊界（同 ScreenRect 的語意）。</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    /// <summary>
    /// 對應 Win32 MONITORINFOEXW 結構。cbSize 必須在呼叫 GetMonitorInfo 前先填成
    /// 這個結構本身的大小，這是 Win32 API 常見的「版本協商」慣例，讓 API 知道呼叫端
    /// 用的是哪一個版本的結構。
    /// </summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    /// <summary>dwFlags 裡代表「這是主螢幕」的位元旗標。</summary>
    public const uint MONITORINFOF_PRIMARY = 0x1;

    /// <summary>列舉所有螢幕。hdc/lprcClip 傳 0 代表列舉整個虛擬桌面涵蓋到的所有螢幕，不做裁切。</summary>
    [DllImport("user32.dll")]
    public static extern bool EnumDisplayMonitors(nint hdc, nint lprcClip, MonitorEnumProc lpfnEnum, nint dwData);

    /// <summary>依 HMONITOR 取得該螢幕的詳細資訊（範圍、是否為主螢幕等）。呼叫前 lpmi.cbSize 必須先設好。</summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern bool GetMonitorInfo(nint hMonitor, ref MONITORINFOEX lpmi);
}
