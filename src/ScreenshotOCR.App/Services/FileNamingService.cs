using System.IO;
using ScreenshotOCR.Core.Constants;
using ScreenshotOCR.Core.Enums;

namespace ScreenshotOCR.App.Services;

/// <summary>
/// 依規格書 5.2 節規則產生存檔路徑：檔名固定是 yyyymmdd_hhmmss.ext（例如
/// 20260819_104501.jpg）；只有在同一秒內第二次於同一個資料夾存檔、導致檔名重複時，
/// 才會另外加上流水號（_2、_3...），平常情況下完全不帶流水號。功能二（自動存檔）與
/// 功能四（標註後存入指定資料夾）共用這裡的邏輯，確保檔名規則兩個功能完全一致。
/// </summary>
public static class FileNamingService
{
    public static string BuildUniqueFilePath(string folder, ImageFileFormat format)
    {
        var timestamp = DateTime.Now.ToString(AppDefaults.FileNameTimestampFormat);
        var extension = ImageConversion.FileExtension(format);

        var basePath = Path.Combine(folder, timestamp + extension);
        if (!File.Exists(basePath))
        {
            return basePath;
        }

        // 走到這裡代表同一秒內已經有一張截圖用掉了這個檔名，改成依序嘗試加上 _2、_3...
        // 直到找到一個資料夾裡還沒有人用過的檔名為止。
        var suffix = 2;
        string candidate;
        do
        {
            candidate = Path.Combine(folder, $"{timestamp}_{suffix}{extension}");
            suffix++;
        } while (File.Exists(candidate));

        return candidate;
    }
}
