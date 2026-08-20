namespace ScreenshotOCR.Core.Enums;

/// <summary>
/// 截圖存檔時使用的圖片格式（規格書 3、5.2 節：功能二／功能四的檔案格式設定，預設 Jpg）。
/// 存放在 <see cref="ScreenshotOCR.Core.Configuration.AppSettings.ImageFormat"/>，
/// 由 App 層的 ImageConversion.Encode 依這個值選擇要用 JpegBitmapEncoder 還是 PngBitmapEncoder。
/// </summary>
public enum ImageFileFormat
{
    /// <summary>JPEG，有損壓縮但檔案較小，預設格式。</summary>
    Jpg,

    /// <summary>PNG，無損壓縮，適合文字/線條較多、需要清晰邊緣的截圖。</summary>
    Png,
}
