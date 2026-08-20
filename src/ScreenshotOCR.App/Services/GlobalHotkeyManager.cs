using System.Windows.Interop;
using ScreenshotOCR.App.Interop;
using ScreenshotOCR.Core.Configuration;
using ScreenshotOCR.Core.Enums;

namespace ScreenshotOCR.App.Services;

/// <summary>
/// 全域快捷鍵管理：不論目前哪個視窗（甚至哪個其他程式）有焦點，只要按下設定的快捷鍵組合
/// 就要觸發對應功能，這就是「全域」快捷鍵——Win32 的 RegisterHotKey API 正是做這件事的
/// 標準做法，但它要求呼叫端提供一個視窗控制代碼（HWND）來接收 WM_HOTKEY 訊息。
///
/// 因為 App 本身平常沒有任何可見視窗（常駐在系統匣），這裡建立一個「訊息專用視窗」
/// （HwndSource，ParentWindow 設成 HWND_MESSAGE 這個特殊值 -3）：它完全不會顯示在畫面上，
/// 純粹只是用來收系統訊息的一個隱形視窗，剛好符合 RegisterHotKey 的需求。
///
/// 快捷鍵衝突（跟其他程式的快捷鍵撞在一起）不偵測、不提示，是規格書第 4 節備註的明確要求：
/// RegisterHotKey 失敗時就單純不把這個 id 記進 _registeredIds，之後收到對應按鍵也不會有
/// 任何反應，使用者要自己發現並避開衝突。
/// </summary>
public sealed class GlobalHotkeyManager : IDisposable
{
    /// <summary>Win32 定義的特殊父視窗代碼：代表「訊息專用視窗」，不會出現在畫面或工作列上。</summary>
    private static readonly nint HwndMessage = -3;

    private readonly HwndSource _messageWindow;

    /// <summary>目前已成功註冊的快捷鍵：Win32 hotkey id → 對應的功能。</summary>
    private readonly Dictionary<int, CaptureFunction> _registeredIds = new();

    /// <summary>快捷鍵被按下時觸發，攜帶是哪一個功能（App.xaml.cs 訂閱這個事件來實際執行截圖流程）。</summary>
    public event Action<CaptureFunction>? HotkeyPressed;

    public GlobalHotkeyManager()
    {
        var parameters = new HwndSourceParameters("ScreenshotOCR.HotkeyWindow")
        {
            WindowStyle = 0,
            ParentWindow = HwndMessage,
        };

        _messageWindow = new HwndSource(parameters);
        // AddHook 讓這個 HwndSource 收到任何 Win32 訊息時都會先呼叫 WndProc，
        // 這是 WPF 攔截原生 Windows 訊息（例如這裡要攔截的 WM_HOTKEY）的標準做法。
        _messageWindow.AddHook(WndProc);
    }

    /// <summary>依目前設定重新註冊全部四個功能的快捷鍵。呼叫前會先把舊的全部取消註冊，用於 App 啟動時，以及使用者在設定視窗改了任何快捷鍵之後。</summary>
    public void RegisterAll(HotkeySettings hotkeys)
    {
        UnregisterAll();
        Register(CaptureFunction.CopyToClipboard, hotkeys.CopyToClipboardHotkey);
        Register(CaptureFunction.SaveToFolder, hotkeys.SaveToFolderHotkey);
        Register(CaptureFunction.OcrToClipboard, hotkeys.OcrToClipboardHotkey);
        Register(CaptureFunction.AnnotateAndSave, hotkeys.AnnotateAndSaveHotkey);
    }

    private void Register(CaptureFunction function, HotkeyDefinition hotkey)
    {
        // 直接把 CaptureFunction 這個 enum 的數值（1~4）當成 Win32 hotkey id 使用，
        // 這樣收到 WM_HOTKEY 時可以直接用 wParam 反查回是哪個功能，不需要另外維護對照表。
        var id = (int)function;
        var modifiers = (uint)hotkey.Modifiers | NativeMethods.MOD_NOREPEAT;

        if (NativeMethods.RegisterHotKey(_messageWindow.Handle, id, modifiers, (uint)hotkey.VirtualKeyCode))
        {
            _registeredIds[id] = function;
        }
        // 註冊失敗（通常是跟其他程式的快捷鍵衝突）就靜靜略過，不記錄、不提示，
        // 對應規格書「快捷鍵發生與其他軟體衝突時，不做偵測或提示」的要求。
    }

    /// <summary>取消目前全部已註冊的快捷鍵。</summary>
    public void UnregisterAll()
    {
        foreach (var id in _registeredIds.Keys)
        {
            NativeMethods.UnregisterHotKey(_messageWindow.Handle, id);
        }

        _registeredIds.Clear();
    }

    /// <summary>訊息迴圈攔截函式：收到 WM_HOTKEY 時，用 wParam（就是註冊時的 id）反查是哪個功能，觸發 HotkeyPressed 事件。</summary>
    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && _registeredIds.TryGetValue((int)wParam, out var function))
        {
            handled = true;
            HotkeyPressed?.Invoke(function);
        }

        return nint.Zero;
    }

    public void Dispose()
    {
        UnregisterAll();
        _messageWindow.Dispose();
    }
}

/// <summary>
/// 對應四個功能各自的快捷鍵設定，從 <see cref="AppSettings"/> 投影而來。
/// 獨立出這個型別只是為了讓 <see cref="GlobalHotkeyManager.RegisterAll"/> 的參數簽章
/// 更明確地表達「我只需要這四個快捷鍵欄位」，不用整包 AppSettings（含資料夾路徑、圖片格式
/// 等跟快捷鍵無關的設定）傳進來。
/// </summary>
public sealed record HotkeySettings(
    HotkeyDefinition CopyToClipboardHotkey,
    HotkeyDefinition SaveToFolderHotkey,
    HotkeyDefinition OcrToClipboardHotkey,
    HotkeyDefinition AnnotateAndSaveHotkey)
{
    public static HotkeySettings From(AppSettings settings) => new(
        settings.CopyToClipboardHotkey,
        settings.SaveToFolderHotkey,
        settings.OcrToClipboardHotkey,
        settings.AnnotateAndSaveHotkey);
}
