# 留白 · 磁盘清理

**中文** | [English](README.en.md)

> 给磁盘留一点空白。一个安全、可撤销的 Windows 磁盘清理工具。

[![Windows](https://img.shields.io/badge/Windows-10%20%2F%2011-4F46E5)](https://github.com/wxxx31/liubai-disk-cleaner)
[![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4)](https://dotnet.microsoft.com/download/dotnet-framework)
[![License](https://img.shields.io/badge/License-MIT-22C55E)](LICENSE)

<img src="docs/demo.gif" width="880" alt="留白演示：安全推荐 → 核对 → 移入回收站 → 撤销">

> 演示使用合成数据，不是真实文件；路径为 `C:\Demo\...`。

## 这是什么

留白是一个用 C# / WinForms 编写的 Windows 磁盘清理工具。它把微信附件、下载文件、临时文件和浏览器缓存按用途整理出来，让你先看清楚，再决定是否移入回收站。

它不是“一键永久删除”工具：

- 所有清理都只移入 Windows 回收站；
- 移入前会核对路径、大小、修改时间和分类；
- 清理完成后可以立即尝试撤销；
- 不会自动删除任何文件，重复文件分析也只读、不自动勾选。

## 功能

- **按用途查看**：微信图片、微信视频、微信表情、微信文件、安装包、下载大文件、临时文件、浏览器缓存、聊天文件、下载内容、截图/录屏、大文件 Top 20、重复文件、回收站、清理计划。
- **先扫描、再筛选**：扫描至少 1 天前的候选；默认只显示 90 天以上，切换“最近 30 天 / 最近 90 天 / 全部”只改变列表，不需要重新扫描。
- **文件预览**：图片、PDF 第一页、Word 第一页（优先文档缩略图，必要时调用本机 Word/WPS 导出，失败会安全降级）。
- **安全推荐**：只勾选 90 天以上的“临时文件”和“浏览器缓存”，仍需人工确认。
- **清理完成 / 撤销**：移入回收站后显示完成窗口；撤销会尝试从回收站还原本次文件，不覆盖同名文件。
- **计划提醒**：可设置每 N 天提醒；留白运行期间通过托盘气泡提醒，不会自动删除。
- **托盘与开机启动**：可关闭窗口时留在托盘，可选开机安静启动到托盘。
- **重复文件**：先按大小分组，再计算完整 SHA-256；只读分析，不自动勾选。
- **回收站概览**：查看回收站占用和上次清理结果，可打开回收站。
- **磁盘选择**：默认扫描本地固定磁盘，也可以只选择需要的盘符。

## 安全边界

留白会跳过：

- 符号链接、目录联接；
- 隐藏/系统文件；
- 云占位文件（OneDrive 等）；
- 其他用户目录；
- 已安装软件的根目录；
- Windows 回收站本身。

扫描和预览在本地完成，不上传文件、不联网。设置保存在 `%LOCALAPPDATA%\DiskCleaner\settings.ini`。

撤销不是“恢复保证”：

- 只对刚刚移入、仍在回收站中的文件有效；
- 回收站已清空、文件被其他程序删除、原目录不可写时会失败；
- 不会覆盖目标位置已有的同名文件；
- 失败项会保留列表，方便手动处理。

## 下载与运行

前往 [Releases](https://github.com/wxxx31/liubai-disk-cleaner/releases/latest) 下载 `liubai-1.1.exe`。

- Windows 10 / 11
- 免安装，双击运行
- 不需要管理员权限
- 程序需要 .NET Framework 4.8（Windows 10 1903+ / Windows 11 通常已自带）

命令行启动到托盘：

```powershell
.\liubai-1.1.exe --tray
```

## 从源码构建

需要 Windows 和 .NET Framework 4.8（使用系统自带的 `csc.exe`，不需要 Visual Studio）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1 -OutputPath .\liubai-1.1.exe
```

`Build.ps1` 会自动收集当前目录的 `*.cs`，调用：

```text
%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
```

编译参数包含 `/warnaserror`、UTF-8 代码页、`/target:winexe`、`/platform:anycpu` 和 `/optimize+`。

## 源码结构

| 文件 | 作用 |
| --- | --- |
| `Program.cs` | 入口、版本、`--tray` 参数 |
| `MainWindow.cs` | 主窗口、首页功能区、文件列表、清理/撤销/托盘 |
| `FileScanner.cs` | 扫描、分类、筛选候选 |
| `ExtraRules.cs` | 浏览器缓存、QQ/钉钉/企业微信、截图目录规则 |
| `WeChatRules.cs` | 微信附件分类 |
| `MediaPreview.cs` | 图片预览 |
| `DocumentPreview.cs` | PDF / Word 第一页预览 |
| `DuplicateAnalyzer.cs` | 重复文件 SHA-256 分析 |
| `RecycleBin.cs` | 移入回收站 |
| `RecycleBinRestore.cs` | 从回收站撤销/还原 |
| `RecycleBinStats.cs` | 回收站占用统计 |
| `CleanupDoneWindow.cs` | 清理完成与撤销窗口 |
| `StartupRegistration.cs` | 开机启动注册表项 |
| `AppSettings.cs` | 设置持久化 |
| `AppInventory.cs` | 已安装软件与受保护目录 |
| `Build.ps1` | 单文件构建脚本 |

## 已知限制

- Word 预览依赖本机已安装的 Word 或 WPS；没有 Office/WPS、文档加密或 Office 正在运行时，会降级为缩略图/文件名信息。
- 浏览器缓存只扫描 Chrome、Edge、Firefox 的缓存目录，不扫描 Cookie、书签、历史记录。
- 聊天文件覆盖常见 QQ、钉钉、企业微信接收目录；不同版本目录布局可能不同。
- “大文件 Top 20”基于当前扫描候选，不是全盘文件索引。
- 计划提醒只在留白运行时生效，不会创建 Windows 计划任务。
- 重复文件分析读取完整文件内容，文件很多时需要时间。

## 隐私

留白不包含遥测、广告或联网上传逻辑。所有文件路径、缩略图和哈希都在本机处理。发布截图中的路径为演示数据。

## 贡献

欢迎提交 Issue 或 Pull Request。涉及删除/回收站逻辑的改动，请同时说明：

- 如何避免误删；
- 如何处理链接、隐藏/系统文件、云占位和跨用户目录；
- 如何验证撤销失败时的回退行为。

## 支持

如果它对你有帮助，欢迎点一个 Star，或转给正在被微信文件、下载目录和临时文件占满磁盘的朋友。

## License

[MIT](LICENSE) © 2026 wxxx31
