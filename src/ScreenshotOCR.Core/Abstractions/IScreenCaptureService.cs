using ScreenshotOCR.Core.Models;

namespace ScreenshotOCR.Core.Abstractions;

/// <summary>
/// 螢幕擷取服務。目前唯一實作是 ScreenshotOCR.Capture 專案的 WindowsGraphicsCaptureService
/// （以 Windows.Graphics.Capture API 為基礎）。實作須確保「所見即所得」（規格書核心原則）：
/// 不論單螢幕、多螢幕、不同 DPI 縮放比例，或透過 RDP 遠端連線操作，傳入的虛擬螢幕座標範圍
/// 必須與傳回影像內容完全一致，不得跑版、模糊或抓錯畫面。
/// </summary>
public interface IScreenCaptureService
{
    /// <summary>列出目前所有實體螢幕（虛擬螢幕座標系統下的範圍），供選取畫面判斷要覆蓋哪些螢幕使用。</summary>
    IReadOnlyList<MonitorInfo> GetMonitors();

    /// <summary>
    /// 擷取指定虛擬螢幕座標範圍的畫面內容。範圍可以橫跨多個螢幕，實作內部會依需要
    /// 分別擷取每一台涉及的螢幕，再依座標裁切、合成成單一張圖片回傳。
    /// </summary>
    Task<CapturedImage> CaptureRegionAsync(ScreenRect region, CancellationToken cancellationToken = default);
}
