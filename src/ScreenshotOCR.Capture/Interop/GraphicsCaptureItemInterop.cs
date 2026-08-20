using System.Runtime.InteropServices;
using Windows.Graphics.Capture;
using WinRT;

namespace ScreenshotOCR.Capture.Interop;

/// <summary>
/// 依 HMONITOR（螢幕控制代碼）取得對應的 <see cref="GraphicsCaptureItem"/>，
/// 也就是 Windows.Graphics.Capture 拿來代表「要擷取哪個畫面來源」的物件。
///
/// GraphicsCaptureItem 沒有公開的建構函式，官方指定的建立方式是透過一個叫
/// IGraphicsCaptureItemInterop 的 COM 介面（不是 WinRT 介面，是傳統 COM 介面，
/// 微軟從沒把它做成 WinRT 投影），呼叫它的 CreateForMonitor / CreateForWindow 方法。
///
/// 這裡的實作繞了一大圈，原因記錄如下（都是實際除錯踩到的坑，供之後維護參考）：
///
/// 1. 一開始嘗試用最直覺的寫法：`(IGraphicsCaptureItemInterop)Marshal.GetObjectForIUnknown(...)`，
///    也就是傳統 .NET Framework 時代的 COM interop 轉型。結果拋出
///    "Specified cast is not valid."。原因是 Windows SDK 投影套件
///    （Microsoft.Windows.SDK.NET.Ref）替這個專案關閉了 .NET 的內建 COM Interop
///    （BuiltInComInteropSupport=false），逼專案只能走 CsWinRT 自己的封送機制，
///    傳統的 Marshal.GetObjectForIUnknown + 轉型這條路完全不通。
///
/// 2. 因此改成直接手動走 COM vtable：先用 CsWinRT 的 ActivationFactory.Get(className, iid)
///    取得已經 QueryInterface 到 IGraphicsCaptureItemInterop 的原生指標，再自己讀 vtable、
///    組一個委派呼叫 CreateForMonitor（IUnknown 固定 3 個方法之後，
///    slot 3 = CreateForWindow、slot 4 = CreateForMonitor，這是這個介面的固定佈局）。
///
/// 3. vtable 呼叫本身成功了，卻回傳 E_NOINTERFACE（「不支援此種介面」）。原因是傳入的
///    iid 用了 `typeof(GraphicsCaptureItem).GUID`——這個值其實是 CsWinRT 內部用來識別
///    「參數化型別」的 GUID，並不是原生 ABI 介面 IGraphicsCaptureItem 真正的 IID，
///    所以原生端完全不認得這個 iid、直接回絕。最後改成寫死 IGraphicsCaptureItem
///    公開文件與範例中固定不變的 IID（79C3F95B-...）才成功。
/// </summary>
internal static class GraphicsCaptureItemFactory
{
    /// <summary>IGraphicsCaptureItemInterop 這個 COM 介面本身的 IID（固定值，來自官方文件/範例）。</summary>
    private static readonly Guid InteropIid = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");

    /// <summary>
    /// 原生 ABI 介面 IGraphicsCaptureItem 的 IID（固定值）。
    /// 注意：不可以用 typeof(GraphicsCaptureItem).GUID 代替，那是 CsWinRT 內部用的參數化型別
    /// GUID，不是這裡要的原生介面 IID，拿去呼叫 CreateForMonitor 會得到 E_NOINTERFACE
    /// （已實際驗證過，見本檔案頂端的除錯紀錄）。
    /// </summary>
    private static readonly Guid GraphicsCaptureItemIid = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");

    /// <summary>
    /// IGraphicsCaptureItemInterop::CreateForMonitor 的原生函式簽章，對應
    /// HRESULT CreateForMonitor(HMONITOR monitor, REFIID riid, void** result)。
    /// 用 Marshal.GetDelegateForFunctionPointer 把 vtable 裡讀到的函式指標包成可呼叫的委派。
    /// </summary>
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CreateForMonitorDelegate(nint thisPtr, nint hMonitor, ref Guid iid, out nint result);

    public static GraphicsCaptureItem CreateForMonitor(nint hMonitor)
    {
        // ActivationFactory.Get(className, iid) 會去啟用 "Windows.Graphics.Capture.GraphicsCaptureItem"
        // 這個執行階段類別的啟用工廠，並直接 QueryInterface 到 InteropIid，回傳的 IObjectReference
        // 已經是指向 IGraphicsCaptureItemInterop 這個介面的原生指標（ThisPtr）。
        using var factoryRef = ActivationFactory.Get("Windows.Graphics.Capture.GraphicsCaptureItem", InteropIid);

        // 手動走 COM vtable：ThisPtr 指向物件，物件開頭第一個欄位是指向 vtable 的指標，
        // vtable 裡每個 slot 依序是一個方法的函式指標。IUnknown 固定佔 slot 0~2
        // （QueryInterface/AddRef/Release），介面自己宣告的方法接在後面：
        // slot 3 = CreateForWindow，slot 4 = CreateForMonitor。
        var vtable = Marshal.ReadIntPtr(factoryRef.ThisPtr, 0);
        var createForMonitorPtr = Marshal.ReadIntPtr(vtable, 4 * nint.Size);
        var createForMonitor = Marshal.GetDelegateForFunctionPointer<CreateForMonitorDelegate>(createForMonitorPtr);

        var iid = GraphicsCaptureItemIid;
        var hr = createForMonitor(factoryRef.ThisPtr, hMonitor, ref iid, out var itemPointer);
        Marshal.ThrowExceptionForHR(hr);

        try
        {
            // 把原生 ABI 指標包裝回 CsWinRT 產生的強型別 GraphicsCaptureItem。
            return MarshalInterface<GraphicsCaptureItem>.FromAbi(itemPointer);
        }
        finally
        {
            // FromAbi 會自己 AddRef 一份給包裝出來的物件用，這裡要釋放 CreateForMonitor
            // 傳出來的原始那一份引用計數，避免洩漏。
            Marshal.Release(itemPointer);
        }
    }
}
