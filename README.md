<p align="center">
  <img src="docs/readme-hero.svg" alt="Codex Opening：Windows 开屏与聊天区壁纸" width="100%">
</p>

<p align="center"><strong>给 Codex 一段开场，也给工作台换个背景。</strong></p>
<p align="center">Windows x64 · Microsoft Store 版 Codex · 单文件 EXE</p>
<p align="center">
  <strong><a href="https://github.com/z-linn/codex-opening/releases/latest/download/CodexOpening-Lite.exe">下载轻量版（推荐）</a></strong> ·
  <a href="https://github.com/z-linn/codex-opening/releases/latest/download/CodexOpening.exe">下载内置素材版</a> ·
  <a href="https://github.com/z-linn/codex-opening/releases">发布记录</a>
</p>
<p align="center">
  <a href="#选择版本">选择版本</a> ·
  <a href="#快速上手">快速上手</a> ·
  <a href="#素材与兼容">素材与兼容</a> ·
  <a href="#构建与发布">构建与发布</a>
</p>

## 选择版本

**推荐先用轻量版。** 约 0.57 MiB，开屏、聊天区壁纸和素材导入功能都在。想直接体验内置的龙娘开屏、视频和壁纸，再下载素材版。

| | 轻量版（推荐） | 内置素材版（不建议使用,系个人本地模型测试生成） |
| :--- | :--- | :--- |
| **文件** | `CodexOpening-Lite.exe` | `CodexOpening.exe` |
| **默认开屏** | 光环与扫描效果，无角色图片 | 龙娘档案开屏，可切换为内置视频 |
| **默认壁纸** | 保持 Codex 原生背景 | 龙娘 |
| **本版文件大小** | 约 0.57 MiB | 约 56.6 MiB |

两个版本共用设置、导入素材和快捷方式。切换时先关闭开屏设置，再打开同一发布中的另一个 EXE。素材版的内置视频选择在轻量版会暂时回退为档案开屏。

## 快速上手

1. **打开 EXE。** 在「开屏」选好内容，点「预览动画」。播放时按 `Esc` 可跳过。
2. **继续用官方图标。** 开启「自动播放开屏」并保存。「启动与维护」可设置登录 Windows 后运行后台监听。
3. **给聊天区换壁纸。** 在「壁纸」选素材并保存，完全退出已打开的普通 Codex，再点「增强启动 Codex」。

| 启动入口 | 适合 |
| :--- | :--- |
| **原生入口** | 保留官方 Codex 启动习惯。开屏跟随实际窗口；若检测到时机已过，会直接略过。 |
| **增强入口** | 想同时使用开屏、聊天区壁纸和玻璃效果。冷启动时在开屏期间加载 Codex，随后交接到工作台。 |

想让增强入口留在桌面或任务栏，可创建独立快捷方式，也可在「启动与维护」绑定已有快捷方式。绑定会先备份，保留原名称和图标，支持一键还原。

<details>
<summary>视频跳过、窗口和重播</summary>

- 「视频自动跳过」按实际播放秒数倒计时；填 `0` 播到结束，Codex 提前就绪时会提示可以进入。
- 增强开屏沿用 Codex 上次的窗口大小、位置和最大化状态，交接时与实际主窗口对齐。
- Codex 已打开时，增强入口会切回当前会话；也可开启「增强入口重播开屏」，在最小化或托盘状态时重播。

</details>

## 素材与兼容

| 素材 | 可用方式 |
| :--- | :--- |
| **PNG、JPG** | 聊天区壁纸，支持缩略图和恢复默认。 |
| **MP4、WebM** | 直接导入，可作开屏或动态壁纸，也可同时使用。 |
| **MKV、MOV、AVI** | 由本机 FFmpeg 优先无损换容器，必要时转为 MP4；EXE 不附带 FFmpeg。 |
| **Wallpaper Engine** | 浏览已下载的视频壁纸，或用创意工坊链接、ID 查找并打开 Steam 订阅。暂不支持场景与网页壁纸。 |

动态壁纸静音循环。透明度、玻璃效果、正文淡底、底部输入区和左侧栏覆盖可单独调节。壁纸默认只覆盖聊天区。

<details>
<summary>更新与排查</summary>

- 「关于」会显示版本类型。「检查更新」只查正式发布、下载同类型的 EXE，并校验 SHA-256。无需登录 GitHub，也可从发布页手动下载。
- 增强入口通过回环调试接口应用聊天背景，接口随 Codex 完全退出关闭。官方更新后若壁纸失效，可完全退出再增强启动。
- 设置、导入素材和快捷方式备份在 `%LOCALAPPDATA%\OpenAI\CodexOpening`；日志可从「启动与维护」打开。

</details>

## 构建与发布

需要 Windows PowerShell 5.1 和 .NET Framework 4.8。构建使用固定版本的 WebView2 SDK，运行时依赖系统的 WebView2 Runtime。

```powershell
# 同时构建两个 EXE，输出到 dist
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\build-package.ps1

# 只构建轻量版，不需要内置图片或视频
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\build-package.ps1 -Edition Lite
```

脚本会验证每个 EXE 的内嵌文件。开发回归用 Node.js 22+ 执行 `npm ci` 和 `npm test`；[浏览器回归](package.json) 使用 Microsoft Edge。

发布时同步更新 `package.json` 和 `package-lock.json`，用同一次构建的两个 EXE 创建对应版本的正式 Release。保留表里的附件名，应用才能为各版本找到正确的更新。

## 许可

程序源码采用 [MPL 2.0](LICENSE)，内置素材和第三方组件不在此授权范围内。Codex Opening 是非官方工具，与 OpenAI 无隶属关系。随包许可见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
