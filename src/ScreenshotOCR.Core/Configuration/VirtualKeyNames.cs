namespace ScreenshotOCR.Core.Configuration;

/// <summary>
/// 把 Win32 Virtual-Key Code（RegisterHotKey 用的整數鍵碼）轉成人類看得懂的名稱，
/// 只用在 <see cref="HotkeyDefinition.ToString"/> 產生 UI 顯示文字（例如設定視窗裡的
/// 「Alt+F1」文字方塊）。只涵蓋一般使用者可能會設成快捷鍵主鍵的按鍵範圍（功能鍵、英數字、
/// 少數控制鍵），沒列到的鍵碼一律印出十六進位數值，不會噴例外。
/// </summary>
public static class VirtualKeyNames
{
    public static string ToDisplayName(int virtualKeyCode) => virtualKeyCode switch
    {
        >= 0x70 and <= 0x87 => $"F{virtualKeyCode - 0x6F}", // VK_F1(0x70)..VK_F24(0x87)，減 0x6F 還原成 1..24
        >= 0x30 and <= 0x39 => ((char)virtualKeyCode).ToString(), // VK_0..VK_9 的鍵碼剛好等於 ASCII '0'..'9'
        >= 0x41 and <= 0x5A => ((char)virtualKeyCode).ToString(), // VK_A..VK_Z 的鍵碼剛好等於 ASCII 'A'..'Z'
        0x20 => "Space",
        0x1B => "Esc",
        0x2E => "Delete",
        0x2D => "Insert",
        0x24 => "Home",
        0x23 => "End",
        0x21 => "PageUp",
        0x22 => "PageDown",
        _ => $"VK_0x{virtualKeyCode:X2}", // 沒特別處理的鍵碼，至少印出十六進位值方便除錯
    };
}
