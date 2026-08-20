using System.Runtime.InteropServices;
using ScreenshotOCR.Capture.Interop;
using ScreenshotOCR.Core.Abstractions;
using ScreenshotOCR.Core.Models;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;

namespace ScreenshotOCR.Capture;

/// <summary>
/// 以 Windows.Graphics.Capture 為基礎的螢幕擷取實作，是 <see cref="IScreenCaptureService"/>
/// 唯一的實作。整體流程：
///   1. 找出選取範圍橫跨了哪幾台實體螢幕（可能只有一台，也可能跨多台）。
///   2. 針對每一台涉及的螢幕，各自向 Windows.Graphics.Capture 要一張該螢幕當下的完整畫面。
///   3. 依虛擬螢幕座標，把每張畫面裡「跟選取範圍重疊的那一小塊」裁切出來，貼進同一個輸出
///      緩衝區的正確位置，組合成使用者實際選取的那個矩形範圍。
///
/// 之所以用 Windows.Graphics.Capture（而不是更簡單的 GDI BitBlt 螢幕截圖），是因為規格書
/// 明確要求在多螢幕、不同 DPI 縮放、以及透過 RDP 遠端桌面連線的情境下都要「所見即所得」——
/// 這幾種情境正是傳統 GDI 擷取最容易失準（跑版、模糊、抓到虛擬化後的畫面）的地方，而
/// Windows.Graphics.Capture 是微軟目前建議、且能正確處理這些情境的擷取管線。
/// </summary>
public sealed class WindowsGraphicsCaptureService : IScreenCaptureService
{
    public IReadOnlyList<MonitorInfo> GetMonitors() => MonitorEnumerator.GetMonitors();

    public async Task<CapturedImage> CaptureRegionAsync(ScreenRect region, CancellationToken cancellationToken = default)
    {
        if (region.IsEmpty)
        {
            throw new ArgumentException("擷取範圍不可為空。", nameof(region));
        }

        // 只找出跟選取範圍「有重疊」的螢幕，沒被選取範圍碰到的螢幕完全不用擷取，省效能。
        var monitors = MonitorEnumerator.GetMonitors()
            .Where(m => region.IntersectsWith(m.Bounds))
            .ToList();

        if (monitors.Count == 0)
        {
            throw new InvalidOperationException("選取範圍不在任何螢幕內。");
        }

        // D3D11 裝置在整次擷取（可能橫跨多台螢幕）共用一份，用完即釋放——不做成長駐的單例，
        // 因為擷取只在使用者按下快捷鍵時才發生，頻率不高，換取「每次都是乾淨狀態」比較安全。
        var (d3dDevice, winrtDevice) = Direct3D11Helper.CreateDevice();
        try
        {
            // 輸出緩衝區大小固定等於選取範圍本身（不是螢幕大小），每個像素 4 bytes（BGRA32）。
            var output = new byte[region.Width * region.Height * 4];

            foreach (var monitor in monitors)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // 算出選取範圍在「這一台螢幕」裡實際佔到的那一小塊（可能是整個選取範圍，
                // 也可能只是被切開的一部分，取決於選取範圍是否橫跨多台螢幕）。
                var overlap = region.IntersectWith(monitor.Bounds);
                if (overlap.IsEmpty)
                {
                    continue;
                }

                await CaptureMonitorRegionIntoBufferAsync(d3dDevice, winrtDevice, monitor, region, overlap, output, cancellationToken)
                    .ConfigureAwait(false);
            }

            return new CapturedImage
            {
                PixelsBgra32 = output,
                Width = region.Width,
                Height = region.Height,
            };
        }
        finally
        {
            d3dDevice.Dispose();
        }
    }

    /// <summary>
    /// 擷取「一台螢幕」的畫面，並把跟選取範圍重疊的部分複製進輸出緩衝區。
    /// 每次呼叫都是一整套「建立擷取項目 → 要一張影格 → 讀出像素 → 立刻釋放全部資源」的
    /// 完整流程，不快取任何跨螢幕/跨次呼叫的狀態，確保每次擷取都是新鮮、正確的畫面。
    /// </summary>
    private static async Task CaptureMonitorRegionIntoBufferAsync(
        ID3D11Device d3dDevice,
        IDirect3DDevice winrtDevice,
        MonitorInfo monitor,
        ScreenRect region,
        ScreenRect overlap,
        byte[] output,
        CancellationToken cancellationToken)
    {
        // item 代表「要擷取這一台螢幕」這件事本身；item.Size 就是這台螢幕的完整解析度
        // （實體像素），擷取出來的每一張影格大小都會等於這個尺寸。
        var item = GraphicsCaptureItemFactory.CreateForMonitor(monitor.Handle);

        // Direct3D11CaptureFramePool 是 Windows.Graphics.Capture 的核心：向系統要求持續
        // 產生擷取影格的緩衝池。這裡緩衝數量給 1（CreateFreeThreaded 的第三個參數），
        // 因為只需要單一張「目前畫面」的快照，不是要錄影／持續串流。
        using var framePool = Direct3D11CaptureFramePool.CreateFreeThreaded(
            winrtDevice,
            DirectXPixelFormat.B8G8R8A8UIntNormalized,
            1,
            item.Size);

        // FrameArrived 是非同步事件（新影格產生時系統才會通知），這裡用 TaskCompletionSource
        // 把「等第一張影格送達」這個事件式 API 轉成可以 await 的 Task，讓呼叫端能用一般的
        // async/await 寫法拿到結果，不需要自己手動處理回呼。
        var frameTcs = new TaskCompletionSource<Direct3D11CaptureFrame>(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnFrameArrived(Direct3D11CaptureFramePool sender, object args)
        {
            var frame = sender.TryGetNextFrame();
            if (frame is not null)
            {
                frameTcs.TrySetResult(frame);
            }
        }

        framePool.FrameArrived += OnFrameArrived;

        using var session = framePool.CreateCaptureSession(item);
        TrySetCursorCaptureDisabled(session); // 截圖不應該連滑鼠游標一起截進去
        TrySetBorderDisabled(session);        // 有些新版 Windows 擷取時會畫一個彩色邊框提示，這裡盡量關掉
        session.StartCapture();

        // 保險機制：萬一系統遲遲沒有送出任何影格（理論上不該發生，但螢幕擷取牽涉底層
        // 顯示驅動，保險起見還是加上逾時），5 秒後自動取消，避免呼叫端無限期卡住等待。
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));
        await using var registration = timeoutCts.Token.Register(() => frameTcs.TrySetCanceled(timeoutCts.Token));

        Direct3D11CaptureFrame frame;
        try
        {
            frame = await frameTcs.Task.ConfigureAwait(false);
        }
        finally
        {
            // 不論成功或逾時/取消，都要把事件處理常式解除掛勾，避免 framePool 被 Dispose
            // 前這個已經沒用的 lambda 還留著參考。
            framePool.FrameArrived -= OnFrameArrived;
        }

        using (frame)
        using (var capturedTexture = frame.Surface.GetTexture2D())
        {
            CopyTextureRegionIntoBuffer(d3dDevice, capturedTexture, monitor, region, overlap, output);
        }
    }

    private static void TrySetCursorCaptureDisabled(GraphicsCaptureSession session)
    {
        try
        {
            session.IsCursorCaptureEnabled = false;
        }
        catch (Exception)
        {
            // IsCursorCaptureEnabled 是後來版本的 Windows 才加入的屬性，舊版 Windows 10
            // 執行到這裡可能會丟例外；忽略即可，代價只是畫面裡會連滑鼠游標一起被截進去。
        }
    }

    private static void TrySetBorderDisabled(GraphicsCaptureSession session)
    {
        try
        {
            session.IsBorderRequired = false;
        }
        catch (Exception)
        {
            // IsBorderRequired 是更晚近（Windows 11 較新版本）才加入的屬性，舊版 Windows
            // 沒有這個屬性會丟例外；忽略即可，代價是擷取當下畫面可能會短暫閃過系統邊框提示。
        }
    }

    /// <summary>
    /// 把 GPU 上的擷取材質（capturedTexture）裡，跟選取範圍重疊的那一塊像素，複製到
    /// CPU 端的輸出陣列裡正確的位置。
    /// </summary>
    private static void CopyTextureRegionIntoBuffer(
        ID3D11Device d3dDevice,
        ID3D11Texture2D capturedTexture,
        MonitorInfo monitor,
        ScreenRect region,
        ScreenRect overlap,
        byte[] output)
    {
        // GPU 材質的記憶體不能直接讓 CPU 讀（Usage=Default 的材質只有 GPU 能存取），
        // 所以先建立一張規格相同、但 Usage=Staging + CPUAccessFlags=Read 的「暫存材質」，
        // 這種材質可以被 GPU 寫入（CopyResource）、也能被 CPU 讀取（Map）。
        var desc = capturedTexture.Description;
        var stagingDescription = new Texture2DDescription
        {
            Width = desc.Width,
            Height = desc.Height,
            MipLevels = 1,
            ArraySize = 1,
            Format = desc.Format,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Staging,
            BindFlags = BindFlags.None,
            CPUAccessFlags = CpuAccessFlags.Read,
            MiscFlags = ResourceOptionFlags.None,
        };

        using var stagingTexture = d3dDevice.CreateTexture2D(stagingDescription);
        var context = d3dDevice.ImmediateContext;
        // 在 GPU 端把整張擷取材質複製到暫存材質（這一步還是在 GPU 上執行，速度很快）。
        context.CopyResource(stagingTexture, capturedTexture);

        // Map 之後才真的能從 CPU 讀到像素資料。mapped.RowPitch 是「每一列」在記憶體裡
        // 實際佔用的位元組數，可能因為 GPU 對齊需求而大於 Width*4（例如補了 padding），
        // 所以逐列複製時一定要用 RowPitch 當作來源的跨列間距，不能直接假設等於 Width*4。
        var mapped = context.Map(stagingTexture, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        try
        {
            // localX/localY：重疊區域左上角，相對「這台螢幕擷取材質」左上角的像素偏移。
            var localX = overlap.X - monitor.Bounds.X;
            var localY = overlap.Y - monitor.Bounds.Y;
            // destX/destY：同一個重疊區域左上角，相對「輸出緩衝區（=選取範圍）」左上角的像素偏移。
            var destX = overlap.X - region.X;
            var destY = overlap.Y - region.Y;
            var rowBytes = overlap.Width * 4;
            // 輸出緩衝區本身沒有 padding，跨列間距固定等於 region.Width * 4（見 CapturedImage.Stride）。
            var outputStride = region.Width * 4;

            // 逐列複製：來源用 RowPitch 當跨列間距，目的地用 outputStride，兩者一般不相等，
            // 所以不能整塊一次 Marshal.Copy，必須一列一列分別計算起始位置再複製。
            for (var row = 0; row < overlap.Height; row++)
            {
                var srcPointer = mapped.DataPointer + (localY + row) * (int)mapped.RowPitch + localX * 4;
                var destOffset = (destY + row) * outputStride + destX * 4;
                Marshal.Copy(srcPointer, output, destOffset, rowBytes);
            }
        }
        finally
        {
            context.Unmap(stagingTexture, 0);
        }
    }
}
