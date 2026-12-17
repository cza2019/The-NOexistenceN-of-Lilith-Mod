# v0.3.5 · 适配 2026-12-17 游戏更新

> **v0.3.5 仅适用于 Mono 版游戏。** 先检查游戏目录中有 `Lilith_Data/Managed/Assembly-CSharp.dll`。从 v0.3.4 或更早版本升级时，退出游戏，将旧版 `BepInEx`、随旧包安装的 `dotnet`、`winhttp.dll`、`doorstop_config.ini` 和 `.doorstop_version` 移到游戏目录外备份，再解压完整新包。其他插件需确认兼容 Mono 后再恢复。保留 `%APPDATA%\LilithAI` 和游戏存档。

- 修复 Steam Build 27442800 切换到 Mono 后旧加载器导致的启动闪退。
- 适配分层窗口、托盘、对话和音乐接口。跨屏增强异常时自动停用，避免重复写日志。
- 如果日志出现 String conversion error，请用 Steam 将游戏移到纯英文路径后重试。

> **v0.3.5 requires the Mono build.** Check for `Lilith_Data/Managed/Assembly-CSharp.dll`. When upgrading from v0.3.4 or earlier, quit the game and move the old `BepInEx`, bundled `dotnet`, `winhttp.dll`, `doorstop_config.ini` and `.doorstop_version` outside the game folder as a backup before extracting the full ZIP. Restore only Mono-compatible plugins. Keep `%APPDATA%\LilithAI` and game saves.

> **v0.3.5 は Mono 版専用です。** `Lilith_Data/Managed/Assembly-CSharp.dll` があることを確認してください。v0.3.4 以前からの更新時はゲームを終了し、旧版の `BepInEx`、同梱の `dotnet`、`winhttp.dll`、`doorstop_config.ini`、`.doorstop_version` をゲームフォルダーの外に退避してから、新しい ZIP をすべて展開します。他のプラグインは Mono 対応版だけを戻してください。`%APPDATA%\LilithAI` とセーブデータは残してください。

> **v0.3.5 僅適用於 Mono 版遊戲。** 先確認有 `Lilith_Data/Managed/Assembly-CSharp.dll`。從 v0.3.4 或更早版本升級時，請結束遊戲，將舊版 `BepInEx`、舊包附帶的 `dotnet`、`winhttp.dll`、`doorstop_config.ini` 和 `.doorstop_version` 移到遊戲目錄外備份，再解壓完整新包。其他外掛請確認相容 Mono 後再還原。保留 `%APPDATA%\LilithAI` 及遊戲存檔。
