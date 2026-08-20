using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using ScreenshotOCR.App.Interop;
using ScreenshotOCR.Core.Models;

namespace ScreenshotOCR.App.Windows;

/// <summary>
/// 覆蓋單一實體螢幕的全透明選取遮罩視窗。多螢幕情境下由 <see cref="ScreenSelectionService"/>
/// 幫每個螢幕各建立一個實例；本類別只負責「這一台螢幕」的畫面呈現與滑鼠/鍵盤輸入，
/// 完全不知道其他螢幕的存在，跨螢幕的選取範圍整合邏輯都交給呼叫端（見
/// <see cref="ScreenshotOCR.App.Services.ScreenSelectionService"/> 的說明）。
///
/// 視覺效果是常見的「螢幕變暗、選取範圍內維持原本亮度」——做法是用一個
/// <see cref="Path"/>，Data 設成「整個視窗矩形」扣掉「選取範圍矩形」的差集
/// （<see cref="GeometryCombineMode.Exclude"/>），只在扣除後剩下的區域畫半透明黑色，
/// 選取範圍內自然就沒有東西蓋住、維持原本畫面亮度。
///
/// 視窗位置刻意不透過 WPF 的 Window.Left/Top 設定（那是 DIP，會受目前 DPI 影響換算結果），
/// 而是等視窗 Loaded 後，直接呼叫 Win32 SetWindowPos 用實體像素精確定位／設定大小，
/// 詳細原因見 <see cref="NativeMethods.SetWindowBoundsPixels"/> 的說明——這是確保多螢幕、
/// 多 DPI 下選取框精準對齊每一台螢幕邊界的關鍵。
/// </summary>
internal sealed class SelectionOverlayWindow : Window
{
    private readonly Path _dimPath;
    private readonly Rectangle _selectionBorder;
    private readonly TextBlock _sizeLabel;
    private readonly MonitorInfo _monitor;

    /// <summary>滑鼠在這台螢幕的覆蓋視窗上按下時觸發，攜帶「虛擬螢幕座標系統」下的絕對位置（見 Window.PointToScreen 的說明）。</summary>
    public event Action<Point>? DragStarted;

    /// <summary>滑鼠在拖曳中移動時觸發（含滑鼠移出這台視窗範圍、跑到另一台螢幕的情況，因為拖曳期間有滑鼠捕獲，見 OnMouseMove）。</summary>
    public event Action<Point>? DragMoved;

    /// <summary>滑鼠放開、拖曳完成時觸發。</summary>
    public event Action? DragCompleted;

    /// <summary>使用者按 Esc 取消選取時觸發。</summary>
    public event Action? CancelRequested;

    /// <summary>這個覆蓋視窗對應到的實體螢幕資訊。</summary>
    public MonitorInfo Monitor => _monitor;

    public SelectionOverlayWindow(MonitorInfo monitor)
    {
        _monitor = monitor;

        WindowStyle = WindowStyle.None;      // 不要標題列/邊框，純粹是一層覆蓋畫面
        AllowsTransparency = true;           // 搭配下面的 Background=Transparent，讓沒畫東西的地方能透出底下真正的桌面
        Background = Brushes.Transparent;    // 注意：是「透明色」而不是 null——WPF 裡 null 背景不會接收滑鼠事件，Transparent 才會
        ShowInTaskbar = false;               // 不要出現在工作列，這只是一個暫時性的操作用視窗
        Topmost = true;                      // 必須蓋在所有其他視窗（含工作列）之上，使用者才能在任何畫面內容上方拖曳選取
        ResizeMode = ResizeMode.NoResize;
        Cursor = Cursors.Cross;              // 十字游標提示「這裡可以拖曳選取」
        WindowStartupLocation = WindowStartupLocation.Manual;

        // 這裡先給一個極小的初始尺寸/位置，真正的位置與大小要等 Loaded 事件後，
        // 用 Win32 SetWindowPos 以實體像素重新設定（見 ApplyPhysicalBounds）。
        Left = 0;
        Top = 0;
        Width = 1;
        Height = 1;

        var canvas = new Canvas();

        _dimPath = new Path { Fill = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)) };

        _selectionBorder = new Rectangle
        {
            Stroke = Brushes.DeepSkyBlue,
            StrokeThickness = 1.5,
            StrokeDashArray = [4, 2],
            Visibility = Visibility.Collapsed, // 還沒開始拖曳前不顯示選取框
        };

        _sizeLabel = new TextBlock
        {
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)),
            Padding = new Thickness(4, 2, 4, 2),
            FontSize = 12,
            Visibility = Visibility.Collapsed, // 拖曳中才顯示目前選取的寬x高，方便使用者抓範圍
        };

        canvas.Children.Add(_dimPath);
        canvas.Children.Add(_selectionBorder);
        canvas.Children.Add(_sizeLabel);
        Content = canvas;

        MouseLeftButtonDown += OnMouseLeftButtonDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseLeftButtonUp;
        KeyDown += OnKeyDown;
        SizeChanged += (_, _) => ResetDimToFullWindow();
        Loaded += (_, _) => ApplyPhysicalBounds();
    }

    /// <summary>視窗顯示後，改用 Win32 SetWindowPos 以「這台螢幕的實體像素邊界」精確定位/設定大小，取代 WPF 的 DIP 座標系統。</summary>
    private void ApplyPhysicalBounds()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        NativeMethods.SetWindowBoundsPixels(hwnd, _monitor.Bounds.X, _monitor.Bounds.Y, _monitor.Bounds.Width, _monitor.Bounds.Height);
    }

    /// <summary>還沒有任何選取範圍時，整個視窗都要是暗色遮罩（等於「挖空區域」是空的）。</summary>
    private void ResetDimToFullWindow()
    {
        _dimPath.Data = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight));
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // CaptureMouse 讓這個視窗在滑鼠移出視窗範圍（甚至移到另一台螢幕）之後，
        // 仍然持續收到 MouseMove/MouseUp 事件——這是選取範圍能夠「跨螢幕拖曳」的關鍵：
        // 一開始在哪台螢幕按下滑鼠，接下來全部的拖曳事件都由那台螢幕的視窗負責接收。
        CaptureMouse();
        // PointToScreen 把「這個視窗內的相對座標」轉成「虛擬螢幕座標系統下的絕對座標」，
        // 這樣不管事件是哪一台螢幕的視窗觸發的，回報出去的座標系統都是統一的。
        DragStarted?.Invoke(PointToScreen(e.GetPosition(this)));
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (IsMouseCaptured)
        {
            DragMoved?.Invoke(PointToScreen(e.GetPosition(this)));
        }
    }

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
            DragCompleted?.Invoke();
        }
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CancelRequested?.Invoke();
        }
    }

    /// <summary>
    /// 依目前全域選取範圍（虛擬螢幕座標系統下的絕對座標）更新本視窗的挖空遮罩、選取框、
    /// 尺寸標籤。這個方法會被呼叫端（ScreenSelectionService）在拖曳過程中對「每一個」
    /// 螢幕的覆蓋視窗各呼叫一次，每個視窗各自算出跟自己有沒有重疊、重疊到哪裡。
    /// </summary>
    public void UpdateSelection(ScreenRect? globalRect)
    {
        if (globalRect is null || globalRect.Value.IsEmpty)
        {
            ResetDimToFullWindow();
            _selectionBorder.Visibility = Visibility.Collapsed;
            _sizeLabel.Visibility = Visibility.Collapsed;
            return;
        }

        var rect = globalRect.Value;
        // PointFromScreen 是 PointToScreen 的反向操作：把「虛擬螢幕座標系統下的絕對座標」
        // 換算回「這個視窗內部的相對座標」，即使選取範圍的角落落在這台螢幕範圍之外
        // （選取範圍橫跨多台螢幕時很常見），算出來的還是合法的座標值，只是可能是負數或超出視窗大小。
        var topLeftLocal = PointFromScreen(new Point(rect.Left, rect.Top));
        var bottomRightLocal = PointFromScreen(new Point(rect.Right, rect.Bottom));
        var localRect = new Rect(topLeftLocal, bottomRightLocal);

        // 核心視覺效果：整個視窗矩形扣掉選取範圍矩形，畫出來就是「選取範圍以外全部變暗」。
        // 就算 localRect 超出視窗邊界（選取範圍在別的螢幕上），Exclude 運算結果依然正確，
        // 只是這台視窗看起來會是「整片都變暗」（因為挖空的洞根本不在這台螢幕的可視範圍內）。
        var fullGeometry = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight));
        var holeGeometry = new RectangleGeometry(localRect);
        _dimPath.Data = new CombinedGeometry(GeometryCombineMode.Exclude, fullGeometry, holeGeometry);

        Canvas.SetLeft(_selectionBorder, localRect.X);
        Canvas.SetTop(_selectionBorder, localRect.Y);
        _selectionBorder.Width = Math.Max(0, localRect.Width);
        _selectionBorder.Height = Math.Max(0, localRect.Height);
        _selectionBorder.Visibility = Visibility.Visible;

        // 尺寸標籤顯示的是「整個選取範圍」的寬高（rect，虛擬螢幕座標），不是這台螢幕內部
        // 看到的局部尺寸（localRect），這樣不管游標目前在哪台螢幕，看到的數字都是一致的。
        _sizeLabel.Text = $"{rect.Width} x {rect.Height}";
        Canvas.SetLeft(_sizeLabel, Math.Max(0, localRect.X));
        Canvas.SetTop(_sizeLabel, Math.Max(0, localRect.Y - 22));
        _sizeLabel.Visibility = Visibility.Visible;
    }
}
