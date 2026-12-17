# 第三方组件声明

Windows 发布包捆绑以下运行组件，玩家无需另行安装。各组件仍受其原许可证约束，
不属于本项目根目录 MIT 许可证的重新授权范围。

## BepInEx 5 Mono

- BepInEx 5.4.23.6 Windows x64 加载插件，随包附带 `BepInEx-LICENSE.txt`。
- 来源为 [BepInEx 官方发布页](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6)。

## Mono 与 Json.NET

- `BepInEx/mono` 中的 Windows Mono 基础类库来自 Unity 2021.3.45f1 的 `unityjit-win32`，用于补齐游戏裁剪掉的 .NET 接口。随包附带 `Mono-LICENSE.txt`。
- Newtonsoft.Json 13.0.3 用于读写配置和本地通信，随包附带 `Newtonsoft.Json-LICENSE.md`。

## Node.js

- 用途：运行本地 Lilith Companion 服务。
- 版本：Windows 发布时固定为 Node.js 24 LTS。
- 许可证：Node.js 许可证及其第三方组件条款。
- 发布包附带：`BepInEx/plugins/companion/node-LICENSE.txt`。

## Microsoft .NET Runtime 与 Windows SDK 组件

- 用途：自包含的 Windows 媒体会话桥接与 grounding viewer。
- 许可证：对应 Microsoft .NET、Windows SDK 及第三方组件许可。
- 发布包附带：`DotNet-LICENSE.txt` 与 `DotNet-ThirdPartyNotices.txt`。

## Microsoft Edge WebView2 SDK

- 用途：在独立窗口显示 Gemini Google Search 的 grounded 输出、来源与 Search Suggestions。
- SDK 版本：`Microsoft.Web.WebView2 1.0.4078.44`。
- 运行时：使用玩家系统中的 WebView2 Evergreen Runtime；发布包不携带完整浏览器内核。
- 发布包附带：`BepInEx/plugins/grounding-viewer/WebView2-LICENSE.txt` 与 `WebView2-NOTICE.txt`。

本项目不修改上述组件的许可证。若发布包内随附的完整许可证文本与本摘要存在
差异，以随附文本及组件上游项目的许可证为准。
