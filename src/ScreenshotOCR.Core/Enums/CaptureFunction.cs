namespace ScreenshotOCR.Core.Enums;

/// <summary>
/// 對應規格書「功能一～功能四」的四個截圖功能。
/// 數值刻意固定（1~4）且直接當成 Win32 RegisterHotKey 的 id 使用：
/// GlobalHotkeyManager 註冊快捷鍵時用這個 enum 的整數值當 id，
/// 收到 WM_HOTKEY 訊息時再用同一個 id 反查回是哪個功能被觸發，兩邊靠這組固定數值對應，
/// 不需要額外維護一份 id ↔ 功能的對照表。
/// </summary>
public enum CaptureFunction
{
    /// <summary>功能一（預設 Alt+F1）：矩形截圖後直接存入剪貼簿（圖片）。</summary>
    CopyToClipboard = 1,

    /// <summary>功能二（預設 Alt+F2）：矩形截圖後自動存檔到設定的資料夾，並開啟/置頂該資料夾視窗。</summary>
    SaveToFolder = 2,

    /// <summary>功能三（預設 Alt+F3）：矩形截圖後執行 OCR，辨識出的文字存入剪貼簿。</summary>
    OcrToClipboard = 3,

    /// <summary>功能四（預設 Alt+F5）：矩形截圖後進入標註模式，標註完成後可存剪貼簿／資料夾／另存新檔。</summary>
    AnnotateAndSave = 4,
}
