namespace ScreenshotOCR.Core.Models;

/// <summary>
/// 單一實體螢幕的資訊，由 Capture 層的 MonitorEnumerator 透過 Win32
/// EnumDisplayMonitors／GetMonitorInfo 列舉取得。
/// </summary>
/// <param name="Handle">
/// Win32 HMONITOR 控制代碼。呼叫 Windows.Graphics.Capture 的
/// IGraphicsCaptureItemInterop.CreateForMonitor 時要用這個代碼指定要擷取哪一台螢幕。
/// </param>
/// <param name="Bounds">
/// 這台螢幕在虛擬螢幕座標系統下的範圍（實體像素）。程式必須是 Per-Monitor V2 DPI-aware
/// （見 App 專案的 app.manifest），這個範圍才會是真正的實體像素，不會被系統依 DPI 縮放虛擬化。
/// </param>
/// <param name="IsPrimary">是否為主螢幕（工作列所在、座標原點 (0,0) 的那一台）。</param>
public sealed record MonitorInfo(nint Handle, ScreenRect Bounds, bool IsPrimary);
