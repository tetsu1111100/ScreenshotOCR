using ScreenshotOCR.Core.Configuration;

namespace ScreenshotOCR.Core.Abstractions;

/// <summary>
/// 設定值讀寫的抽象介面。目前唯一實作是 JsonSettingsStore（存成程式執行目錄下的
/// settings.json，見規格書 6.3 節）。抽成介面主要是讓 App 層不用直接依賴檔案格式細節，
/// 也方便日後如果要改存法（例如換成其他序列化格式）不用動到呼叫端程式碼。
/// </summary>
public interface ISettingsStore
{
    /// <summary>讀取設定值。若尚未存在任何設定檔（例如首次執行），回傳一份全新的預設 <see cref="AppSettings"/>。</summary>
    AppSettings Load();

    /// <summary>將設定值整份寫回。App 沒有另外的「儲存」按鈕，每次使用者改動任何一項設定就會呼叫一次。</summary>
    void Save(AppSettings settings);
}
