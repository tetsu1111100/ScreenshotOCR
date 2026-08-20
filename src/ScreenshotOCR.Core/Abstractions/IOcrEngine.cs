using ScreenshotOCR.Core.Models;

namespace ScreenshotOCR.Core.Abstractions;

/// <summary>
/// OCR 文字辨識引擎抽象介面。本階段僅實作 Windows.Media.Ocr（見 ScreenshotOCR.Ocr 專案的
/// WindowsMediaOcrEngine），未來若要替換或串接其他引擎（開源 OCR、雲端 AI 服務），
/// 只需要新增另一個實作這個介面的類別，App 層呼叫端（App.xaml.cs 的 OnHotkeyPressed）
/// 完全不用改，符合規格書第 7 節「架構須預留擴充彈性」的要求。
/// </summary>
public interface IOcrEngine
{
    /// <summary>
    /// 對擷取到的畫面內容執行文字辨識，回傳純文字結果（含換行，對應每一行辨識結果）。
    /// </summary>
    Task<string> RecognizeTextAsync(CapturedImage image, CancellationToken cancellationToken = default);
}
