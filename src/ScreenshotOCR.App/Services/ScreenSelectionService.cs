using ScreenshotOCR.App.Interop;
using ScreenshotOCR.App.Windows;
using ScreenshotOCR.Core.Abstractions;
using ScreenshotOCR.Core.Models;

namespace ScreenshotOCR.App.Services;

/// <summary>
/// 協調「跨螢幕的矩形選取」這個互動流程。四個截圖功能觸發後第一步都是要讓使用者拖曳選取
/// 範圍，而選取範圍可能橫跨好幾台螢幕（規格書 5.1 節：「選取範圍可跨螢幕拖曳」）——
/// 但每一台螢幕在 WPF 裡都是獨立的一塊桌面區域，沒有辦法用單一個視窗跨越多台、DPI 可能
/// 不同的螢幕還維持像素精準。
///
/// 解法是「每台螢幕各開一個覆蓋視窗」（<see cref="SelectionOverlayWindow"/>），
/// 但邏輯上要讓使用者感覺是在「一個」畫面上拖曳選取——這裡的做法是：拖曳的起點/目前點
/// 一律換算成虛擬螢幕座標系統下的絕對座標（不是任何單一視窗內部的相對座標），
/// 選取範圍（ScreenRect）用這組絕對座標算出來後，廣播給「每一個」覆蓋視窗，
/// 讓每個視窗各自算出「選取範圍跟自己這台螢幕的重疊部分」，畫出對應的挖空遮罩，
/// 從使用者的角度看起來就像是同一個選取框連續跨越了螢幕邊界。
/// </summary>
public sealed class ScreenSelectionService(IScreenCaptureService captureService)
{
    /// <summary>
    /// 顯示跨螢幕選取覆蓋畫面，等待使用者拖曳完成或按 Esc 取消。
    /// 回傳選取到的虛擬螢幕座標範圍；若使用者取消，或拖曳範圍太小（等同沒有實際選取），回傳 null。
    /// </summary>
    public Task<ScreenRect?> SelectRegionAsync()
    {
        var tcs = new TaskCompletionSource<ScreenRect?>();
        var monitors = captureService.GetMonitors();
        if (monitors.Count == 0)
        {
            tcs.SetResult(null);
            return tcs.Task;
        }

        var windows = new List<SelectionOverlayWindow>();
        ScreenPoint? dragStart = null;
        ScreenRect? currentSelection = null;
        var completed = false;

        // 不論是「拖曳完成」還是「按 Esc 取消」，最終都要走到這裡：把所有覆蓋視窗關掉，
        // 讓等待中的 Task 完成。用 completed 旗標避免 DragCompleted 跟 CancelRequested
        // 剛好在極短時間內都被觸發時，重複執行關閉/完成的邏輯。
        void Complete(ScreenRect? result)
        {
            if (completed)
            {
                return;
            }

            completed = true;
            foreach (var w in windows)
            {
                w.Close();
            }

            tcs.TrySetResult(result);
        }

        // 每台螢幕各建立一個覆蓋視窗，並把它們的滑鼠事件全部串接到同一組「全域」拖曳狀態上
        // （dragStart／currentSelection 是這個方法的區域變數，被所有視窗的事件處理常式共用）。
        foreach (var monitor in monitors)
        {
            var window = new SelectionOverlayWindow(monitor);

            window.DragStarted += point =>
            {
                dragStart = new ScreenPoint((int)point.X, (int)point.Y);
            };

            window.DragMoved += point =>
            {
                if (dragStart is null)
                {
                    return;
                }

                currentSelection = ScreenRect.FromPoints(dragStart.Value, new ScreenPoint((int)point.X, (int)point.Y));
                // 廣播給每一個覆蓋視窗，讓它們各自重繪跟自己螢幕的重疊部分。
                foreach (var w in windows)
                {
                    w.UpdateSelection(currentSelection);
                }
            };

            window.DragCompleted += () =>
            {
                // 選取範圍太小（例如使用者只是單click沒有拖曳）視同沒有選取，回傳 null 讓呼叫端當作取消處理。
                var result = currentSelection is { IsEmpty: false } ? currentSelection : null;
                Complete(result);
            };

            window.CancelRequested += () => Complete(null);

            windows.Add(window);
        }

        foreach (var window in windows)
        {
            window.Show();
        }

        // 使用者一開始還沒點下滑鼠前，鍵盤焦點要放在「滑鼠游標目前所在那台螢幕」的覆蓋視窗，
        // 這樣按 Esc 取消才會被正確接收到（WPF 的 KeyDown 事件只會送到目前有焦點的視窗）。
        FocusWindowUnderCursor(windows);

        return tcs.Task;
    }

    private static void FocusWindowUnderCursor(List<SelectionOverlayWindow> windows)
    {
        SelectionOverlayWindow? target = null;

        if (NativeMethods.GetCursorPos(out var cursor))
        {
            target = windows.FirstOrDefault(w =>
                cursor.X >= w.Monitor.Bounds.Left && cursor.X < w.Monitor.Bounds.Right &&
                cursor.Y >= w.Monitor.Bounds.Top && cursor.Y < w.Monitor.Bounds.Bottom);
        }

        // 萬一取不到滑鼠位置或找不到對應螢幕（理論上不該發生），退而求其次選主螢幕，
        // 再不行就隨便選第一個，確保一定有某個視窗拿到焦點。
        target ??= windows.FirstOrDefault(w => w.Monitor.IsPrimary) ?? windows.FirstOrDefault();
        target?.Activate();
        target?.Focus();
    }
}
