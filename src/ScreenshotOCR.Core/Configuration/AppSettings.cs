using ScreenshotOCR.Core.Constants;
using ScreenshotOCR.Core.Enums;

namespace ScreenshotOCR.Core.Configuration;

/// <summary>
/// 對應主功能視窗（MainWindow）可設定的所有項目（規格書第 3 節、第 6.3 節）。
/// 這個物件會被 <see cref="ScreenshotOCR.Core.Settings.JsonSettingsStore"/> 整份序列化成
/// JSON，存放在程式執行目錄下的 settings.json；App 啟動時讀回來，使用者在設定視窗改動任何一項
/// 就立即整份重新存檔（App 沒有另外的「儲存」按鈕，屬於靜默即時存檔）。
/// </summary>
public sealed class AppSettings
{
    /// <summary>功能一：矩形截圖後直接存入剪貼簿的快捷鍵。預設 Alt+F1。</summary>
    public HotkeyDefinition CopyToClipboardHotkey { get; set; } = AppDefaults.CopyToClipboardHotkey;

    /// <summary>功能二：矩形截圖後自動存檔到資料夾的快捷鍵。預設 Alt+F2。</summary>
    public HotkeyDefinition SaveToFolderHotkey { get; set; } = AppDefaults.SaveToFolderHotkey;

    /// <summary>功能三：矩形截圖後執行 OCR、文字存入剪貼簿的快捷鍵。預設 Alt+F3。</summary>
    public HotkeyDefinition OcrToClipboardHotkey { get; set; } = AppDefaults.OcrToClipboardHotkey;

    /// <summary>功能四：矩形截圖後進入標註模式的快捷鍵。預設 Alt+F5（Alt+F4 保留給系統關閉視窗，不指派）。</summary>
    public HotkeyDefinition AnnotateAndSaveHotkey { get; set; } = AppDefaults.AnnotateAndSaveHotkey;

    /// <summary>
    /// 功能二／功能四的自動存檔資料夾。
    /// null 表示使用者從未在設定視窗指定過，此時所有存檔動作（含功能四的「存入指定資料夾」）
    /// 都會以「使用者桌面」路徑代入，對應規格書「首次執行、尚未設定過時，預設路徑為使用者桌面」。
    /// </summary>
    public string? SaveFolderPath { get; set; }

    /// <summary>自動存檔／標註存檔時使用的圖片格式（jpg 或 png），預設 Jpg。</summary>
    public ImageFileFormat ImageFormat { get; set; } = AppDefaults.FileFormat;
}
