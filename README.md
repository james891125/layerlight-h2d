# 層光 LayerLight · H2D 桌面監看

Windows 桌面小工具，透過區域網路顯示 **Bambu Lab H2D** 的列印狀態、進度、層數及雙噴嘴資訊。畫面上的花瓶高度跟著機器回報的層數變化；噴頭動作是示意，不是即時 G-code 路徑。本工具非 Bambu Lab 官方軟體。

## 快速開始

1. 從 GitHub 的 **Code → Download ZIP** 下載並解壓縮。ZIP 裡是原始碼，不含已編譯的 EXE。
2. 使用 64 位元 Windows、.NET Framework 4.8、PowerShell 7 和從官方安裝的 Bambu Studio。開啟 PowerShell 7，進到解壓縮的專案根目錄並執行：

   ```powershell
   ./build.ps1
   ```

3. 開啟 `Windows_v1.2/LayerLight-H2D.exe`。可先看展示模式；要接實機時，確保電腦與 H2D 在同一個能互通的區域網路。
4. 點 **「連接 H2D」**，填入列印機的 **IP 位址**與**區網存取碼**，再按連線。首次配對不用手動輸入序號。

### H2D 的 IP 和存取碼在哪裡？

在 **H2D 機身觸控螢幕 → 設定 → 僅區域網路（LAN Only / LAN Only Mode）**。同一頁可找到 **IP 位址**與 **存取碼（Access Code）**；不同韌體或顯示語言的名稱與版面可能略有不同。若該頁未顯示 IP，可到機身的 Wi-Fi／網路設定查看目前連線的 IP。存取碼不是 Wi-Fi 密碼，也不是 Bambu 帳號密碼。[Bambu Lab H2D 官方手冊](https://csm.bblcdn.com/hub/4668d0ca43994ff3bff4b37f1a65c2e7.pdf#page=99)

無法連線時，先核對機身目前的 IP、存取碼，以及電腦是否連到訪客網路或其他隔離網段。若更換列印機，請在連線設定選 **「重新配對」**。請勿把印表機的連線服務暴露到網際網路。

## 其他機型想試用？

這版的介面與動畫是為 **H2D 雙噴嘴**設計；其他型號沒有驗證，連上也不代表畫面或資料正確。可以讓 AI 在你自己的副本調整，以下提示詞可直接使用：

> 請將層光適配 Bambu Lab［填入機型］，先確認該機型及韌體的 LAN 連線方式與可用狀態欄位。檢查 src/Telemetry.cs 的欄位解析、src/Widget.cs 的狀態顯示及 src/PrinterScene.cs 的機身與噴嘴動畫。單噴嘴型只顯示一組；缺資料就顯示未知，不要猜。若需要修改 src/PrinterLink.cs，保留 TLS 憑證驗證與配對核對，不要降低安全性。測試使用假的設備資料；請勿向我索取、寫入或公布真實 IP、序號或存取碼，實機資訊由我自行填入本機介面。

## 建置檢查與隱私

- 建置使用 Bambu Studio 標準安裝路徑下的公開印表機 CA 檔，並比對 SHA-256；這個儲存庫不附該憑證。若雜湊不符，請先確認官方來源與版本，不要跳過檢查。
- 如需跑本機檢查，安裝 Python 和 `cryptography` 後執行 `./build.ps1 -Check`；測試 broker 使用本機回送連線。
- 小工具透過 TLS 1.2 讀取狀態。首次配對驗證 Bambu 憑證鏈，後續核對已配對序號；離線驗證不查詢憑證撤銷狀態。
- 「記住存取碼」預設不勾選。啟用後，以 Windows DPAPI 保護存取碼；IP 與序號以明文存於本機 `%LOCALAPPDATA%\Mimilu\LayerLight\settings.json`。不要公開這份設定，也別把連線設定畫面或實機日誌貼到 Issue。
- 目前未指定開源授權。
