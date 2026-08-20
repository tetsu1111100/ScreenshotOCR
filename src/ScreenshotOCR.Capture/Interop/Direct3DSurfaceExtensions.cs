using System.Runtime.InteropServices;
using Vortice.Direct3D11;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace ScreenshotOCR.Capture.Interop;

/// <summary>
/// IDirect3DDxgiInterfaceAccess 是 Windows 內建、專門用來「從一個 WinRT 的
/// IDirect3DSurface 物件，換回底層真正的原生 DXGI/D3D 介面」的橋接介面。
/// Direct3D11CaptureFrame.Surface 拿到的是 WinRT 世界的 IDirect3DSurface，但我們接下來
/// 要用 Vortice 的 ID3D11Texture2D（原生 D3D11 材質）去做 CopyResource／Map 讀取像素，
/// 就得靠這個介面的 GetInterface 方法換過去。
///
/// 這裡固定用 [ComImport] 宣告成傳統 COM 介面（而不是 CsWinRT 投影型別），是因為微軟從沒
/// 替它做 WinRT 投影，只在文件裡給了這個介面的 IID，用法上要靠 CsWinRT 的
/// `.As&lt;T&gt;()` 擴充方法（見下方 GetTexture2D）去做 QueryInterface——這個 `.As&lt;T&gt;()`
/// 走的是 CsWinRT 自己的封送機制，跟 GraphicsCaptureItemInterop.cs 裡踩到的
/// 「傳統 Marshal.GetObjectForIUnknown 轉型在這個專案行不通」是不同情況，這裡是對「既有的
/// WinRT 物件實例」做 QueryInterface，CsWinRT 有支援；GraphicsCaptureItemInterop 那邊
/// 則是要對「啟用工廠」做操作，CsWinRT 沒有現成的高階 API，才需要手動走 vtable。
/// </summary>
[ComImport]
[Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDirect3DDxgiInterfaceAccess
{
    nint GetInterface([In] ref Guid iid);
}

internal static class Direct3DSurfaceExtensions
{
    /// <summary>
    /// 把一張擷取到的 WinRT <see cref="IDirect3DSurface"/>（來自
    /// Direct3D11CaptureFrame.Surface）換成 Vortice 的 <see cref="ID3D11Texture2D"/>，
    /// 後續才能用 D3D11 裝置的 ImmediateContext.CopyResource／Map 把像素讀到 CPU 記憶體。
    /// </summary>
    public static ID3D11Texture2D GetTexture2D(this IDirect3DSurface surface)
    {
        var access = surface.As<IDirect3DDxgiInterfaceAccess>();

        // typeof(ID3D11Texture2D).GUID：Vortice（SharpGen 產生的繫結）會把每個介面型別
        // 標上跟原生 COM 介面相同的 GUID，所以這裡可以直接拿型別的 GUID 當作要索取的 IID，
        // 不需要另外寫死一份常數（這點跟 GraphicsCaptureItemInterop.cs 裡
        // typeof(GraphicsCaptureItem).GUID 不能用的情況不同——那個是 CsWinRT 的參數化型別
        // GUID，這裡是 Vortice/SharpGen 對應原生介面的正規 GUID，兩者來源、意義都不一樣）。
        var iid = typeof(ID3D11Texture2D).GUID;
        var texturePointer = access.GetInterface(ref iid);

        // GetInterface 的行為等同 QueryInterface，回傳的指標已經是 AddRef 過的一份新引用，
        // 所以這裡不需要、也不應該再手動 Release——直接把所有權交給 Vortice 的
        // ID3D11Texture2D 包裝物件，之後靠它自己的 Dispose() 釋放。
        return new ID3D11Texture2D(texturePointer);
    }
}
