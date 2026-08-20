using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using ScreenshotOCR.Core.Abstractions;
using ScreenshotOCR.Core.Models;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace ScreenshotOCR.Ocr;

/// <summary>
/// 以 Windows 內建 Windows.Media.Ocr 引擎實作 <see cref="IOcrEngine"/>（規格書第 7 節指定的
/// 預設引擎：完全地端運算，不需要網路或額外安裝，但需要作業系統已安裝對應語言的
/// 「光學字元辨識」選用功能）。
///
/// Windows.Media.Ocr 的限制是一次只能指定「一種」語言的辨識引擎（沒有「中文+英文」這種
/// 混合語言選項）。這裡的做法是優先挑一個中文（繁體優先，其次簡體）引擎，因為 Windows
/// 內建的中文辨識模型本來就能順帶辨識夾雜在中文段落裡的英數字，實務上已經足夠涵蓋
/// 規格書「預設辨識語言：中文＋英文」的需求，不需要額外跑兩個引擎再合併結果（那樣還要
/// 處理兩份結果的座標對齊/合併，複雜度高很多）。
/// </summary>
public sealed class WindowsMediaOcrEngine : IOcrEngine
{
    /// <summary>依序嘗試的語言標籤：優先繁體中文、其次簡體中文、任何中文、最後英文。</summary>
    private static readonly string[] PreferredLanguageTags = ["zh-Hant", "zh-Hans", "zh", "en"];

    public async Task<string> RecognizeTextAsync(CapturedImage image, CancellationToken cancellationToken = default)
    {
        var engine = CreateEngine();

        using var bitmap = ToSoftwareBitmap(image);
        cancellationToken.ThrowIfCancellationRequested();

        var result = await engine.RecognizeAsync(bitmap);
        return BuildText(result);
    }

    /// <summary>
    /// 為什麼不能直接回傳 <c>result.Text</c>：
    /// Windows.Media.Ocr 辨識中文時，會把每一個中文字都切成獨立的一個「word」（不像英文以
    /// 空白分詞），而 OcrResult.Text 這個內建屬性的實作，是不分青紅皂白地把同一行裡所有
    /// word 用一個空白字元接起來——結果就是中文字之間全部被塞進空白（「中 文 字 之 間」）。
    ///
    /// 這裡改成自己從 <see cref="OcrResult.Lines"/>／<see cref="OcrLine.Words"/> 組字：
    /// 逐一比較「前一個 word 的最後一個字元」跟「這個 word 的第一個字元」，只有兩者都是
    /// 英文字母或數字（Latin/digit）時才補一個空白（例如 "Hello" 跟 "World" 之間該有空格）；
    /// 只要有一邊是中文字，就直接相接、不補空白。這樣中文段落會正常連在一起，
    /// 英文單字之間也還是保有空格，混合內容（例如「請看 ABC 的說明」）也能兼顧。
    /// </summary>
    private static string BuildText(OcrResult result)
    {
        var lines = new List<string>();

        foreach (var line in result.Lines)
        {
            var builder = new StringBuilder();
            string? previousWord = null;

            foreach (var word in line.Words)
            {
                if (previousWord is { Length: > 0 } && word.Text.Length > 0 &&
                    IsAsciiLetterOrDigit(previousWord[^1]) && IsAsciiLetterOrDigit(word.Text[0]))
                {
                    builder.Append(' ');
                }

                builder.Append(word.Text);
                previousWord = word.Text;
            }

            lines.Add(builder.ToString());
        }

        // OcrLine 本身就已經是「一行」的辨識結果，行與行之間直接用換行字元接起來即可。
        return string.Join(Environment.NewLine, lines);
    }

    private static bool IsAsciiLetterOrDigit(char c) =>
        (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');

    /// <summary>
    /// 依序嘗試建立辨識引擎：先看系統已安裝的語言套件裡有沒有符合
    /// <see cref="PreferredLanguageTags"/> 偏好順序的語言；都沒有的話，退回
    /// <see cref="OcrEngine.TryCreateFromUserProfileLanguages"/>（依 Windows 系統語言設定
    /// 自動挑一個）；如果連這個都失敗，代表系統完全沒裝任何 OCR 語言套件，丟出例外並在
    /// 訊息裡直接告訴使用者要去哪裡安裝，讓 App 層可以直接把這段訊息顯示給使用者看。
    /// </summary>
    private static OcrEngine CreateEngine()
    {
        var available = OcrEngine.AvailableRecognizerLanguages;

        foreach (var tag in PreferredLanguageTags)
        {
            var match = available.FirstOrDefault(l => l.LanguageTag.StartsWith(tag, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                var engine = OcrEngine.TryCreateFromLanguage(match);
                if (engine is not null)
                {
                    return engine;
                }
            }
        }

        var fallback = OcrEngine.TryCreateFromUserProfileLanguages();
        if (fallback is not null)
        {
            return fallback;
        }

        throw new InvalidOperationException(
            "找不到可用的 OCR 語言套件，請至「設定 → 時間與語言 → 語言與地區」為中文或英文安裝「光學字元辨識」選用功能。");
    }

    /// <summary>
    /// 把 Capture 層輸出的原始 BGRA32 位元組陣列包裝成 Windows.Media.Ocr 要求的
    /// SoftwareBitmap。BitmapAlphaMode 用 Ignore（而不是 Premultiplied/Straight），
    /// 是因為 OCR 只在乎顏色/亮度用來辨識文字，完全不需要處理透明度合成，
    /// 而螢幕擷取畫面的 Alpha channel 內容本來就不保證有意義（例如 Windows.Graphics.Capture
    /// 對不透明視窗擷取到的 Alpha 值可能是 0），用 Ignore 可以避免這件事影響辨識結果。
    /// </summary>
    private static SoftwareBitmap ToSoftwareBitmap(CapturedImage image)
    {
        var bitmap = new SoftwareBitmap(BitmapPixelFormat.Bgra8, image.Width, image.Height, BitmapAlphaMode.Ignore);
        bitmap.CopyFromBuffer(image.PixelsBgra32.AsBuffer());
        return bitmap;
    }
}
