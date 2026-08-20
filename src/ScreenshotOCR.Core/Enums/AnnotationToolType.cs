namespace ScreenshotOCR.Core.Enums;

/// <summary>
/// 功能四（標註截圖）提供的三種繪圖工具（規格書 5.4 節）。
/// 由 AnnotationWindow 的工具列按鈕切換，決定滑鼠在畫布上拖曳/點擊時要建立哪一種標註元素。
/// </summary>
public enum AnnotationToolType
{
    /// <summary>畫筆：滑鼠拖曳軌跡畫成一條自由線條（WPF Polyline）。</summary>
    Pen,

    /// <summary>矩形圈選：滑鼠拖曳畫出矩形外框（WPF Rectangle，Fill 透明只畫邊框）。</summary>
    Rectangle,

    /// <summary>文字輸入：點擊畫布後彈出一個可輸入的文字方塊，確認後轉成固定的文字標註。</summary>
    Text,
}
