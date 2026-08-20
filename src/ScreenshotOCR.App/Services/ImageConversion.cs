using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ScreenshotOCR.Core.Enums;
using ScreenshotOCR.Core.Models;

namespace ScreenshotOCR.App.Services;

/// <summary>
/// 在 Core 的 <see cref="CapturedImage"/>（純 byte[] 像素緩衝區，見該型別的說明）跟 WPF
/// 的影像型別之間轉換，是 App 層唯一「知道要怎麼把原始像素變成螢幕上看得到的圖片、或
/// 存成檔案」的地方。剪貼簿、標註視窗、自動存檔功能全部共用這裡的方法，避免同一段轉換邏輯
/// 在好幾個地方各寫一份。
/// </summary>
public static class ImageConversion
{
    /// <summary>
    /// 把原始 BGRA32 像素緩衝區轉成 WPF 的 <see cref="BitmapSource"/>，用於畫面顯示
    /// （標註視窗背景圖）或存進剪貼簿（Clipboard.SetImage 需要 BitmapSource）。
    /// 轉出來的 WriteableBitmap 呼叫了 Freeze()，讓它變成不可變、可以跨執行緒使用的物件
    /// （WPF 的影像物件預設綁定建立它的執行緒，Freeze 之後就沒有這個限制，用起來更安全）。
    /// </summary>
    public static BitmapSource ToBitmapSource(CapturedImage image)
    {
        var bitmap = new WriteableBitmap(image.Width, image.Height, 96, 96, PixelFormats.Bgra32, null);
        bitmap.WritePixels(new Int32Rect(0, 0, image.Width, image.Height), image.PixelsBgra32, image.Stride, 0);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>依設定的圖片格式（jpg/png）把影像編碼成檔案位元組，供功能二／功能四寫成實體檔案時使用。</summary>
    public static byte[] Encode(BitmapSource image, ImageFileFormat format)
    {
        BitmapEncoder encoder = format switch
        {
            ImageFileFormat.Png => new PngBitmapEncoder(),
            _ => new JpegBitmapEncoder { QualityLevel = 92 },
        };

        encoder.Frames.Add(BitmapFrame.Create(image));

        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    /// <summary>依格式回傳對應的副檔名（含開頭的點），供 FileNamingService 組檔名使用。</summary>
    public static string FileExtension(ImageFileFormat format) => format switch
    {
        ImageFileFormat.Png => ".png",
        _ => ".jpg",
    };
}
