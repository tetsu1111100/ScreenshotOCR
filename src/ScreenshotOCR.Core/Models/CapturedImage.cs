namespace ScreenshotOCR.Core.Models;

/// <summary>
/// 螢幕擷取結果的原始像素資料。格式固定為 BGRA32（每個像素依序是 藍、綠、紅、Alpha 四個 byte，
/// 每個 byte 一個 channel，總共 4 bytes/像素），且沒有列與列之間的 padding，所以每一列的位元組數
/// （stride）固定等於 Width * 4。
///
/// 這個型別刻意設計成不相依任何 UI 框架（沒有用到 WPF 的 BitmapSource 或 WinRT 的
/// SoftwareBitmap），純粹就是一個 byte 陣列加上寬高。這樣 Capture 層產生的結果，
/// Ocr 層（要轉成 Windows.Media.Ocr 的 SoftwareBitmap）跟 App 層（要轉成 WPF 的
/// WriteableBitmap 顯示/存檔）都可以各自用自己需要的方式轉換，Core/Capture 專案不需要
/// 額外參考 WPF 或 WinRT 的型別。
/// </summary>
public sealed class CapturedImage
{
    /// <summary>原始像素資料，長度固定為 Width * Height * 4。</summary>
    public required byte[] PixelsBgra32 { get; init; }

    /// <summary>圖片寬度（像素）。</summary>
    public required int Width { get; init; }

    /// <summary>圖片高度（像素）。</summary>
    public required int Height { get; init; }

    /// <summary>每一列佔用的位元組數（固定等於 Width * 4，因為沒有列間 padding）。</summary>
    public int Stride => Width * 4;
}
