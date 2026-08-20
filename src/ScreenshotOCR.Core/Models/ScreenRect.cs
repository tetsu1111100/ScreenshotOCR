namespace ScreenshotOCR.Core.Models;

/// <summary>
/// 「虛擬螢幕座標系統」下的矩形範圍，單位是實體像素（見 <see cref="ScreenPoint"/> 的說明）。
/// 這是整個截圖流程中最核心的資料型別：使用者在 <c>SelectionOverlayWindow</c> 拖曳選取的範圍、
/// 傳給 <c>IScreenCaptureService.CaptureRegionAsync</c> 要擷取的範圍，用的都是同一個型別，
/// 確保「選了什麼範圍」跟「擷取到什麼範圍」永遠是同一組座標，不會因為中間轉來轉去而跑版。
/// </summary>
public readonly record struct ScreenRect(int X, int Y, int Width, int Height)
{
    /// <summary>左邊界（等於 X）。</summary>
    public int Left => X;

    /// <summary>上邊界（等於 Y）。</summary>
    public int Top => Y;

    /// <summary>右邊界（X + Width，不含這個座標本身，即半開區間）。</summary>
    public int Right => X + Width;

    /// <summary>下邊界（Y + Height，不含這個座標本身，即半開區間）。</summary>
    public int Bottom => Y + Height;

    /// <summary>寬或高小於等於 0，代表這是一個沒有實際範圍的矩形（例如使用者只是單click沒有拖曳）。</summary>
    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>
    /// 用滑鼠拖曳的起點與目前點，算出對應的矩形（不管使用者是往哪個方向拖，都會得到左上到右下的正規矩形）。
    /// 選取畫面（SelectionOverlayWindow／ScreenSelectionService）就是靠這個方法即時算出目前的選取範圍。
    /// </summary>
    public static ScreenRect FromPoints(ScreenPoint a, ScreenPoint b)
    {
        var x = Math.Min(a.X, b.X);
        var y = Math.Min(a.Y, b.Y);
        var width = Math.Abs(a.X - b.X);
        var height = Math.Abs(a.Y - b.Y);
        return new ScreenRect(x, y, width, height);
    }

    /// <summary>兩個矩形是否有任何重疊部分。用來判斷選取範圍到底橫跨了哪幾台螢幕。</summary>
    public bool IntersectsWith(ScreenRect other) =>
        Left < other.Right && Right > other.Left &&
        Top < other.Bottom && Bottom > other.Top;

    /// <summary>
    /// 算出兩個矩形重疊的部分。多螢幕擷取時，這個方法用來算出「選取範圍」在「某一台螢幕」裡
    /// 實際佔到的那一小塊區域，再把該螢幕擷取到的畫面裁切出這一塊，貼進最終合成的輸出圖片。
    /// 如果兩者根本沒有重疊，回傳的矩形 Width/Height 會被夾在 0（不會是負數）。
    /// </summary>
    public ScreenRect IntersectWith(ScreenRect other)
    {
        var x = Math.Max(Left, other.Left);
        var y = Math.Max(Top, other.Top);
        var right = Math.Min(Right, other.Right);
        var bottom = Math.Min(Bottom, other.Bottom);
        return new ScreenRect(x, y, Math.Max(0, right - x), Math.Max(0, bottom - y));
    }
}
