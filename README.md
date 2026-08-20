# ScreenshotOCR

Windows 桌面螢幕截圖／OCR 文字辨識工具。常駐系統匣，透過可自訂的全域快捷鍵觸發四種截圖相關功能，
核心設計原則是**所見即所得**：不論單螢幕、多螢幕、不同 DPI 縮放比例，或透過 RDP 遠端桌面連線操作，
選取的範圍必須與最終產出的截圖內容完全一致。

## 功能總覽

| 功能 | 預設快捷鍵 | 動作摘要 | 快捷鍵可自訂 |
|---|---|---|---|
| 功能一 | `Alt+F1` | 矩形截圖 → 存入剪貼簿 | 是 |
| 功能二 | `Alt+F2` | 矩形截圖 → 自動存檔到指定資料夾 | 是 |
| 功能三 | `Alt+F3` | 矩形截圖 → OCR 辨識文字 → 存入剪貼簿 | 是 |
| 功能四 | `Alt+F5` | 矩形截圖 → 標註（畫筆／矩形／文字）→ 存檔 | 是 |

`Alt+F4` 刻意保留給 Windows 系統「關閉視窗」用途，不指派、也無法透過設定視窗指派給任何功能。

其他行為：

- 選取範圍可跨螢幕拖曳；選取中按 `Esc` 可取消本次截圖。
- 功能二／功能四的自動存檔檔名固定為 `yyyymmdd_hhmmss.副檔名`，同一秒內重複才加流水號（`_2`、`_3`…）。
- 功能二／功能四存檔後會自動開啟該資料夾視窗並置頂；若該資料夾視窗已開啟，只會置頂既有視窗，不重複開啟。
- 功能四的矩形／文字標註在畫完後仍可再次選取：矩形可拖角縮放、拖十字把手或本體移動；文字可雙擊重新編輯內容；
  選取中可即時透過工具列調整顏色／粗細／字級。`Ctrl+Z` 可觸發復原。
- 功能四的三個存檔按鈕（存入剪貼簿／存入指定資料夾／另存新檔）都不會關閉視窗，可連續編輯、連續存檔；
  只有在「存檔後又有新的修改」還沒存下來的狀態下按 `Esc` 或關閉視窗，才會跳出放棄確認提示。
- 系統匣右鍵選單：「顯示視窗」（開啟設定視窗）、「退出程式」。左鍵點擊圖示無定義行為。
- 單一實例限制：重複啟動時第二個實例會直接結束，不做任何提示。
- 所有操作成功後一律靜默完成，不彈出成功提示。

## 主功能視窗（右鍵系統匣圖示「顯示視窗」開啟）

僅包含以下項目（不含截圖歷史或 OCR 結果紀錄）：

- 四個功能各自的快捷鍵設定（點擊欄位後直接按下想要的組合鍵即可，需含至少一個修飾鍵）
- 自動存檔資料夾路徑（未設定過時預設為使用者桌面）
- 檔案格式設定（JPG／PNG，預設 JPG）
- 退出程式按鈕

所有設定變更即時靜默存檔，沒有另外的「儲存」按鈕。

## 專案架構

```
ScreenshotOCR.slnx
├── src/
│   ├── ScreenshotOCR.Core/       領域模型、抽象介面、設定值、常數（不相依任何 Windows/UI 套件）
│   ├── ScreenshotOCR.Capture/    以 Windows.Graphics.Capture 實作的螢幕擷取（多螢幕／多 DPI／RDP）
│   ├── ScreenshotOCR.Ocr/        以 Windows.Media.Ocr 實作的 OCR 文字辨識
│   └── ScreenshotOCR.App/        WPF 主程式：系統匣、全域快捷鍵、選取畫面、標註視窗、設定視窗
```

架構採分層設計：`Core` 只定義合約與資料模型；`Capture`／`Ocr` 各自提供 `Core` 定義介面
（`IScreenCaptureService`／`IOcrEngine`）的具體實作；`App` 是唯一組裝所有實作、串接 UI 與
使用者互動的地方。若未來要替換 OCR 引擎（例如串接雲端 AI 服務），只需要在 `Ocr` 專案新增另一個
`IOcrEngine` 實作，`App` 層呼叫端完全不需要修改。

## 技術重點

- **螢幕擷取**：`Windows.Graphics.Capture` API，逐一擷取選取範圍橫跨的每台實體螢幕，依虛擬螢幕座標
  裁切、合成為單一影像，確保多螢幕／多 DPI／RDP 環境下所見即所得。D3D11 裝置與材質操作透過
  [Vortice.Direct3D11](https://github.com/amerkoleci/Vortice.Windows)／
  [Vortice.DXGI](https://github.com/amerkoleci/Vortice.Windows)（MIT 授權）處理。
- **OCR 文字辨識**：`Windows.Media.Ocr`，優先選用繁體／簡體中文語言套件（可連帶辨識中文段落內夾雜的英數字）。
- **全域快捷鍵**：Win32 `RegisterHotKey`，搭配一個不顯示的訊息專用視窗接收 `WM_HOTKEY`。
- **DPI 精準定位**：App 為 Per-Monitor V2 DPI-aware（見 `app.manifest`），選取遮罩視窗以 Win32
  `SetWindowPos` 用實體像素精確定位，避開 WPF DIP 座標換算在多 DPI 下容易失準的問題。
- **系統匣圖示**：[Hardcodet.NotifyIcon.Wpf](https://github.com/HavenDV/H.NotifyIcon)（MIT 授權）。
- **單一實例**：具名 Mutex。
- **設定儲存**：JSON，存放於程式執行目錄下（`settings.json`），不使用 `%AppData%` 等系統路徑。

## 執行環境需求

- 開發：.NET 8 SDK
- 執行：Windows 10（2004 版 / 組建 19041 以上）或 Windows 11，需要 x64
- 功能三（OCR）需要作業系統已安裝對應語言的「光學字元辨識」選用功能
  （設定 → 時間與語言 → 語言與地區 → 為中文或英文語言安裝該選用功能）
- 一般執行需要已安裝 .NET 8 Desktop Runtime（見下方發布方式的說明）

## 建置與執行

```bash
dotnet build ScreenshotOCR.slnx

dotnet run --project src/ScreenshotOCR.App/ScreenshotOCR.App.csproj
```

## 發布成單一 exe

專案已設定 `PublishSingleFile`，預設為「框架相依」（framework-dependent）單檔發布，執行目標機器
需要已安裝 .NET 8 Desktop Runtime：

```bash
dotnet publish src/ScreenshotOCR.App/ScreenshotOCR.App.csproj -c Release -r win-x64
```

若要發布成完全獨立、不需要目標機器另外安裝 .NET 執行環境的「自帶執行環境」單檔（檔案會大上不少）：

```bash
dotnet publish src/ScreenshotOCR.App/ScreenshotOCR.App.csproj -c Release -r win-x64 --self-contained true
```

發布輸出的 `ScreenshotOCR.exe` 可直接執行，不需要安裝流程；程式不會自動加入開機啟動，
若需要開機自動執行請自行將捷徑放入啟動資料夾。

## 設定檔

執行目錄下的 `settings.json`（首次執行由程式自動建立，欄位皆有預設值）：

| 欄位 | 說明 |
|---|---|
| `CopyToClipboardHotkey` 等四個 `*Hotkey` | 各功能的快捷鍵（修飾鍵 + Virtual-Key Code） |
| `SaveFolderPath` | 自動存檔資料夾，`null` 代表尚未設定，執行時以桌面路徑代入 |
| `ImageFormat` | `Jpg` 或 `Png` |

## 已知限制

- Windows.Graphics.Capture 需要 Windows 10 2004（組建 19041）以上才支援依螢幕擷取；更早版本的
  Windows 10 無法執行本程式的核心擷取功能。
- 部分較新版本 Windows 擷取當下可能會短暫出現系統邊框提示（`IsBorderRequired` 需要更新的 Windows
  版本支援，程式已嘗試關閉，舊版 Windows 會忽略此設定）。
- 透過 RDP 遠端桌面連線的擷取準確性已依 Windows.Graphics.Capture 的設計原則實作，但尚未在實際
  RDP 連線環境下完整測試，建議實際部署前自行驗證。
- 快捷鍵與其他軟體衝突時不偵測、不提示，需自行避開（規格書明確排除此需求）。

## 明確排除範圍

- 截圖歷史紀錄、OCR 結果紀錄功能
- 程式開機自動啟動機制
- 快捷鍵衝突偵測與提示
- 多台電腦間的設定同步
- 雲端 OCR／AI 服務的實際串接（僅保留 `IOcrEngine` 介面供未來擴充，本階段不實作）
- 安裝程式（Installer）；僅提供免安裝單一 exe
