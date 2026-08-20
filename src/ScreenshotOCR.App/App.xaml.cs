using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Hardcodet.Wpf.TaskbarNotification;
using ScreenshotOCR.App.Services;
using ScreenshotOCR.App.Windows;
using ScreenshotOCR.Capture;
using ScreenshotOCR.Core.Abstractions;
using ScreenshotOCR.Core.Configuration;
using ScreenshotOCR.Core.Constants;
using ScreenshotOCR.Core.Enums;
using ScreenshotOCR.Core.Models;
using ScreenshotOCR.Core.Settings;
using ScreenshotOCR.Ocr;

namespace ScreenshotOCR.App;

/// <summary>
/// 應用程式進入點與整體協調中心。這裡是唯一「知道所有具體實作類別」的地方
/// （WindowsGraphicsCaptureService、WindowsMediaOcrEngine、JsonSettingsStore...），
/// 負責把它們組裝起來、串接全域快捷鍵事件到實際的截圖流程；其餘 Windows/Services
/// 裡的程式碼幾乎都只依賴 Core 定義的介面（IScreenCaptureService、IOcrEngine、
/// ISettingsStore），不需要知道背後真正跑的是 Windows.Graphics.Capture／
/// Windows.Media.Ocr／JSON 檔案這些細節。
///
/// App.xaml 裡把 ShutdownMode 設成 OnExplicitShutdown（而不是預設的
/// OnLastWindowClose），因為這是一個常駐系統匣的程式，大部分時間根本沒有任何視窗開著，
/// 若用預設模式，程式一開始沒開主視窗就會立刻被判定「沒有視窗了」而自動關閉。
/// 改成手動模式後，程式的生命週期完全由這裡的 ExitApplication() 決定何時真正結束。
/// </summary>
public partial class App : System.Windows.Application
{
    private const string MutexName = "ScreenshotOCR.SingleInstance.Mutex";

    private SingleInstanceGuard? _instanceGuard;
    private ISettingsStore _settingsStore = null!;
    private AppSettings _settings = null!;
    private IScreenCaptureService _captureService = null!;
    private IOcrEngine _ocrEngine = null!;
    private ScreenSelectionService _selectionService = null!;
    private GlobalHotkeyManager _hotkeyManager = null!;
    private TaskbarIcon _taskbarIcon = null!;

    /// <summary>目前開著的設定視窗（規格書規定同一時間不需要開兩個），null 代表目前沒有開啟。</summary>
    private MainWindow? _mainWindow;

    /// <summary>是否有截圖流程正在進行中，避免使用者在選取畫面/OCR 執行期間又按了另一個快捷鍵導致流程互相干擾。</summary>
    private bool _captureInProgress;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _instanceGuard = new SingleInstanceGuard(MutexName);
        if (!_instanceGuard.IsFirstInstance)
        {
            // 規格書第 2 節：已有一份在執行時，第二個實例直接結束，不做任何提示。
            Shutdown();
            return;
        }

        // 設定檔固定存在「程式執行目錄」下（規格書 6.3 節），不是 %AppData% 之類的系統路徑，
        // 這樣程式整個資料夾搬到別台電腦、隨身碟都能帶著設定一起走，符合免安裝單一 exe 的定位。
        var settingsPath = Path.Combine(AppContext.BaseDirectory, AppDefaults.SettingsFileName);
        _settingsStore = new JsonSettingsStore(settingsPath);
        _settings = _settingsStore.Load();

        // 這裡是整個 App 唯一 new 出具體實作類別的地方（依賴反轉：其他程式碼只認識 Core 定義的介面）。
        _captureService = new WindowsGraphicsCaptureService();
        _ocrEngine = new WindowsMediaOcrEngine();
        _selectionService = new ScreenSelectionService(_captureService);

        _hotkeyManager = new GlobalHotkeyManager();
        _hotkeyManager.HotkeyPressed += OnHotkeyPressed;
        RegisterHotkeys();

        InitializeTrayIcon();
    }

    /// <summary>依目前設定重新註冊四個快捷鍵。App 啟動時呼叫一次；MainWindow 裡使用者改動任何快捷鍵設定後也會透過委派呼叫這裡（見 ShowMainWindow）。</summary>
    private void RegisterHotkeys() => _hotkeyManager.RegisterAll(HotkeySettings.From(_settings));

    /// <summary>建立系統匣圖示與右鍵選單（規格書第 2 節：「顯示視窗」／「退出程式」兩個選項；左鍵點擊圖示沒有定義行為，這裡也沒有掛任何左鍵事件）。</summary>
    private void InitializeTrayIcon()
    {
        // pack URI 指向專案裡以 Resource 方式內嵌進 exe 的圖示檔（見 csproj 的 <Resource Include="Assets\app.ico" />），
        // 不需要額外附帶 .ico 檔案在旁邊，符合「免安裝單一 exe」的需求。
        var iconUri = new Uri("pack://application:,,,/Assets/app.ico");

        var showMenuItem = new MenuItem { Header = "顯示視窗" };
        showMenuItem.Click += (_, _) => ShowMainWindow();

        var exitMenuItem = new MenuItem { Header = "退出程式" };
        exitMenuItem.Click += (_, _) => ExitApplication();

        var contextMenu = new ContextMenu();
        contextMenu.Items.Add(showMenuItem);
        contextMenu.Items.Add(exitMenuItem);

        // TaskbarIcon 來自 Hardcodet.NotifyIcon.Wpf（MIT 授權開源套件）：WPF 本身沒有內建
        // 系統匣圖示控制項（那是 WinForms 的 NotifyIcon），這個套件把同樣的功能包成 WPF
        // 風格的用法（可以直接綁 WPF 的 ContextMenu、Icon 用 WPF 的 ImageSource）。
        _taskbarIcon = new TaskbarIcon
        {
            IconSource = new BitmapImage(iconUri),
            ToolTipText = "ScreenshotOCR",
            ContextMenu = contextMenu,
        };
    }

    /// <summary>開啟設定視窗；若已經開著，直接把既有視窗帶到前面，不會同時開兩個。</summary>
    private void ShowMainWindow()
    {
        if (_mainWindow is not null)
        {
            _mainWindow.Activate();
            return;
        }

        _mainWindow = new MainWindow(_settingsStore, _settings, RegisterHotkeys, ExitApplication);
        _mainWindow.Closed += (_, _) => _mainWindow = null; // 視窗關閉後把欄位清掉，下次「顯示視窗」才會重新建立而不是誤判成還開著
        _mainWindow.Show();
        _mainWindow.Activate();
    }

    /// <summary>結束程式：釋放全域快捷鍵、系統匣圖示、單一實例鎖，再呼叫 Shutdown() 真正結束整個應用程式。由設定視窗的「退出程式」按鈕與系統匣選單的「退出程式」共用。</summary>
    private void ExitApplication()
    {
        _hotkeyManager.Dispose();
        _taskbarIcon.Dispose();
        _instanceGuard?.Dispose();
        Shutdown();
    }

    /// <summary>
    /// 四個功能共用的核心流程：快捷鍵觸發 → 顯示跨螢幕選取畫面 → 使用者拖曳選取範圍 →
    /// 依範圍擷取畫面 → 依功能種類分派到剪貼簿／存檔／OCR／標註視窗其中之一。
    /// 用 _captureInProgress 旗標擋住流程進行中又觸發新的快捷鍵，避免例如選取畫面還開著時
    /// 又按了另一個功能鍵，導致兩套選取流程互相搶奪滑鼠事件這種混亂狀態。
    /// </summary>
    private async void OnHotkeyPressed(CaptureFunction function)
    {
        if (_captureInProgress)
        {
            return;
        }

        _captureInProgress = true;
        try
        {
            var region = await _selectionService.SelectRegionAsync();
            if (region is null)
            {
                // 使用者按 Esc 取消選取，或選取範圍太小視同取消，整個流程到此結束，不做任何事。
                return;
            }

            var image = await _captureService.CaptureRegionAsync(region.Value);

            switch (function)
            {
                case CaptureFunction.CopyToClipboard:
                    ClipboardService.SetImage(ImageConversion.ToBitmapSource(image));
                    break;

                case CaptureFunction.SaveToFolder:
                    SaveCapturedImageToFolder(image);
                    break;

                case CaptureFunction.OcrToClipboard:
                    var text = await _ocrEngine.RecognizeTextAsync(image);
                    ClipboardService.SetText(text);
                    break;

                case CaptureFunction.AnnotateAndSave:
                    // 標註視窗用 Show()（非模態）而不是 ShowDialog()：不阻塞這個方法、
                    // 使用者可以在標註視窗還開著的同時繼續用快捷鍵觸發下一次全新的截圖。
                    var annotationWindow = new AnnotationWindow(image, _settings);
                    annotationWindow.Show();
                    break;
            }
        }
        catch (Exception ex)
        {
            // 目前唯一預期會走到這裡的情況是功能三找不到可用的 OCR 語言套件（見
            // WindowsMediaOcrEngine 拋出的例外訊息），直接把訊息顯示給使用者，
            // 讓他們知道發生什麼事、該怎麼處理，而不是靜默失敗、看起來像沒反應。
            MessageBox.Show(ex.Message, "ScreenshotOCR", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _captureInProgress = false;
        }
    }

    /// <summary>功能二專用：把擷取到的畫面編碼存檔，並開啟/置頂目標資料夾。功能四的「存入指定資料夾」走的是 AnnotationWindow 裡幾乎一樣的邏輯（因為那邊還要先合成標註內容），兩處刻意保持檔名規則／資料夾行為一致。</summary>
    private void SaveCapturedImageToFolder(CapturedImage image)
    {
        var bitmap = ImageConversion.ToBitmapSource(image);
        var folder = string.IsNullOrWhiteSpace(_settings.SaveFolderPath)
            ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            : _settings.SaveFolderPath!;
        Directory.CreateDirectory(folder);

        var path = FileNamingService.BuildUniqueFilePath(folder, _settings.ImageFormat);
        var bytes = ImageConversion.Encode(bitmap, _settings.ImageFormat);
        File.WriteAllBytes(path, bytes);

        FolderOpenService.OpenOrActivateFolder(folder);
    }
}
