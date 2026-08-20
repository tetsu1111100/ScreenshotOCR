using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;

namespace ScreenshotOCR.App.Services;

/// <summary>
/// 系統剪貼簿存取，包裝 WPF 的 <see cref="Clipboard"/>，功能一／三／四的「存入剪貼簿」都靠這裡。
/// Windows 剪貼簿是全系統共用的資源，常有其他程式（尤其是有剪貼簿管理/同步功能的軟體，
/// 例如雲端剪貼簿工具）短暫佔用它而導致寫入失敗（丟出 COMException），這種情況通常
/// 稍等一下再試就會成功，所以這裡加了簡單的重試機制，提高「使用者按下快捷鍵後東西真的
/// 有進到剪貼簿」的成功率，而不是讓截圖動作因為這種瞬間的系統忙碌而整個失敗。
/// </summary>
public static class ClipboardService
{
    /// <summary>把圖片存入剪貼簿（功能一、功能四）。</summary>
    public static void SetImage(BitmapSource image) => WithRetry(() => Clipboard.SetImage(image));

    /// <summary>把純文字存入剪貼簿（功能三：OCR 辨識結果）。</summary>
    public static void SetText(string text) => WithRetry(() => Clipboard.SetText(text));

    private static void WithRetry(Action action)
    {
        const int maxAttempts = 5;
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (COMException) when (attempt < maxAttempts)
            {
                // 剪貼簿被其他程式短暫鎖住時，Windows 會回傳 CLIPBRD_E_CANT_OPEN，
                // 這裡包成 COMException；等 50ms 再試一次，通常鎖很快就會釋放。
                Thread.Sleep(50);
            }
        }
    }
}
