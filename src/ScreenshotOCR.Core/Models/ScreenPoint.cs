namespace ScreenshotOCR.Core.Models;

/// <summary>
/// 「虛擬螢幕座標系統」下的一個座標點，單位是實體像素（device pixel，不是 WPF 的 DIP）。
/// 虛擬螢幕座標系統是 Windows 把所有螢幕拼在一起後的整體座標系：主螢幕左上角是 (0,0)，
/// 副螢幕若排在主螢幕左邊或上邊，座標可以是負值。整個專案的擷取範圍、螢幕選取都用這一種座標，
/// 好處是不管幾台螢幕、DPI 各自不同，同一個座標點永遠對應到畫面上同一個實體像素，符合
/// 規格書要求的「所見即所得」。
/// </summary>
public readonly record struct ScreenPoint(int X, int Y);
