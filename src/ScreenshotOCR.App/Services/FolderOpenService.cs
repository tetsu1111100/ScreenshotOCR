using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using ScreenshotOCR.App.Interop;

namespace ScreenshotOCR.App.Services;

/// <summary>
/// 開啟／置頂資料夾視窗（規格書 5.2 節：存檔完成後自動開啟該資料夾，若視窗已開啟則只
/// 置頂既有視窗、不重複開新視窗）。
///
/// .NET 本身沒有「列出目前所有檔案總管視窗、檢查它們各自開的路徑」這種 API，這裡改用
/// Windows 內建的 Shell 自動化物件（COM ProgID "Shell.Application"，也就是 VBScript／
/// PowerShell 常用來操作檔案總管的那個物件）。因為沒有幫這個 COM 物件產生強型別的 .NET
/// 介面定義（也不值得為了三、四個屬性/方法特地寫一份 PIA），這裡改用 C# 的 dynamic
/// 做「後期繫結」（late binding）呼叫，寫法上比較像在寫 VBScript，但不需要額外的型別宣告。
/// </summary>
public static class FolderOpenService
{
    public static void OpenOrActivateFolder(string folderPath)
    {
        var normalizedTarget = Path.GetFullPath(folderPath).TrimEnd(Path.DirectorySeparatorChar);

        var shellType = Type.GetTypeFromProgID("Shell.Application");
        if (shellType is not null)
        {
            dynamic? shell = null;
            try
            {
                shell = Activator.CreateInstance(shellType);
                // shell.Windows() 回傳目前所有「殼層視窗」，不只有檔案總管，還可能包含
                // 開著的 IE/Edge 視窗等，所以下面 TryActivateIfMatches 裡必須先檢查
                // LocationURL 是不是本機檔案路徑，排除掉不相關的視窗。
                foreach (var window in shell!.Windows())
                {
                    if (TryActivateIfMatches(window, normalizedTarget))
                    {
                        return;
                    }
                }
            }
            catch (COMException)
            {
                // Shell 自動化偶爾會因為列舉當下有視窗正在關閉等暫時性狀態而丟例外，
                // 這種情況不值得重試或讓整個存檔動作失敗，直接退回開一個新視窗即可。
            }
            finally
            {
                if (shell is not null)
                {
                    // COM 物件不受 .NET GC 自動管理，用完要手動釋放引用計數，
                    // 否則這個 Shell.Application 實例會一直留在記憶體裡。
                    Marshal.ReleaseComObject(shell);
                }
            }
        }

        // 沒找到已開啟的相符視窗（或 Shell 自動化整個不可用），開一個新的檔案總管視窗。
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{normalizedTarget}\"") { UseShellExecute = true });
    }

    /// <summary>檢查某個殼層視窗目前開的路徑是否等於目標資料夾，若是則把它帶到最上層並回傳 true。</summary>
    private static bool TryActivateIfMatches(dynamic window, string normalizedTarget)
    {
        try
        {
            string? locationUrl = window.LocationURL;
            if (string.IsNullOrEmpty(locationUrl))
            {
                return false;
            }

            var uri = new Uri(locationUrl);
            if (!uri.IsFile)
            {
                // 不是本機檔案路徑（例如瀏覽器視窗開的網址），跳過。
                return false;
            }

            var path = Path.GetFullPath(Uri.UnescapeDataString(uri.LocalPath)).TrimEnd(Path.DirectorySeparatorChar);
            if (!string.Equals(path, normalizedTarget, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            nint hwnd = (nint)window.HWND;
            NativeMethods.BringWindowToFront(hwnd);
            return true;
        }
        catch (Exception)
        {
            // 用 dynamic 呼叫 COM 物件的屬性，任何一步都可能因為視窗正好被關閉等時機
            // 問題而丟例外；當作「這個視窗不算相符」處理，繼續檢查下一個視窗即可。
            return false;
        }
    }
}
