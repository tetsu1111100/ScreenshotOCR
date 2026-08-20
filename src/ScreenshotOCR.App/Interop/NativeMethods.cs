using System.Runtime.InteropServices;

namespace ScreenshotOCR.App.Interop;

/// <summary>
/// App 層用到的 user32.dll P/Invoke 宣告，涵蓋三件事：全域快捷鍵註冊、視窗以實體像素精確
/// 定位、把指定視窗帶到最上層。都是傳統 Win32 API，跟 Capture 專案用到的 WinRT/COM 互通
/// 完全無關。
/// </summary>
internal static class NativeMethods
{
    /// <summary>快捷鍵被按下時，訊息迴圈會收到的訊息代碼。GlobalHotkeyManager 的 WndProc 會攔截這個訊息。</summary>
    public const int WM_HOTKEY = 0x0312;

    /// <summary>註冊一個全域快捷鍵；id 用來識別是哪一個快捷鍵，之後 WM_HOTKEY 訊息的 wParam 就是這個 id。</summary>
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UnregisterHotKey(nint hWnd, int id);

    /// <summary>
    /// 加在 RegisterHotKey 的修飾鍵旗標上（用 OR 運算跟 HotkeyModifiers 疊加），
    /// 避免使用者按住快捷鍵不放時，WM_HOTKEY 訊息被系統重複觸發好幾次
    /// （不加這個旗標的話，長按 Alt+F1 可能會連續觸發多次截圖）。
    /// </summary>
    public const uint MOD_NOREPEAT = 0x4000;

    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private static readonly nint HWND_TOPMOST = new(-1);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    /// <summary>
    /// 以實體像素座標精確定位視窗，繞過 WPF Window.Left/Top 的 DPI 換算。
    /// WPF 視窗的 Left/Top/Width/Height 用的是 DIP（裝置無關像素），在 Per-Monitor V2
    /// 應用程式裡，同一個 DIP 值換算成實體像素會依「視窗目前在哪台螢幕」而不同，
    /// 而且視窗還沒實際移動過去之前，很難預先知道換算結果會是多少（雞生蛋蛋生雞的問題）。
    /// 這裡的解法是：視窗先隨便顯示出來，接著直接呼叫這個方法用 Win32 原生的 SetWindowPos
    /// 把視窗硬移到正確的實體像素位置與大小——SetWindowPos 的座標永遠是實體像素，
    /// 不會受 DPI 換算影響，這樣才能讓 SelectionOverlayWindow 精準對齊到每一台螢幕的邊界。
    /// </summary>
    public static void SetWindowBoundsPixels(nint hWnd, int x, int y, int width, int height)
    {
        SetWindowPos(hWnd, HWND_TOPMOST, x, y, width, height, SWP_NOZORDER | SWP_SHOWWINDOW);
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(nint hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint hWnd);

    private const int SW_RESTORE = 9;

    /// <summary>
    /// 把指定視窗帶到最上層並取得焦點（功能二／功能四存檔後，若目標資料夾視窗已開啟，
    /// 就是靠這個方法把既有視窗叫到前面，而不是重新開一個新視窗）。
    /// 若視窗目前是最小化狀態，先還原視窗，再設為前景視窗。
    /// </summary>
    public static void BringWindowToFront(nint hWnd)
    {
        if (IsIconic(hWnd))
        {
            ShowWindowAsync(hWnd, SW_RESTORE);
        }

        SetForegroundWindow(hWnd);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    /// <summary>取得目前滑鼠游標在虛擬螢幕座標系統下的位置（實體像素）。用來判斷選取畫面一開始要把鍵盤焦點放在哪一台螢幕的覆蓋視窗上。</summary>
    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out POINT lpPoint);
}
