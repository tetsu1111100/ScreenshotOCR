using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics.DirectX.Direct3D11;

namespace ScreenshotOCR.Capture.Interop;

/// <summary>
/// 建立一份 D3D11 裝置，並包成 Windows.Graphics.Capture API 需要的 WinRT
/// <see cref="IDirect3DDevice"/>。
///
/// Windows.Graphics.Capture 的擷取畫面（Direct3D11CaptureFramePool）是靠 GPU 完成的，
/// 所以需要先準備好一個 Direct3D 11 裝置。建立這個裝置本身用 Vortice.Direct3D11／
/// Vortice.DXGI 這兩個開源套件（MIT 授權）處理——手動用 P/Invoke 兜出 D3D11
/// 完整的 COM vtable（ID3D11Device/ID3D11DeviceContext 有上百個方法）風險很高，
/// 用成熟套件處理這一段比自己刻更可靠。
///
/// 但 Vortice 建出來的 <see cref="ID3D11Device"/> 是「原生 D3D11」的裝置，
/// 而 Windows.Graphics.Capture 系列 API（Direct3D11CaptureFramePool.CreateFreeThreaded 等）
/// 要的是 WinRT 世界的 <see cref="IDirect3DDevice"/>，兩者是不同的介面，需要一個轉接橋樑，
/// 就是這裡的 CreateDirect3D11DeviceFromDXGIDevice（Windows 內建於 d3d11.dll 的公開 API，
/// 專門就是為了讓原生 D3D11 裝置能包裝成 WinRT 可用的裝置，用途和呼叫方式在微軟官方文件與
/// 大量 Windows.Graphics.Capture 範例中都是同一套標準做法）。
/// </summary>
internal static class Direct3D11Helper
{
    [DllImport("d3d11.dll", EntryPoint = "CreateDirect3D11DeviceFromDXGIDevice", PreserveSig = true)]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgiDevice, out nint graphicsDevice);

    /// <summary>
    /// 建立一組共用的 D3D11 裝置：回傳原生的 <see cref="ID3D11Device"/>（後續要用它的
    /// ImmediateContext 把擷取到的 GPU 材質複製到 CPU 可讀的暫存材質）與 WinRT 版的
    /// <see cref="IDirect3DDevice"/>（建立 Direct3D11CaptureFramePool 時要傳入這個）。
    /// </summary>
    public static (ID3D11Device D3DDevice, IDirect3DDevice WinRtDevice) CreateDevice()
    {
        var featureLevels = new[]
        {
            FeatureLevel.Level_11_1,
            FeatureLevel.Level_11_0,
            FeatureLevel.Level_10_1,
            FeatureLevel.Level_10_0,
        };

        ID3D11Device d3dDevice;
        try
        {
            // 優先用硬體 GPU（DriverType.Hardware）建立裝置，效能最好。
            d3dDevice = D3D11.D3D11CreateDevice(DriverType.Hardware, DeviceCreationFlags.BgraSupport, featureLevels);
        }
        catch (Exception)
        {
            // 沒有可用的硬體 GPU（例如某些 RDP／虛擬機環境沒有虛擬顯示卡加速），
            // 退回軟體轉譯的 WARP 驅動，犧牲一點效能換取「一定能建立裝置」。
            d3dDevice = D3D11.D3D11CreateDevice(DriverType.Warp, DeviceCreationFlags.BgraSupport, featureLevels);
        }

        // CreateDirect3D11DeviceFromDXGIDevice 吃的是 IDXGIDevice*，不是 ID3D11Device* 本身，
        // 兩者是同一個底層 COM 物件透過 QueryInterface 可以互轉的不同介面（D3D11 裝置一定同時
        // 實作 IDXGIDevice），所以這裡先 QueryInterface 拿到 IDXGIDevice 再往下傳。
        using var dxgiDevice = d3dDevice.QueryInterface<IDXGIDevice>();

        var hr = CreateDirect3D11DeviceFromDXGIDevice(dxgiDevice.NativePointer, out var winrtPtr);
        Marshal.ThrowExceptionForHR(hr);

        try
        {
            // WinRT.MarshalInterface<T>.FromAbi 把原生 ABI 指標包裝成 CsWinRT 產生的
            // 強型別 RCW（Runtime Callable Wrapper），之後就能像一般 .NET 物件一樣使用。
            var winrtDevice = WinRT.MarshalInterface<IDirect3DDevice>.FromAbi(winrtPtr);
            return (d3dDevice, winrtDevice);
        }
        finally
        {
            // FromAbi 內部會自己 AddRef 一次給 RCW 用，所以呼叫端這裡要把 CreateDirect3D11DeviceFromDXGIDevice
            // 傳出來的那一份原始參考釋放掉，避免引用計數多算。
            Marshal.Release(winrtPtr);
        }
    }
}
