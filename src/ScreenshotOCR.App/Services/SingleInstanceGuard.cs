namespace ScreenshotOCR.App.Services;

/// <summary>
/// 以具名 Mutex（作業系統層級、跨行程共用的鎖）限制單一實例（規格書第 2 節：程式不可同時
/// 開啟兩個以上的執行個體）。具名 Mutex 是 Windows 上做單一實例檢查最常見、最可靠的方式：
/// 只要用同一個名字去建立 Mutex，第二次呼叫時作業系統就會告知「這個名字已經存在」
/// （createdNew 會是 false），完全不需要額外的 IPC 或檔案鎖機制。
/// App.xaml.cs 在 OnStartup 一開始就會檢查 <see cref="IsFirstInstance"/>，
/// 若為 false 就直接 Shutdown()，不彈出任何提示（對應規格書「建議直接結束並不做任何提示」）。
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    private readonly Mutex _mutex;

    /// <summary>true 表示這是目前唯一一個用這個名字建立 Mutex 的行程（也就是第一個實例）。</summary>
    public bool IsFirstInstance { get; }

    public SingleInstanceGuard(string name)
    {
        _mutex = new Mutex(initiallyOwned: true, name, out var createdNew);
        IsFirstInstance = createdNew;
    }

    public void Dispose() => _mutex.Dispose();
}
