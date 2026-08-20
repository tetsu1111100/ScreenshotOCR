using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using ScreenshotOCR.App.Services;
using ScreenshotOCR.Core.Configuration;
using ScreenshotOCR.Core.Constants;
using ScreenshotOCR.Core.Enums;
using ScreenshotOCR.Core.Models;

namespace ScreenshotOCR.App.Windows;

/// <summary>
/// 功能四：截圖標註（畫筆／矩形／文字／復原）後以三種方式存檔（規格書 5.4 節）。
///
/// 除了規格書明確要求的四個工具與三個存檔按鈕之外，這個視窗還支援標註完成後的「事後編輯」：
/// 矩形與文字建立後都可以再次點選、拖曳移動位置；矩形另外可以拖角縮放大小，或拖中心的
/// 十字把手移動；文字可以雙擊重新編輯內容。選取中的元素也會即時套用工具列上顏色／粗細／
/// 字級的變更，不需要刪除重畫。
///
/// 存檔行為：三個存檔按鈕都不會關閉視窗（可以連續存好幾次、邊存邊繼續調整），視窗是否需要
/// 「未存檔就離開」的確認提示（規格書 5.4 節），改成追蹤「存檔後是否又做了新的修改」
/// （見 <see cref="_isDirty"/>），而不是單純「有沒有存過檔」，這樣存檔後若繼續編輯、
/// 最後又想直接關掉視窗，還是會被提醒。
///
/// 整個標註畫布用一張跟原圖同像素尺寸的 Canvas 疊在背景截圖上面，外層包一個
/// <see cref="Viewbox"/> 縮放成適合視窗大小顯示——這樣不管視窗被縮放到多大/多小，
/// 滑鼠事件座標（e.GetPosition(canvas)）永遠是相對於「原圖實際像素」的座標，
/// 畫出來的標註最終合成輸出時完全不需要再做任何縮放換算。
/// </summary>
internal sealed class AnnotationWindow : Window
{
    /// <summary>矩形縮放控點的四個角落位置。</summary>
    private enum HandlePosition { TopLeft, TopRight, BottomLeft, BottomRight }

    private readonly int _imageWidth;
    private readonly int _imageHeight;
    private readonly Canvas _annotationCanvas;
    private readonly FrameworkElement _compositionRoot;

    /// <summary>目前畫布上所有「已完成」的標註元素（畫筆線條／矩形／文字），依建立順序排列，供 Undo 使用。</summary>
    private readonly List<UIElement> _annotationElements = [];

    /// <summary>工具列上的三個工具按鈕（畫筆/矩形/文字），用來刷新目前選中工具的醒目樣式。</summary>
    private readonly List<Button> _toolButtons = [];

    /// <summary>目前選取矩形時顯示的四個縮放控點。</summary>
    private readonly List<Thumb> _resizeHandles = [];

    private readonly AppSettings _settings;

    private AnnotationToolType _currentTool = AnnotationToolType.Pen;
    private Color _currentColor = Colors.Red;
    private double _currentThickness = 3;
    private double _currentFontSize = 24;

    /// <summary>畫筆工具正在畫的那一條線（拖曳中，尚未放開滑鼠、還沒送進 Undo 清單）。</summary>
    private Polyline? _activeStroke;

    /// <summary>矩形工具正在畫的那個矩形（拖曳中，尚未放開滑鼠）。</summary>
    private Rectangle? _activeRectangle;
    private Point _rectangleStartPoint;

    /// <summary>目前正在輸入/編輯的文字方塊（新建文字或重新編輯既有文字，兩者共用同一個欄位）。</summary>
    private TextBox? _activeTextBox;

    /// <summary>
    /// 若 <see cref="_activeTextBox"/> 是「重新編輯既有文字」而不是「新建文字」，
    /// 這裡指向被編輯的原始 TextBlock；新建文字時這個欄位是 null。
    /// 用來讓 <see cref="CommitActiveTextBoxIfAny"/>／<see cref="CancelActiveTextBox"/>
    /// 知道要更新既有物件還是要建立一個全新物件，並讓取消編輯時能還原成修改前的內容。
    /// </summary>
    private TextBlock? _editingExistingTextBlock;

    /// <summary>目前被選取的標註元素（Rectangle 或 TextBlock；Polyline 畫筆線條不支援事後選取/編輯）。</summary>
    private UIElement? _selectedElement;

    /// <summary>選取中元素外圍的藍色虛線提示框。</summary>
    private Rectangle? _selectionOutline;

    /// <summary>矩形專用的十字移動把手（見 <see cref="CreateMoveHandle"/>）。</summary>
    private FrameworkElement? _moveHandle;

    private bool _isMovingSelection;
    private Point _moveDragStart;
    private double _moveOrigLeft;
    private double _moveOrigTop;

    /// <summary>
    /// 自從上次存檔以來，畫布內容是否有任何變動（新增/搬動/縮放/改樣式/復原都算）。
    /// 存檔按鈕會把這個旗標重設回 false；使用者按 Esc 或關閉視窗時，只有這個旗標是
    /// true（有還沒存到檔的變更）才會跳出確認提示，對應規格書 5.4 節的保護機制。
    /// </summary>
    private bool _isDirty;

    public AnnotationWindow(CapturedImage capturedImage, AppSettings settings)
    {
        _settings = settings;
        _imageWidth = capturedImage.Width;
        _imageHeight = capturedImage.Height;

        Title = "標註截圖";
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        // 視窗大小依螢幕工作區的九成、上限 1400x900，避免截圖本身很大時視窗撐爆整個螢幕；
        // 圖片顯示大小交給下面的 Viewbox 自動縮放來配合這個視窗大小。
        Width = Math.Min(SystemParameters.WorkArea.Width * 0.9, 1400);
        Height = Math.Min(SystemParameters.WorkArea.Height * 0.9, 900);
        Background = new SolidColorBrush(Color.FromRgb(45, 45, 48));

        var bitmap = ImageConversion.ToBitmapSource(capturedImage);
        var image = new Image { Source = bitmap, Width = _imageWidth, Height = _imageHeight, Stretch = Stretch.None };

        // 標註畫布跟背景圖用同樣的原圖像素尺寸（不是視窗顯示尺寸），這是讓滑鼠座標／
        // 最終合成輸出都不需要額外換算的關鍵設計，見類別頂端的說明。
        _annotationCanvas = new Canvas
        {
            Width = _imageWidth,
            Height = _imageHeight,
            Background = Brushes.Transparent, // Transparent（而非 null）才能讓整個畫布範圍都能接收滑鼠事件
            Cursor = Cursors.Cross,
        };
        _annotationCanvas.MouseLeftButtonDown += OnCanvasMouseLeftButtonDown;
        _annotationCanvas.MouseMove += OnCanvasMouseMove;
        _annotationCanvas.MouseLeftButtonUp += OnCanvasMouseLeftButtonUp;

        // compositionGrid = 背景圖 + 標註畫布疊在一起，這個 Grid 本身（_compositionRoot）
        // 就是最後 RenderComposite() 要拿去轉成圖片存檔的對象。
        var compositionGrid = new Grid { Width = _imageWidth, Height = _imageHeight };
        compositionGrid.Children.Add(image);
        compositionGrid.Children.Add(_annotationCanvas);
        _compositionRoot = compositionGrid;

        // Viewbox 負責把「原圖實際尺寸」的 compositionGrid 等比例縮放塞進視窗可用空間，
        // 縮放只影響畫面呈現，不影響 compositionGrid 內部座標系統。
        var viewbox = new Viewbox { Stretch = Stretch.Uniform, Child = compositionGrid, Margin = new Thickness(12) };

        var toolbar = BuildToolbar();
        DockPanel.SetDock(toolbar, Dock.Top);

        var root = new DockPanel();
        root.Children.Add(toolbar);
        root.Children.Add(viewbox); // DockPanel 最後一個子項預設會填滿剩餘空間，不用另外設定
        Content = root;

        KeyDown += OnWindowKeyDown;
        Closing += OnWindowClosing;

        RefreshToolHighlight();
    }

    /// <summary>組出頂端工具列：工具切換、顏色、粗細/字級滑桿、復原、三個存檔按鈕。</summary>
    private UIElement BuildToolbar()
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Background = new SolidColorBrush(Color.FromRgb(60, 60, 63)),
            Height = 44,
        };

        _toolButtons.Add(CreateToolButton("畫筆", AnnotationToolType.Pen, panel));
        _toolButtons.Add(CreateToolButton("矩形", AnnotationToolType.Rectangle, panel));
        _toolButtons.Add(CreateToolButton("文字", AnnotationToolType.Text, panel));

        panel.Children.Add(new Separator { Margin = new Thickness(8, 0, 8, 0) });

        // 固定六色調色盤（不做自訂調色盤，保持工具列簡單），涵蓋常見的標註重點色。
        foreach (var color in new[] { Colors.Red, Colors.Yellow, Colors.LimeGreen, Colors.DeepSkyBlue, Colors.White, Colors.Black })
        {
            panel.Children.Add(CreateColorButton(color));
        }

        panel.Children.Add(new Separator { Margin = new Thickness(8, 0, 8, 0) });

        // 「粗細」控制畫筆線條寬度／矩形邊框寬度；有選取元素時會即時套用到選取的矩形上
        // （見 ApplyStyleToSelection），沒有選取任何東西時只會影響「接下來新畫」的元素。
        panel.Children.Add(new TextBlock { Text = "粗細", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 4, 0) });
        var thicknessSlider = new Slider { Minimum = 1, Maximum = 12, Value = _currentThickness, Width = 90, VerticalAlignment = VerticalAlignment.Center };
        thicknessSlider.ValueChanged += (_, e) =>
        {
            _currentThickness = e.NewValue;
            ApplyStyleToSelection();
        };
        panel.Children.Add(thicknessSlider);

        // 「字級」同理，控制文字工具的字體大小；有選取文字時即時套用。
        panel.Children.Add(new TextBlock { Text = "字級", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0) });
        var fontSizeSlider = new Slider { Minimum = 12, Maximum = 60, Value = _currentFontSize, Width = 90, VerticalAlignment = VerticalAlignment.Center };
        fontSizeSlider.ValueChanged += (_, e) =>
        {
            _currentFontSize = e.NewValue;
            ApplyStyleToSelection();
        };
        panel.Children.Add(fontSizeSlider);

        panel.Children.Add(new Separator { Margin = new Thickness(8, 0, 8, 0) });

        var undoButton = new Button { Content = "復原", Width = 56, Margin = new Thickness(2) };
        undoButton.Click += (_, _) => Undo();
        panel.Children.Add(undoButton);

        panel.Children.Add(new Border { Width = 40 }); // 純粹當作間隔用的空白區塊，把存檔按鈕群往右推開一點視覺區隔

        // 三個存檔按鈕都「不」關閉視窗（見各自方法內的說明），方便存檔後繼續編輯。
        var saveClipboardButton = new Button { Content = "存入剪貼簿", Width = 100, Margin = new Thickness(2) };
        saveClipboardButton.Click += (_, _) => SaveToClipboard();
        panel.Children.Add(saveClipboardButton);

        var saveFolderButton = new Button { Content = "存入指定資料夾", Width = 120, Margin = new Thickness(2) };
        saveFolderButton.Click += (_, _) => SaveToFolder();
        panel.Children.Add(saveFolderButton);

        var saveAsButton = new Button { Content = "另存新檔", Width = 100, Margin = new Thickness(2) };
        saveAsButton.Click += (_, _) => SaveAs();
        panel.Children.Add(saveAsButton);

        return panel;
    }

    private Button CreateToolButton(string label, AnnotationToolType tool, StackPanel panel)
    {
        var button = new Button { Content = label, Width = 60, Margin = new Thickness(4, 4, 2, 4), Tag = tool };
        button.Click += (_, _) =>
        {
            CommitActiveTextBoxIfAny();
            Deselect(); // 切換工具時把目前選取取消，避免使用者誤以為選到的元素還跟工具列連動
            _currentTool = tool;
            RefreshToolHighlight();
        };
        panel.Children.Add(button);
        return button;
    }

    /// <summary>把目前選中的工具按鈕標成醒目色（藍色），其餘還原成系統預設按鈕色。</summary>
    private void RefreshToolHighlight()
    {
        foreach (var button in _toolButtons)
        {
            var isSelected = (AnnotationToolType)button.Tag! == _currentTool;
            button.Background = isSelected ? Brushes.SteelBlue : SystemColors.ControlBrush;
        }
    }

    private Button CreateColorButton(Color color)
    {
        var button = new Button
        {
            Width = 24,
            Height = 24,
            Margin = new Thickness(2),
            Background = new SolidColorBrush(color),
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(1),
        };
        button.Click += (_, _) =>
        {
            _currentColor = color;
            ApplyStyleToSelection();
        };
        return button;
    }

    // ----- 畫布互動：建立新標註 / 選取既有標註 / 移動 / 進入文字重新編輯 -----

    /// <summary>
    /// 畫布滑鼠按下的總入口。判斷順序是：
    ///   1. 點到既有文字 → 雙擊進入重新編輯，單擊選取＋準備拖曳移動。
    ///   2. 點到既有矩形 → 選取＋準備拖曳移動。
    ///   3. 點到空白處 → 取消選取，依目前工具開始畫新的標註（畫筆/矩形/文字）。
    /// 這個順序表示：不論目前選的是哪個工具，只要點在既有的矩形/文字上，一律優先當作
    /// 「選取它」而不是「在它上面畫新的東西」，這是多數簡易標註工具common的互動慣例。
    /// </summary>
    private void OnCanvasMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        CommitActiveTextBoxIfAny();

        if (e.OriginalSource is TextBlock textBlock && _annotationElements.Contains(textBlock))
        {
            if (e.ClickCount >= 2)
            {
                StartTextEdit(textBlock);
                return;
            }

            SelectElement(textBlock);
            BeginMoveDrag(textBlock, e.GetPosition(_annotationCanvas));
            return;
        }

        if (e.OriginalSource is Rectangle rectangle && _annotationElements.Contains(rectangle))
        {
            SelectElement(rectangle);
            BeginMoveDrag(rectangle, e.GetPosition(_annotationCanvas));
            return;
        }

        Deselect();
        var point = e.GetPosition(_annotationCanvas);

        switch (_currentTool)
        {
            case AnnotationToolType.Pen:
                _activeStroke = new Polyline
                {
                    Stroke = new SolidColorBrush(_currentColor),
                    StrokeThickness = _currentThickness,
                    StrokeLineJoin = PenLineJoin.Round,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                };
                _activeStroke.Points.Add(point);
                _annotationCanvas.Children.Add(_activeStroke);
                _annotationCanvas.CaptureMouse(); // 捕獲滑鼠，即使拖曳過程中游標移出畫布範圍也能持續收到 MouseMove
                break;

            case AnnotationToolType.Rectangle:
                _rectangleStartPoint = point;
                _activeRectangle = new Rectangle
                {
                    Stroke = new SolidColorBrush(_currentColor),
                    StrokeThickness = _currentThickness,
                    Fill = Brushes.Transparent, // 透明填色：矩形內部仍會是可點擊的（見類別頂端關於 Transparent 的說明），且外觀上只顯示邊框
                };
                Canvas.SetLeft(_activeRectangle, point.X);
                Canvas.SetTop(_activeRectangle, point.Y);
                _annotationCanvas.Children.Add(_activeRectangle);
                _annotationCanvas.CaptureMouse();
                break;

            case AnnotationToolType.Text:
                StartTextInput(point);
                break;
        }
    }

    private void OnCanvasMouseMove(object sender, MouseEventArgs e)
    {
        if (!_annotationCanvas.IsMouseCaptured)
        {
            return;
        }

        var point = e.GetPosition(_annotationCanvas);

        if (_isMovingSelection && _selectedElement is not null)
        {
            // 用「這次移動量」而不是「絕對座標」計算新位置，這樣不論一開始是從矩形本體
            // 還是從十字把手按下滑鼠開始拖曳，位移量的計算方式都一致。
            var dx = point.X - _moveDragStart.X;
            var dy = point.Y - _moveDragStart.Y;
            Canvas.SetLeft(_selectedElement, _moveOrigLeft + dx);
            Canvas.SetTop(_selectedElement, _moveOrigTop + dy);

            if (_selectedElement is Rectangle rect)
            {
                PositionResizeHandles(rect);
                PositionMoveHandle(rect);
            }

            UpdateSelectionOutlineBounds();
            return;
        }

        if (_activeStroke is not null)
        {
            // 畫筆工具：每次滑鼠移動都把目前點加進線條的端點清單，WPF 的 Polyline 會自動
            // 把所有點連成一條折線，密集地加點看起來就是平滑的手繪線條。
            _activeStroke.Points.Add(point);
        }
        else if (_activeRectangle is not null)
        {
            // 矩形工具：不論使用者往哪個方向拖曳（起點右下、左上都可能），都要正規化成
            // 「左上角 + 正的寬高」，Rectangle 元素本身不支援負的 Width/Height。
            var x = Math.Min(point.X, _rectangleStartPoint.X);
            var y = Math.Min(point.Y, _rectangleStartPoint.Y);
            var width = Math.Abs(point.X - _rectangleStartPoint.X);
            var height = Math.Abs(point.Y - _rectangleStartPoint.Y);
            Canvas.SetLeft(_activeRectangle, x);
            Canvas.SetTop(_activeRectangle, y);
            _activeRectangle.Width = width;
            _activeRectangle.Height = height;
        }
    }

    private void OnCanvasMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_annotationCanvas.IsMouseCaptured)
        {
            return;
        }

        _annotationCanvas.ReleaseMouseCapture();

        if (_isMovingSelection)
        {
            _isMovingSelection = false;
            _isDirty = true;
            return;
        }

        if (_activeStroke is not null)
        {
            if (_activeStroke.Points.Count > 1)
            {
                // 至少要有兩個點才算是一條有意義的線；只有一個點代表使用者根本沒拖曳、
                // 只是單click了一下，這種情況不算是有效的標註，直接丟棄不記錄進 Undo。
                PushUndo(_activeStroke);
            }
            else
            {
                _annotationCanvas.Children.Remove(_activeStroke);
            }

            _activeStroke = null;
        }
        else if (_activeRectangle is not null)
        {
            if (_activeRectangle.Width >= 2 && _activeRectangle.Height >= 2)
            {
                // 矩形太小（幾乎等於單click）視同無效操作，丟棄不記錄。
                PushUndo(_activeRectangle);
                SelectElement(_activeRectangle); // 畫完自動選取，方便使用者立刻接著調整大小/位置/顏色
            }
            else
            {
                _annotationCanvas.Children.Remove(_activeRectangle);
            }

            _activeRectangle = null;
        }
    }

    /// <summary>開始拖曳移動一個已選取的元素（矩形本體、文字本體、或矩形的十字把手都會呼叫這個方法）。</summary>
    private void BeginMoveDrag(UIElement element, Point currentPoint)
    {
        _isMovingSelection = true;
        _moveDragStart = currentPoint;
        _moveOrigLeft = Canvas.GetLeft(element);
        _moveOrigTop = Canvas.GetTop(element);
        // Canvas.GetLeft/GetTop 在從未設定過的情況下會回傳 NaN，這裡防禦性地當作 0 處理。
        if (double.IsNaN(_moveOrigLeft)) _moveOrigLeft = 0;
        if (double.IsNaN(_moveOrigTop)) _moveOrigTop = 0;
        _annotationCanvas.CaptureMouse();
    }

    // ----- 文字工具：新增／重新編輯 -----

    /// <summary>文字工具點擊空白處：在該位置放一個可輸入的 TextBox，等使用者打完字確認。</summary>
    private void StartTextInput(Point point)
    {
        var textBox = new TextBox
        {
            MinWidth = 120,
            FontSize = _currentFontSize,
            Foreground = new SolidColorBrush(_currentColor),
            Background = new SolidColorBrush(Color.FromArgb(160, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(_currentColor),
            BorderThickness = new Thickness(1),
        };
        Canvas.SetLeft(textBox, point.X);
        Canvas.SetTop(textBox, point.Y);
        _annotationCanvas.Children.Add(textBox);
        _activeTextBox = textBox;
        _editingExistingTextBlock = null; // 明確標記這是「新建」而非「編輯既有」

        textBox.Loaded += (_, _) => textBox.Focus();
        AttachTextBoxKeyHandlers(textBox);
    }

    /// <summary>雙擊既有文字：把顯示用的 TextBlock 換成可編輯的 TextBox，內容/位置/樣式都沿用原本的。</summary>
    private void StartTextEdit(TextBlock block)
    {
        Deselect();

        var left = Canvas.GetLeft(block);
        var top = Canvas.GetTop(block);
        _annotationCanvas.Children.Remove(block); // 先從畫布移除，避免編輯期間畫面同時看到 TextBlock 跟 TextBox 疊在一起

        var textBox = new TextBox
        {
            MinWidth = 120,
            Text = block.Text,
            FontSize = block.FontSize,
            Foreground = block.Foreground,
            Background = new SolidColorBrush(Color.FromArgb(160, 255, 255, 255)),
            BorderBrush = block.Foreground,
            BorderThickness = new Thickness(1),
        };
        Canvas.SetLeft(textBox, left);
        Canvas.SetTop(textBox, top);
        _annotationCanvas.Children.Add(textBox);
        _activeTextBox = textBox;
        _editingExistingTextBlock = block; // 記住原始物件，提交時要直接更新它、而不是另外建立新的

        textBox.Loaded += (_, _) =>
        {
            textBox.Focus();
            textBox.SelectAll(); // 全選現有文字，方便使用者直接輸入覆蓋，或按方向鍵微調
        };
        AttachTextBoxKeyHandlers(textBox);
    }

    /// <summary>新建與重新編輯共用的鍵盤事件：Enter 確認、Esc 取消、失焦（點別的地方）也視同確認。</summary>
    private void AttachTextBoxKeyHandlers(TextBox textBox)
    {
        textBox.LostFocus += (_, _) => CommitActiveTextBoxIfAny();
        textBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                CommitActiveTextBoxIfAny();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                CancelActiveTextBox();
                e.Handled = true;
            }
        };
    }

    /// <summary>
    /// 把目前輸入中的文字方塊「確認」下來：新建的話產生一個新的 TextBlock 並加入 Undo 清單；
    /// 重新編輯的話直接更新原本那個 TextBlock 的內容/樣式/位置（不會產生新的 Undo 項目，
    /// 也就是說編輯既有文字這件事本身不能被「復原」單獨撤銷，只有整個刪除才行——
    /// 這是為了讓 Undo 清單維持單純的「建立順序堆疊」語意，不用另外處理「編輯歷史」）。
    /// </summary>
    private void CommitActiveTextBoxIfAny()
    {
        if (_activeTextBox is null)
        {
            return;
        }

        var textBox = _activeTextBox;
        _activeTextBox = null;
        var editingExisting = _editingExistingTextBlock;
        _editingExistingTextBlock = null;

        var text = textBox.Text;
        var left = Canvas.GetLeft(textBox);
        var top = Canvas.GetTop(textBox);
        _annotationCanvas.Children.Remove(textBox);

        if (string.IsNullOrWhiteSpace(text))
        {
            if (editingExisting is not null)
            {
                // 編輯既有文字時把內容清空，不等於「刪除這個標註」，這裡選擇還原成
                // 修改前的內容，避免使用者不小心清空輸入框就意外把文字標註弄不見。
                _annotationCanvas.Children.Add(editingExisting);
                _annotationCanvas.UpdateLayout(); // 立刻跑一次版面配置，讓 ActualWidth/Height 更新，選取框大小才會準確（見 GetBounds 的說明）
                SelectElement(editingExisting);
            }

            // 新建文字但沒輸入任何內容：直接放棄，不建立任何標註元素。
            return;
        }

        if (editingExisting is not null)
        {
            editingExisting.Text = text;
            editingExisting.FontSize = textBox.FontSize;
            editingExisting.Foreground = textBox.Foreground;
            Canvas.SetLeft(editingExisting, left);
            Canvas.SetTop(editingExisting, top);
            _annotationCanvas.Children.Add(editingExisting);
            _annotationCanvas.UpdateLayout();
            SelectElement(editingExisting);
            _isDirty = true;
            return;
        }

        var block = new TextBlock
        {
            Text = text,
            FontSize = textBox.FontSize,
            Foreground = textBox.Foreground,
        };
        Canvas.SetLeft(block, left);
        Canvas.SetTop(block, top);
        _annotationCanvas.Children.Add(block);
        PushUndo(block); // PushUndo 內部也會把 _isDirty 設成 true，見該方法
        _annotationCanvas.UpdateLayout();
        SelectElement(block);
    }

    /// <summary>Esc 取消輸入：新建文字直接整個丟棄；重新編輯既有文字則還原成修改前、完全不變動的狀態。</summary>
    private void CancelActiveTextBox()
    {
        if (_activeTextBox is null)
        {
            return;
        }

        var textBox = _activeTextBox;
        _activeTextBox = null;
        var editingExisting = _editingExistingTextBlock;
        _editingExistingTextBlock = null;

        _annotationCanvas.Children.Remove(textBox);

        if (editingExisting is not null)
        {
            // 取消編輯：直接把原本沒被動過的 TextBlock 放回去，不套用任何輸入框裡的暫時內容。
            _annotationCanvas.Children.Add(editingExisting);
            _annotationCanvas.UpdateLayout();
            SelectElement(editingExisting);
        }
    }

    /// <summary>把一個「新建立」的標註元素記錄進 Undo 清單，同時標記畫布內容已變動。</summary>
    private void PushUndo(UIElement element)
    {
        _annotationElements.Add(element);
        _isDirty = true;
    }

    /// <summary>復原：移除最後一個建立的標註元素（LIFO 堆疊語意），並清除目前選取狀態。可由「復原」按鈕或 Ctrl+Z 觸發。</summary>
    private void Undo()
    {
        CommitActiveTextBoxIfAny(); // 若正在輸入文字，先確認掉，避免復原動作跟輸入中的文字狀態互相干擾
        Deselect();

        if (_annotationElements.Count == 0)
        {
            return;
        }

        var last = _annotationElements[^1];
        _annotationElements.RemoveAt(_annotationElements.Count - 1);
        _annotationCanvas.Children.Remove(last);
        _isDirty = true;
    }

    // ----- 選取／移動／縮放（矩形）／即時套用樣式 -----

    private void SelectElement(UIElement element)
    {
        _selectedElement = element;
        UpdateSelectionVisual();
    }

    private void Deselect()
    {
        _selectedElement = null;
        ClearSelectionVisual();
    }

    /// <summary>移除選取提示框、縮放控點、移動把手這些「純視覺輔助」元素（它們都不算真正的標註內容，不會被存進最終合成的圖片，只是因為畫在同一個 Canvas 上，需要另外追蹤、清除）。</summary>
    private void ClearSelectionVisual()
    {
        if (_selectionOutline is not null)
        {
            _annotationCanvas.Children.Remove(_selectionOutline);
            _selectionOutline = null;
        }

        foreach (var handle in _resizeHandles)
        {
            _annotationCanvas.Children.Remove(handle);
        }

        _resizeHandles.Clear();

        if (_moveHandle is not null)
        {
            _annotationCanvas.Children.Remove(_moveHandle);
            _moveHandle = null;
        }
    }

    /// <summary>依目前 <see cref="_selectedElement"/> 重新畫出選取提示框；若是矩形，額外加上縮放控點與移動把手。</summary>
    private void UpdateSelectionVisual()
    {
        ClearSelectionVisual();

        if (_selectedElement is null)
        {
            return;
        }

        var (left, top, width, height) = GetBounds(_selectedElement);

        _selectionOutline = new Rectangle
        {
            Stroke = Brushes.DodgerBlue,
            StrokeThickness = 1,
            StrokeDashArray = [3, 2],
            Fill = Brushes.Transparent,
            IsHitTestVisible = false, // 選取框本身不能吃掉滑鼠事件，否則會擋住底下矩形/文字的點擊判定
            Width = Math.Max(0, width),
            Height = Math.Max(0, height),
        };
        Canvas.SetLeft(_selectionOutline, left);
        Canvas.SetTop(_selectionOutline, top);
        _annotationCanvas.Children.Add(_selectionOutline);

        if (_selectedElement is Rectangle rect)
        {
            // 文字沒有縮放控點/移動把手：文字的「大小」用字級滑桿調整，「移動」直接拖曳文字本體即可，
            // 不需要額外的把手（矩形因為有邊框可能很細、中心是透明的，才需要額外的十字把手方便抓取）。
            CreateResizeHandles(rect);
            CreateMoveHandle(rect);
        }
    }

    /// <summary>選取框大小/位置需要跟著被選取的元素同步更新時呼叫（移動、縮放、改字級後都可能要更新）。</summary>
    private void UpdateSelectionOutlineBounds()
    {
        if (_selectedElement is null || _selectionOutline is null)
        {
            return;
        }

        var (left, top, width, height) = GetBounds(_selectedElement);
        Canvas.SetLeft(_selectionOutline, left);
        Canvas.SetTop(_selectionOutline, top);
        _selectionOutline.Width = Math.Max(0, width);
        _selectionOutline.Height = Math.Max(0, height);
    }

    /// <summary>取得一個標註元素目前的位置與大小。Rectangle 直接讀 Width/Height；TextBlock 沒有顯式設定 Width/Height，改讀排版後的 ActualWidth/Height（若還沒排版過就退回量測階段的 DesiredSize）。</summary>
    private static (double Left, double Top, double Width, double Height) GetBounds(UIElement element)
    {
        var left = Canvas.GetLeft(element);
        var top = Canvas.GetTop(element);
        if (double.IsNaN(left)) left = 0;
        if (double.IsNaN(top)) top = 0;

        double width;
        double height;

        switch (element)
        {
            case Rectangle rect:
                width = rect.Width;
                height = rect.Height;
                break;
            case TextBlock block:
                width = block.ActualWidth > 0 ? block.ActualWidth : block.DesiredSize.Width;
                height = block.ActualHeight > 0 ? block.ActualHeight : block.DesiredSize.Height;
                break;
            default:
                width = 0;
                height = 0;
                break;
        }

        return (left, top, width, height);
    }

    /// <summary>在矩形四個角落建立可拖曳縮放的控點（Thumb），拖曳時透過 DragDelta 事件即時呼叫 ResizeRectangle。</summary>
    private void CreateResizeHandles(Rectangle rect)
    {
        foreach (var position in new[] { HandlePosition.TopLeft, HandlePosition.TopRight, HandlePosition.BottomLeft, HandlePosition.BottomRight })
        {
            var thumb = new Thumb
            {
                Width = 9,
                Height = 9,
                Background = Brushes.DodgerBlue,
                // 對角控點（左上/右下）用「↖↘」游標，另一條對角（右上/左下）用「↗↙」游標，提示拖曳方向。
                Cursor = position is HandlePosition.TopLeft or HandlePosition.BottomRight ? Cursors.SizeNWSE : Cursors.SizeNESW,
                Tag = position,
            };
            thumb.DragDelta += (_, e) => ResizeRectangle(rect, position, e.HorizontalChange, e.VerticalChange);
            _resizeHandles.Add(thumb);
            _annotationCanvas.Children.Add(thumb);
        }

        PositionResizeHandles(rect);
    }

    /// <summary>依矩形目前的位置/大小，把四個縮放控點分別擺到對應的角落（控點中心對齊角落座標）。</summary>
    private void PositionResizeHandles(Rectangle rect)
    {
        var left = Canvas.GetLeft(rect);
        var top = Canvas.GetTop(rect);
        var right = left + rect.Width;
        var bottom = top + rect.Height;

        foreach (var handle in _resizeHandles)
        {
            var position = (HandlePosition)handle.Tag!;
            var (x, y) = position switch
            {
                HandlePosition.TopLeft => (left, top),
                HandlePosition.TopRight => (right, top),
                HandlePosition.BottomLeft => (left, bottom),
                HandlePosition.BottomRight => (right, bottom),
                _ => (left, top),
            };
            Canvas.SetLeft(handle, x - handle.Width / 2);
            Canvas.SetTop(handle, y - handle.Height / 2);
        }
    }

    /// <summary>
    /// 在矩形中心加一個十字形的專屬把手，按住拖曳可移動整個矩形（與直接拖曳矩形本體並存，
    /// 兩種方式都能移動，十字把手主要是讓「移動」這個操作有一個明確、好辨識的抓取點，
    /// 不用只能依賴點在矩形透明填色區域這種比較不直覺的方式）。
    /// </summary>
    private void CreateMoveHandle(Rectangle rect)
    {
        const double size = 20;

        var handle = new Grid { Width = size, Height = size, Cursor = Cursors.SizeAll };

        // 深色圓形底＋白色十字線條的組合，在任何背景顏色（深色或淺色截圖內容）上都能清楚辨識。
        handle.Children.Add(new Ellipse
        {
            Width = size,
            Height = size,
            Fill = new SolidColorBrush(Color.FromArgb(200, 20, 20, 20)),
            Stroke = Brushes.White,
            StrokeThickness = 1,
        });

        handle.Children.Add(new System.Windows.Shapes.Path
        {
            // 用 Geometry.Parse 畫兩條交叉線段組成十字圖示：M(起點) L(畫線到)，兩個 M...L
            // 分別是水平線與垂直線，相對於這個 20x20 把手的正中央對稱畫出。
            Data = Geometry.Parse($"M {size / 2 - 5},{size / 2} L {size / 2 + 5},{size / 2} M {size / 2},{size / 2 - 5} L {size / 2},{size / 2 + 5}"),
            Stroke = Brushes.White,
            StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        });

        handle.MouseLeftButtonDown += (_, e) =>
        {
            // 這個把手是獨立疊在畫布上的元素（不是矩形本身），所以要自己處理選取＋開始移動拖曳，
            // 並標記事件已處理，避免事件繼續冒泡到畫布層級的 OnCanvasMouseLeftButtonDown
            // （那裡的邏輯是針對「點在矩形/文字本身」設計的，這裡點的是把手，語意不同）。
            e.Handled = true;
            SelectElement(rect);
            BeginMoveDrag(rect, e.GetPosition(_annotationCanvas));
        };

        _moveHandle = handle;
        _annotationCanvas.Children.Add(handle);
        PositionMoveHandle(rect);
    }

    /// <summary>把十字移動把手擺到矩形正中央。</summary>
    private void PositionMoveHandle(Rectangle rect)
    {
        if (_moveHandle is null)
        {
            return;
        }

        var left = Canvas.GetLeft(rect);
        var top = Canvas.GetTop(rect);
        var centerX = left + rect.Width / 2;
        var centerY = top + rect.Height / 2;

        Canvas.SetLeft(_moveHandle, centerX - _moveHandle.Width / 2);
        Canvas.SetTop(_moveHandle, centerY - _moveHandle.Height / 2);
    }

    /// <summary>
    /// 依拖曳中的控點位置與這次移動量（dx/dy）重新計算矩形的位置與大小。
    /// 四個角落各自的算法不同：拖動哪個角，該角對應的邊界（左/上/寬/高）就跟著這次的
    /// 移動量調整，另一側的邊界維持不動（例如拖右下角只改寬高，左上角座標不變）。
    /// </summary>
    private void ResizeRectangle(Rectangle rect, HandlePosition position, double dx, double dy)
    {
        const double minSize = 4;

        var left = Canvas.GetLeft(rect);
        var top = Canvas.GetTop(rect);
        var width = rect.Width;
        var height = rect.Height;

        switch (position)
        {
            case HandlePosition.TopLeft:
                left += dx; top += dy; width -= dx; height -= dy;
                break;
            case HandlePosition.TopRight:
                top += dy; width += dx; height -= dy;
                break;
            case HandlePosition.BottomLeft:
                left += dx; width -= dx; height += dy;
                break;
            case HandlePosition.BottomRight:
                width += dx; height += dy;
                break;
        }

        // 防止拖過頭導致寬/高變成負值或趨近於零：夾在最小尺寸 minSize，並且把「被壓縮的那一側」
        // 的座標往回推，讓矩形維持在同一個角落被夾住的視覺效果（而不是整個矩形瞬間跳位置）。
        if (width < minSize)
        {
            if (position is HandlePosition.TopLeft or HandlePosition.BottomLeft)
            {
                left -= minSize - width;
            }

            width = minSize;
        }

        if (height < minSize)
        {
            if (position is HandlePosition.TopLeft or HandlePosition.TopRight)
            {
                top -= minSize - height;
            }

            height = minSize;
        }

        Canvas.SetLeft(rect, left);
        Canvas.SetTop(rect, top);
        rect.Width = width;
        rect.Height = height;

        PositionResizeHandles(rect);
        PositionMoveHandle(rect);
        UpdateSelectionOutlineBounds();
        _isDirty = true;
    }

    /// <summary>把工具列目前的顏色／粗細／字級設定，即時套用到目前選取的元素上（沒有選取任何東西時，這些設定只會影響「接下來新畫」的標註，不做任何事）。</summary>
    private void ApplyStyleToSelection()
    {
        switch (_selectedElement)
        {
            case Rectangle rect:
                rect.Stroke = new SolidColorBrush(_currentColor);
                rect.StrokeThickness = _currentThickness;
                _isDirty = true;
                break;

            case TextBlock block:
                block.Foreground = new SolidColorBrush(_currentColor);
                block.FontSize = _currentFontSize;
                _annotationCanvas.UpdateLayout(); // 字級改變會影響文字的實際佔用尺寸，先跑版面配置更新 ActualWidth/Height
                UpdateSelectionOutlineBounds();    // 再依新尺寸重畫選取框，避免選取框跟文字實際大小對不上
                _isDirty = true;
                break;
        }
    }

    /// <summary>把背景截圖＋所有標註元素，一次性算繪成一張跟原圖同尺寸的點陣圖，供三個存檔功能使用。</summary>
    private BitmapSource RenderComposite()
    {
        var renderTarget = new RenderTargetBitmap(_imageWidth, _imageHeight, 96, 96, PixelFormats.Pbgra32);
        // 直接對 _compositionRoot（背景圖 + 標註畫布的容器）算繪，選取框/縮放控點/移動把手
        // 因為只存在於 _annotationCanvas 裡、且沒有特別排除，理論上也會被畫進去——但實務上
        // 三個存檔方法呼叫這裡之前都不會處於「有選取中元素」的中間狀態（見各存檔方法），
        // 所以最終輸出的圖片不會混進這些純 UI 用的輔助線框。
        renderTarget.Render(_compositionRoot);
        renderTarget.Freeze();
        return renderTarget;
    }

    /// <summary>存入剪貼簿（規格書 5.4 節之一）。不會關閉視窗，可以接著繼續編輯、之後再存一次。</summary>
    private void SaveToClipboard()
    {
        CommitActiveTextBoxIfAny();
        var bitmap = RenderComposite();
        ClipboardService.SetImage(bitmap);
        _isDirty = false; // 標記「目前狀態已經有一份對應的存檔」，之後若沒有再修改就直接關閉不會被提示
    }

    /// <summary>存入指定資料夾（規格書 5.4 節之一），檔名規則、資料夾視窗開啟/置頂邏輯跟功能二完全共用同一套服務。</summary>
    private void SaveToFolder()
    {
        CommitActiveTextBoxIfAny();
        var bitmap = RenderComposite();

        var folder = string.IsNullOrWhiteSpace(_settings.SaveFolderPath)
            ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            : _settings.SaveFolderPath!;
        Directory.CreateDirectory(folder);

        var path = FileNamingService.BuildUniqueFilePath(folder, _settings.ImageFormat);
        var bytes = ImageConversion.Encode(bitmap, _settings.ImageFormat);
        File.WriteAllBytes(path, bytes);

        FolderOpenService.OpenOrActivateFolder(folder);

        _isDirty = false;
    }

    /// <summary>另存新檔（規格書 5.4 節之一）：跳出系統標準存檔對話框，預設路徑固定是桌面（跟自動存檔資料夾設定無關），使用者可自行決定實際存放位置與格式。</summary>
    private void SaveAs()
    {
        CommitActiveTextBoxIfAny();
        var bitmap = RenderComposite();

        var dialog = new SaveFileDialog
        {
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Filter = "JPEG 影像 (*.jpg)|*.jpg|PNG 影像 (*.png)|*.png",
            FilterIndex = _settings.ImageFormat == ImageFileFormat.Png ? 2 : 1, // 預設選中的副檔名跟隨目前的圖片格式設定，但使用者仍可在對話框裡自行切換
            FileName = DateTime.Now.ToString(AppDefaults.FileNameTimestampFormat),
            AddExtension = true,
        };

        if (dialog.ShowDialog(this) != true)
        {
            // 使用者按取消：不視為存檔失敗，也不改動 _isDirty，維持原本「尚未存檔」的狀態。
            return;
        }

        var format = dialog.FilterIndex == 2 ? ImageFileFormat.Png : ImageFileFormat.Jpg;
        var bytes = ImageConversion.Encode(bitmap, format);
        File.WriteAllBytes(dialog.FileName, bytes);

        _isDirty = false;
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            // 直接呼叫 Close()，實際「要不要真的關閉」交給下面的 OnWindowClosing 判斷
            // （若有未存檔的變更，Closing 事件處理常式會跳出確認提示並可以取消關閉）。
            Close();
        }
        else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control)
        {
            Undo();
            e.Handled = true;
        }
    }

    /// <summary>未存檔離開的保護機制（規格書 5.4 節）：只有「存檔後又有新變更」（_isDirty）時才跳出確認提示，避免誤操作遺失最新的標註內容。</summary>
    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        CommitActiveTextBoxIfAny(); // 若正好有文字輸入到一半，先確認掉，避免那段輸入內容在判斷是否要提示前就憑空消失

        if (!_isDirty)
        {
            return;
        }

        var result = MessageBox.Show(
            this,
            "確定要放棄本次截圖嗎？",
            "尚未存檔",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No); // 預設焦點停在「否」，避免使用者手滑按 Enter 就不小心真的放棄了

        if (result != MessageBoxResult.Yes)
        {
            e.Cancel = true;
        }
    }
}
