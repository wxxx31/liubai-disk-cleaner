# 留白 · 发布文案包

> 仓库：https://github.com/wxxx31/liubai-disk-cleaner
> 下载：https://github.com/wxxx31/liubai-disk-cleaner/releases/latest
> 演示：`docs/demo.gif`

发布前请确认：这是 Windows 10/11 工具；exe 未代码签名；演示截图为合成数据。每个社区只发一次，先读版规，不刷屏。

## 一句话

**留白：一个只把文件移入回收站、清完还能撤销的 Windows 磁盘清理工具。**

备选：

- 微信文件、下载、缓存按用途整理，先看清再清理。
- 不是“一键永久删除”，而是“安全推荐 + 回收站 + 撤销”。

## 小众软件 / 少数派 投稿

**标题**：留白：给 Windows 磁盘留一点空白，安全推荐 + 回收站撤销

**正文**：

Windows 上的清理工具很多，但大多数要么只给一个“一键清理”按钮，要么清完就找不到文件了。留白是我做的一个小工具，重点不是“删得快”，而是“删之前看清楚，删之后还能找回”。

它会按用途整理微信图片/视频/文件、安装包、下载大文件、临时文件、浏览器缓存、聊天文件、截图录屏、大文件、重复文件和回收站。默认只显示 90 天以上的候选；切换最近 30 天/90 天/全部只改变列表，不需要重新扫描。

几个我比较在意的点：

- 所有清理只移入 Windows 回收站，不永久删除；
- 移入前核对路径、大小、修改时间和分类；
- “安全推荐”只勾选 90 天以上的临时文件和浏览器缓存，仍然需要人工确认；
- 清理完成会显示完成窗口，可以立即尝试撤销；
- 重复文件只读分析，不自动勾选；
- 不做遥测，不上传文件。

如果你也被微信附件和下载目录占满，可以试试。项目是 MIT 开源的，exe 没有代码签名，Windows 可能会提示未知发布者；介意的话可以直接从源码构建。

GitHub：https://github.com/wxxx31/liubai-disk-cleaner

## V2EX

**节点**：分享创造 / Windows

**标题**：做了一个只进回收站、可撤销的 Windows 磁盘清理工具「留白」

**正文**：

最近清理自己的微信文件和下载目录，发现很多工具要么只能看总数，要么“一键清理”之后不知道删了什么。于是写了一个 WinForms 小工具「留白」：

- 按用途看微信图片/视频/文件、安装包、下载大文件、临时文件、浏览器缓存、聊天文件、截图录屏；
- 默认 90 天以上，时间范围可切；
- 安全推荐只选临时文件/浏览器缓存，仍需确认；
- 只移入回收站，完成窗口可以撤销；
- 重复文件 SHA-256 只读分析；
- 计划提醒只在托盘气泡，不自动删。

目前是 Windows 10/11 + .NET Framework 4.8，MIT 开源，exe 未签名。欢迎拍砖，尤其是回收站/撤销和误删边界。

https://github.com/wxxx31/liubai-disk-cleaner

## Reddit（英文）

### r/software

**Title**: I built a Windows disk cleaner that only moves files to the Recycle Bin — and can undo the last cleanup

**Body**:

Most “PC cleaner” tools either ask you to trust a one-click button or make files hard to find afterwards. I built Liubai, a small WinForms app for Windows 10/11 that groups WeChat attachments, downloads, temp files and browser caches by purpose before you clean anything.

What makes it different:

- Every cleanup only moves files to the Windows Recycle Bin.
- It verifies path, size, timestamp and category before moving.
- “Safe pick” selects only 90+ day old temp files and browser cache, and still asks you to confirm.
- A completion dialog can try to undo the batch from the Recycle Bin.
- Duplicate analysis is read-only and never auto-selects.
- No telemetry or uploads.

It is MIT-licensed, portable, and not code-signed yet. Feedback on the undo/recycle-bin edge cases is especially welcome.

GitHub: https://github.com/wxxx31/liubai-disk-cleaner

### r/coolgithubprojects

**Title**: Liubai — a safe, undoable disk cleaner for Windows (C# / WinForms, MIT)

Short version: a Windows cleaner that only uses the Recycle Bin, explains what it selected, and lets you undo the last batch. Source and demo GIF in the repo.

https://github.com/wxxx31/liubai-disk-cleaner

## Show HN

**Title**: Show HN: Liubai – a Windows disk cleaner that can undo the last cleanup

**Body**:

I wrote a small WinForms tool for the “my WeChat/download folders are huge” problem. It scans candidates, groups them by purpose, and only moves selected files to the Recycle Bin. The part I care about most is the safety model: verify before moving, show a completion dialog, and try to restore the batch from the Recycle Bin if you change your mind.

It is Windows-only, .NET Framework 4.8, MIT, and the exe is unsigned (source build is documented). I would appreciate feedback on the restore matching logic and the scan boundaries.

https://github.com/wxxx31/liubai-disk-cleaner

## 小红书 / B站 短视频脚本（30 秒）

**开头 0–3 秒**：微信文件又把 C 盘塞满了？先别点“一键清理”。

**3–10 秒**：打开留白，首页按用途看微信图片、视频、文件、安装包、下载和缓存；默认只看 90 天以上。

**10–18 秒**：点“安全推荐”，它只勾选老临时文件和浏览器缓存；列表里仍然可以逐项核对。

**18–25 秒**：确认后只移入 Windows 回收站，不是永久删除；完成窗口可以马上撤销。

**25–30 秒**：MIT 开源，GitHub 搜 `liubai-disk-cleaner`。演示是合成数据，exe 未签名，介意可源码构建。

## 发布后跟进

- 有人反馈误删/撤销失败时，优先要路径、时间、回收站状态，不要争辩；
- 把高频问题补进 README 的 Known limitations；
- 下一个版本再发 Release，不要为了 star 频繁刷版本；
- 先争取 10 个真实使用反馈，比 100 个空 star 更有用。
