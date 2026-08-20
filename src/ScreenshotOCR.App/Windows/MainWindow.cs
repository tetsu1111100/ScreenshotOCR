using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using ScreenshotOCR.Core.Abstractions;
using ScreenshotOCR.Core.Configuration;
using ScreenshotOCR.Core.Constants;
using ScreenshotOCR.Core.Enums;

namespace ScreenshotOCR.App.Windows;

/// <summary>
/// 主功能視窗（規格書第 3 節），透過系統匣選單「顯示視窗」開啟。內容只有四項：
/// 四個功能各自的快捷鍵設定、自動存檔資料夾、圖片格式、退出程式按鈕——刻意不含
/// 截圖歷史或 OCR 結果紀錄（規格書明確排除）。
///
/// 沒有「儲存」按鈕：每一項設定一改變就立刻呼叫 <see cref="SaveAndNotify"/> 寫回設定檔，
/// 同時通知 App.xaml.cs 用最新設定重新註冊全域快捷鍵，符合整個 App「所有操作靜默完成」
/// 的一貫風格，也避免使用者改了設定卻忘記按儲存導致沒生效的困惑。
///
/// 整個畫面用純 C# 建構（沒有搭配 .xaml 檔），跟專案裡其他幾個視窗一致的做法，
/// 好處是所有版面配置邏輯跟事件邏輯都在同一個檔案，不用在 .xaml/.xaml.cs 兩邊來回對照。
/// </summary>
internal sealed class MainWindow : Window
{
    /// <summary>Win32 VK_F4 的鍵碼，用來擋掉使用者把某個功能設成 Alt+F4（該組合保留給系統關閉視窗）。</summary>
    private const int AltF4VirtualKey = 0x73;

    private readonly ISettingsStore _settingsStore;
    private readonly AppSettings _settings;
    private readonly Action _onSettingsChanged;
    private readonly Action _onExitRequested;

    public MainWindow(ISettingsStore settingsStore, AppSettings settings, Action onSettingsChanged, Action onExitRequested)
    {
        _settingsStore = settingsStore;
        _settings = settings;
        _onSettingsChanged = onSettingsChanged;
        _onExitRequested = onExitRequested;

        Title = "ScreenshotOCR 設定";
        Width = 480;
        SizeToContent = SizeToContent.Height; // 高度依內容自動撐開，不用手動算好幾列加起來多高
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        Content = BuildLayout();
    }

    /// <summary>用一個 Grid 排出整個設定畫面：左欄是標籤、中欄是內容、右欄是額外按鈕（例如「瀏覽...」）。</summary>
    private UIElement BuildLayout()
    {
        var grid = new Grid { Margin = new Thickness(16) };
        for (var i = 0; i < 8; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var row = 0;

        // 四個功能的快捷鍵設定列，各自用 getter/setter 委派讀寫 AppSettings 對應的欄位，
        // 這樣 AddHotkeyRow 本身完全不用知道自己在處理哪一個功能，共用同一套邏輯。
        AddHotkeyRow(grid, ref row, "功能一：複製到剪貼簿",
            () => _settings.CopyToClipboardHotkey, v => _settings.CopyToClipboardHotkey = v);
        AddHotkeyRow(grid, ref row, "功能二：存檔到資料夾",
            () => _settings.SaveToFolderHotkey, v => _settings.SaveToFolderHotkey = v);
        AddHotkeyRow(grid, ref row, "功能三：OCR 複製文字",
            () => _settings.OcrToClipboardHotkey, v => _settings.OcrToClipboardHotkey = v);
        AddHotkeyRow(grid, ref row, "功能四：標註後存檔",
            () => _settings.AnnotateAndSaveHotkey, v => _settings.AnnotateAndSaveHotkey = v);

        AddSeparatorRow(grid, ref row);
        AddFolderRow(grid, ref row);
        AddFormatRow(grid, ref row);
        AddExitRow(grid, ref row);

        return grid;
    }

    /// <summary>
    /// 產生一列快捷鍵擷取欄位：唯讀文字方塊，點下去（取得焦點）後提示「請按下快捷鍵組合...」，
    /// 接著使用者實際按下的下一組按鍵就會被記錄成新的快捷鍵，直接生效並存檔——不需要另外
    /// 按確認鍵，操作方式類似許多系統設定裡常見的「按一下、按下想要的鍵、就設定好了」模式。
    /// </summary>
    private void AddHotkeyRow(Grid grid, ref int row, string label, Func<HotkeyDefinition> getter, Action<HotkeyDefinition> setter)
    {
        grid.RowDefinitions[row].Height = GridLength.Auto;

        var labelBlock = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 8, 4) };
        Grid.SetRow(labelBlock, row);
        Grid.SetColumn(labelBlock, 0);

        var textBox = new TextBox
        {
            Text = getter().ToString(),
            IsReadOnly = true, // 唯讀：使用者不能用鍵盤打字修改，只能透過「按下新的快捷鍵組合」來改
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(6, 4, 6, 4),
            Margin = new Thickness(0, 4, 0, 4),
            Cursor = Cursors.Hand,
        };

        textBox.GotFocus += (_, _) => textBox.Text = "請按下快捷鍵組合...";
        textBox.LostFocus += (_, _) => textBox.Text = getter().ToString();
        textBox.PreviewKeyDown += (_, e) =>
        {
            e.Handled = true; // 一律攔截，不讓按鍵繼續往下傳（例如 Tab 鍵跳到下一個控制項的預設行為）

            // WPF 的一個常見陷阱：當 Alt 鍵被按住時，實際按下的鍵會回報成 Key.System，
            // 真正的鍵要從 e.SystemKey 讀，不能直接用 e.Key（會一律拿到 Key.System）。
            // 因為預設四個快捷鍵都是 Alt+某鍵，這裡一定要處理到這個狀況。
            var actualKey = e.Key == Key.System ? e.SystemKey : e.Key;
            if (IsModifierOnly(actualKey))
            {
                // 使用者剛按下 Alt/Ctrl/Shift/Win 本身、還沒按主鍵，先不處理，等主鍵一起按下再判斷。
                return;
            }

            var modifiers = ToHotkeyModifiers(Keyboard.Modifiers);
            var virtualKey = KeyInterop.VirtualKeyFromKey(actualKey);

            if (modifiers == HotkeyModifiers.None)
            {
                // 沒有搭配任何修飾鍵（例如使用者只按了單一個字母鍵），不視為有效快捷鍵組合，
                // 維持原本設定不變，避免整個系統的按鍵都被攔截（那樣會嚴重干擾使用者打字）。
                textBox.Text = getter().ToString();
                return;
            }

            if (modifiers == HotkeyModifiers.Alt && virtualKey == AltF4VirtualKey)
            {
                // Alt+F4 保留給系統關閉視窗，規格書第 4 節明確要求不指派給本程式任何功能。
                textBox.Text = getter().ToString();
                return;
            }

            var hotkey = new HotkeyDefinition(modifiers, virtualKey);
            setter(hotkey);
            textBox.Text = hotkey.ToString();
            SaveAndNotify();
        };

        Grid.SetRow(textBox, row);
        Grid.SetColumn(textBox, 1);
        Grid.SetColumnSpan(textBox, 2);

        grid.Children.Add(labelBlock);
        grid.Children.Add(textBox);
        row++;
    }

    /// <summary>判斷這個按鍵本身是不是修飾鍵（Alt/Ctrl/Shift/Win 的左右鍵），是的話代表使用者還沒按到「主鍵」。</summary>
    private static bool IsModifierOnly(Key key) =>
        key is Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;

    /// <summary>把 WPF 的 <see cref="ModifierKeys"/>（目前哪些修飾鍵被按住）轉成 Core 專案定義的 <see cref="HotkeyModifiers"/>。</summary>
    private static HotkeyModifiers ToHotkeyModifiers(ModifierKeys modifiers)
    {
        var result = HotkeyModifiers.None;
        if (modifiers.HasFlag(ModifierKeys.Alt)) result |= HotkeyModifiers.Alt;
        if (modifiers.HasFlag(ModifierKeys.Control)) result |= HotkeyModifiers.Control;
        if (modifiers.HasFlag(ModifierKeys.Shift)) result |= HotkeyModifiers.Shift;
        if (modifiers.HasFlag(ModifierKeys.Windows)) result |= HotkeyModifiers.Win;
        return result;
    }

    private void AddSeparatorRow(Grid grid, ref int row)
    {
        var separator = new Separator { Margin = new Thickness(0, 8, 0, 8) };
        Grid.SetRow(separator, row);
        Grid.SetColumnSpan(separator, 3);
        grid.Children.Add(separator);
        row++;
    }

    /// <summary>存檔資料夾設定列：顯示目前路徑（未設定過時顯示桌面路徑，僅供顯示，不會提早把 null 寫死進設定），搭配「瀏覽...」按鈕選擇新資料夾。</summary>
    private void AddFolderRow(Grid grid, ref int row)
    {
        var labelBlock = new TextBlock { Text = "存檔資料夾", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 8, 4) };
        Grid.SetRow(labelBlock, row);
        Grid.SetColumn(labelBlock, 0);

        // 顯示用的路徑：規格書規定「尚未設定過時，預設路徑為使用者桌面」，這裡只是顯示這個
        // 預設值給使用者看，_settings.SaveFolderPath 本身仍然維持 null，直到使用者真的
        // 透過「瀏覽...」選了資料夾才會寫入實際路徑（跟功能二/四執行時的邏輯一致）。
        var currentFolder = string.IsNullOrWhiteSpace(_settings.SaveFolderPath)
            ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            : _settings.SaveFolderPath!;

        var pathBox = new TextBox
        {
            Text = currentFolder,
            IsReadOnly = true,
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(6, 4, 6, 4),
            Margin = new Thickness(0, 4, 4, 4),
        };
        Grid.SetRow(pathBox, row);
        Grid.SetColumn(pathBox, 1);

        var browseButton = new Button { Content = "瀏覽...", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 4, 0, 4) };
        browseButton.Click += (_, _) =>
        {
            // OpenFolderDialog 是 .NET 8 才新增的 WPF 原生資料夾選擇對話框，
            // 不需要額外參考 System.Windows.Forms 或第三方套件。
            var dialog = new OpenFolderDialog
            {
                InitialDirectory = pathBox.Text,
                Title = "選擇自動存檔資料夾",
            };

            if (dialog.ShowDialog(this) == true)
            {
                _settings.SaveFolderPath = dialog.FolderName;
                pathBox.Text = dialog.FolderName;
                SaveAndNotify();
            }
        };
        Grid.SetRow(browseButton, row);
        Grid.SetColumn(browseButton, 2);

        grid.Children.Add(labelBlock);
        grid.Children.Add(pathBox);
        grid.Children.Add(browseButton);
        row++;
    }

    /// <summary>檔案格式設定列：JPG／PNG 二選一的 RadioButton（規格書 3 節，預設 jpg）。</summary>
    private void AddFormatRow(Grid grid, ref int row)
    {
        var labelBlock = new TextBlock { Text = "檔案格式", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 8, 4) };
        Grid.SetRow(labelBlock, row);
        Grid.SetColumn(labelBlock, 0);

        var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };

        // 兩個 RadioButton 給同一個 GroupName，WPF 會自動處理「兩者互斥、只能選一個」的行為。
        var jpgRadio = new RadioButton { Content = "JPG", GroupName = "ImageFormat", Margin = new Thickness(0, 0, 16, 0), IsChecked = _settings.ImageFormat == ImageFileFormat.Jpg };
        var pngRadio = new RadioButton { Content = "PNG", GroupName = "ImageFormat", IsChecked = _settings.ImageFormat == ImageFileFormat.Png };

        jpgRadio.Checked += (_, _) => { _settings.ImageFormat = ImageFileFormat.Jpg; SaveAndNotify(); };
        pngRadio.Checked += (_, _) => { _settings.ImageFormat = ImageFileFormat.Png; SaveAndNotify(); };

        panel.Children.Add(jpgRadio);
        panel.Children.Add(pngRadio);

        Grid.SetRow(panel, row);
        Grid.SetColumn(panel, 1);
        Grid.SetColumnSpan(panel, 2);

        grid.Children.Add(labelBlock);
        grid.Children.Add(panel);
        row++;
    }

    /// <summary>退出程式按鈕（規格書第 3 節：視窗內容必須包含這個按鈕）。</summary>
    private void AddExitRow(Grid grid, ref int row)
    {
        var exitButton = new Button
        {
            Content = "退出程式",
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(0, 16, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        exitButton.Click += (_, _) => _onExitRequested();

        Grid.SetRow(exitButton, row);
        Grid.SetColumnSpan(exitButton, 3);
        grid.Children.Add(exitButton);
        row++;
    }

    /// <summary>把目前設定整份寫回設定檔，並通知 App.xaml.cs（見建構子的 onSettingsChanged 委派）用最新設定重新註冊全域快捷鍵。</summary>
    private void SaveAndNotify()
    {
        _settingsStore.Save(_settings);
        _onSettingsChanged();
    }
}
