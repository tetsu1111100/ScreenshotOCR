namespace ScreenshotOCR.Core.Enums;

/// <summary>
/// 快捷鍵的修飾鍵組合。
/// 對應 Win32 RegisterHotKey 的 MOD_* 旗標值，數值刻意與 Win32 API 定義完全相同，
/// 這樣 <see cref="ScreenshotOCR.App.Services.GlobalHotkeyManager"/> 呼叫
/// RegisterHotKey 時可以直接把這個 enum 轉成 uint 傳進去，不需要再寫一份對照表做轉換。
/// 標記為 [Flags] 是因為使用者可以同時按住多個修飾鍵（例如 Ctrl+Alt+F1）。
/// </summary>
[Flags]
public enum HotkeyModifiers
{
    /// <summary>沒有按任何修飾鍵。單獨這個值不會被視為有效的快捷鍵（見 MainWindow 的快捷鍵擷取邏輯）。</summary>
    None = 0x0000,

    /// <summary>Alt 鍵。對應 Win32 MOD_ALT。四個預設快捷鍵（Alt+F1~F3、F5）都使用這個修飾鍵。</summary>
    Alt = 0x0001,

    /// <summary>Ctrl 鍵。對應 Win32 MOD_CONTROL。</summary>
    Control = 0x0002,

    /// <summary>Shift 鍵。對應 Win32 MOD_SHIFT。</summary>
    Shift = 0x0004,

    /// <summary>Windows 鍵。對應 Win32 MOD_WIN。</summary>
    Win = 0x0008,
}
