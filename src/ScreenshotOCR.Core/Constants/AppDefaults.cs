using ScreenshotOCR.Core.Configuration;
using ScreenshotOCR.Core.Enums;

namespace ScreenshotOCR.Core.Constants;

/// <summary>
/// 集中管理的預設值，對應規格書第 4 節（快捷鍵預設值）與第 6.3 節（設定檔）。
/// 所有魔術數字／字串都定義在這裡，其他程式碼一律引用這些具名常數，不直接寫死數值，
/// 方便日後要改預設快捷鍵或檔名格式時只需要改這一個檔案。
/// </summary>
public static class AppDefaults
{
    // Win32 Virtual-Key Codes（十六進位值定義在 winuser.h，這裡只列用得到的幾個）
    private const int VkF1 = 0x70;
    private const int VkF2 = 0x71;
    private const int VkF3 = 0x72;

    // 注意：VK_F4 (0x73) 刻意跳過不用，因為 Alt+F4 是 Windows 系統保留的「關閉視窗」快捷鍵，
    // 規格書明確要求不指派給本程式任何功能。MainWindow 的快捷鍵擷取邏輯也會擋掉使用者
    // 手動把某個功能改設成 Alt+F4。
    private const int VkF5 = 0x74;

    /// <summary>功能一預設快捷鍵：Alt+F1（矩形截圖 → 存入剪貼簿）。</summary>
    public static HotkeyDefinition CopyToClipboardHotkey { get; } = new(HotkeyModifiers.Alt, VkF1);

    /// <summary>功能二預設快捷鍵：Alt+F2（矩形截圖 → 自動存檔到資料夾）。</summary>
    public static HotkeyDefinition SaveToFolderHotkey { get; } = new(HotkeyModifiers.Alt, VkF2);

    /// <summary>功能三預設快捷鍵：Alt+F3（矩形截圖 → OCR → 存入剪貼簿）。</summary>
    public static HotkeyDefinition OcrToClipboardHotkey { get; } = new(HotkeyModifiers.Alt, VkF3);

    /// <summary>功能四預設快捷鍵：Alt+F5（矩形截圖 → 標註 → 存檔）。刻意跳過 Alt+F4。</summary>
    public static HotkeyDefinition AnnotateAndSaveHotkey { get; } = new(HotkeyModifiers.Alt, VkF5);

    /// <summary>預設圖片格式：Jpg（規格書 3 節：「檔案格式設定（jpg／png，預設 jpg）」）。</summary>
    public const ImageFileFormat FileFormat = ImageFileFormat.Jpg;

    /// <summary>設定檔檔名，存放於程式執行目錄下（規格書 6.3 節，不使用 %AppData% 等系統路徑）。</summary>
    public const string SettingsFileName = "settings.json";

    /// <summary>
    /// 自動存檔的檔名時間戳記格式：yyyymmdd_hhmmss（例如 20260819_104501）。
    /// FileNamingService 用這個格式產生檔名，同一秒內第二次存檔才會另外加上流水號後綴。
    /// </summary>
    public const string FileNameTimestampFormat = "yyyyMMdd_HHmmss";
}
