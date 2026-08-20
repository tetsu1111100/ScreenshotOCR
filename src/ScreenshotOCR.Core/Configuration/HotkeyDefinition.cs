using ScreenshotOCR.Core.Enums;

namespace ScreenshotOCR.Core.Configuration;

/// <summary>
/// 一組快捷鍵定義：修飾鍵組合 + Win32 Virtual-Key Code。
/// 之所以直接存 Win32 的 VK code（而不是 WPF 的 Key enum），是因為全域快捷鍵註冊
/// （GlobalHotkeyManager）本來就是直接呼叫 Win32 的 RegisterHotKey API，用同一套數值可以
/// 省去在 WPF Key ↔ VK code 之間來回轉換；只有在 MainWindow 顯示「目前設定的是哪個按鍵」
/// 這種 UI 文字時，才需要轉成人看得懂的名稱（見 <see cref="VirtualKeyNames"/>）。
/// </summary>
/// <param name="Modifiers">修飾鍵組合（可同時按多個，例如 Alt+Ctrl）。</param>
/// <param name="VirtualKeyCode">主鍵的 Win32 Virtual-Key Code（例如 F1 = 0x70）。</param>
public sealed record HotkeyDefinition(HotkeyModifiers Modifiers, int VirtualKeyCode)
{
    /// <summary>
    /// 組成人類可讀的顯示文字，例如 "Alt+F1"。用於 MainWindow 的快捷鍵欄位顯示。
    /// 修飾鍵固定照 Ctrl → Alt → Shift → Win 的順序輸出，讓同一組合永遠顯示成同樣的字串。
    /// </summary>
    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
        parts.Add(VirtualKeyNames.ToDisplayName(VirtualKeyCode));
        return string.Join("+", parts);
    }
}
