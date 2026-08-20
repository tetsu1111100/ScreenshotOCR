using System.Text.Json;
using System.Text.Json.Serialization;
using ScreenshotOCR.Core.Abstractions;
using ScreenshotOCR.Core.Configuration;

namespace ScreenshotOCR.Core.Settings;

/// <summary>
/// 將 <see cref="AppSettings"/> 以 JSON 格式存放在呼叫端指定的路徑（App 層會傳入
/// 「程式執行目錄 + settings.json」，對應規格書 6.3 節：設定值存放於執行目錄下的 JSON 檔）。
/// enum 值（例如 ImageFileFormat）用字串（"Jpg"／"Png"）而非數字存進 JSON，
/// 這樣設定檔本身也方便使用者手動打開檢查/修改。
/// </summary>
public sealed class JsonSettingsStore : ISettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _settingsFilePath;

    public JsonSettingsStore(string settingsFilePath)
    {
        _settingsFilePath = settingsFilePath;
    }

    /// <summary>
    /// 讀取設定檔。檔案不存在（例如第一次執行）或內容毀損/無法存取時，一律回傳全新的預設
    /// <see cref="AppSettings"/>，不讓設定檔問題導致程式無法啟動。
    /// </summary>
    public AppSettings Load()
    {
        if (!File.Exists(_settingsFilePath))
        {
            return new AppSettings();
        }

        try
        {
            var json = File.ReadAllText(_settingsFilePath);
            return JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // 設定檔被手動改壞、或檔案被其他程式鎖住等情況，都不應該讓整個 App 啟動失敗，
            // 退回預設值即可（等使用者下次改設定時就會覆蓋成新的合法內容）。
            return new AppSettings();
        }
    }

    /// <summary>將設定值整份序列化寫回檔案，目錄不存在時會自動建立。</summary>
    public void Save(AppSettings settings)
    {
        var json = JsonSerializer.Serialize(settings, SerializerOptions);
        var directory = Path.GetDirectoryName(_settingsFilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(_settingsFilePath, json);
    }
}
