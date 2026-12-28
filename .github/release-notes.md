## One Step Less 1.3.10 / 网页卡片与签到清单自定义

安装包版本 / Installer version: **1.3.10.0**

### 安装 / Installation

1. 下载 `OneStepLess-Setup-1.3.10.0.exe`。
2. 双击运行，跟随向导选择语言与安装目录（默认用户目录，可自选）。
3. 完成安装后从开始菜单或桌面快捷方式启动 **One Step Less**。

Installer is a self-contained EXE (Inno Setup). No certificate import and no separate
.NET runtime are required. Just double-click and follow the wizard.

### 本版更新 / What's new

- **Web-AI 工具栏新增「设置」按钮**：点击打开网页设置弹窗，列出全部网页卡片，可逐条编辑或彻底删除，也可在弹窗内直接添加新网页；删除会同时清理图标并自动保存，主页网格、列表与签到清单同步更新
- **网页签到标题旁新增齿轮设置按钮**：签到弹窗只列参与签到的站点，点齿轮可添加新网页、把已有网页加入签到清单，或把网页移出签到清单（不影响主页卡片）；增删在关闭后自动保存
- **签到自定义**：每个网页仍保留自己的签到按钮文字与签到脚本设置（主页卡片右键「编辑」），默认参与签到，可在齿轮弹窗里随时移出
- **签到改为可见完整窗口并自动关广告**：点单站「签到」弹出完整可操作的浏览器窗口（有标题栏、可关闭 / 最大化），脚本先自动尝试关闭营销 / 广告弹窗（含「关闭 / 我知道了 / × / close」等常见按钮），再查找签到按钮并最多重试两轮；失败时保留窗口，可直接手动关广告、登录或点签到；一键签到仍自动收窗
- 网页卡片不再只有右键一条路：工具栏设置入口与右键菜单均可管理

### 说明 / Notes

- 弹窗内修改会立即作用于当前会话，关闭签到或设置弹窗后统一写入 `%APPDATA%\one-step-less\web-apps.json`
- 移出签到清单只改 `signinEnabled`，网页卡片仍保留在主页；要彻底删除卡片请在「网页设置」里点「删除」

完整说明 / Full guide:
[中文](https://github.com/nohn3043-arch/One-step-less/blob/main/README.md) ·
[English](https://github.com/nohn3043-arch/One-step-less/blob/main/README.en.md)

### 校验 / Checksum

```powershell
Get-FileHash .\OneStepLess-Setup-1.3.10.0.exe -Algorithm SHA256
```

对照 [SHA256SUMS.txt](https://github.com/nohn3043-arch/One-step-less/releases/latest/download/SHA256SUMS.txt)。
