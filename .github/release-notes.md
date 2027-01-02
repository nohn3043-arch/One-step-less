## One Step Less 1.3.11 / 自动扫描识别更多工具

安装包版本 / Installer version: **1.3.11.0**

### 安装 / Installation

1. 下载 `OneStepLess-Setup-1.3.11.0.exe`。
2. 双击运行，跟随向导选择语言与安装目录（默认用户目录，可自选）。
3. 完成安装后从开始菜单或桌面快捷方式启动 **One Step Less**。

Installer is a self-contained EXE (Inno Setup). No certificate import and no separate
.NET runtime are required. Just double-click and follow the wizard.

### 本版更新 / What's new

- **自动扫描识别更多工具**：扫描关键词新增 `code`、`agent`、`bosagent`，启动时会自动识别出此前漏掉的 BosAgent、StepCode、CodeArts Agent 等工具，不再需要手动添加
- **关键词可自行补充**：在 `%APPDATA%\one-step-less\ai-keywords.json` 里写入 `{"keywords": ["关键词"]}`，与内置关键词合并生效，下次启动扫描时读取；文件不存在或写错都不影响内置表，不用重新发版
- 关键词按「名称 + 路径」匹配，所以 `code` 也会命中名称里带 code 的其他程序（例如 Visual Studio Code）

### 说明 / Notes

- 已安装 1.3.10 的用户直接运行新安装包覆盖安装即可；下次启动应用时也会收到更新提示。应用清单和签到数据都在 `%APPDATA%\one-step-less`，不会丢失
- 源码并入本仓库 `source/` 目录：`source/native/OneStepLess` 是应用工程，`source/native/installer` 是安装脚本

完整说明 / Full guide:
[中文](https://github.com/nohn3043-arch/One-step-less/blob/main/README.md) ·
[English](https://github.com/nohn3043-arch/One-step-less/blob/main/README.en.md)

### 校验 / Checksum

```powershell
Get-FileHash .\OneStepLess-Setup-1.3.11.0.exe -Algorithm SHA256
```

对照 [SHA256SUMS.txt](https://github.com/nohn3043-arch/One-step-less/releases/latest/download/SHA256SUMS.txt)。
