<p align="center">
  <img src="assets/icon.png" width="112" alt="Codex 额度小组件图标">
</p>

<h1 align="center">Codex 额度刷新小组件（QuotaRefreshReminder）</h1>

<p align="center">iOS 磨砂玻璃风格 · Windows 11 桌面轻量额度倒计时组件 · 实时同步 Codex 额度与刷新时间</p>

单文件免安装（`QuotaWidget.exe` 约 320 KB），基于 Windows 自带 .NET Framework + WPF 编译，无需安装 .NET SDK 或额外运行库。支持 5 小时额度、周额度与 dot 每日额度倒计时，每分钟静默拉取 Codex 实时刷新时间与剩余额度百分比。

## 安装与运行

1. **下载**：在 GitHub 仓库下载源码压缩包解压，或用 git 克隆：
   ```powershell
   git clone https://github.com/din0sauria/QuotaRefreshReminder.git
   ```
2. **运行**：直接双击目录里的 **`QuotaWidget.exe`** 即可使用（无需安装任何运行库）。默认出现在屏幕右上角，并自动读取本机 Codex 额度。
3. **（可选）重新编译**：修改源码后在 PowerShell 执行下面一行即可重新生成并启动 `QuotaWidget.exe`（用系统自带编译器，无需装 Visual Studio）：
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1 -Run
   ```
- 提示：点右上角 `×` 只是隐藏到系统托盘继续计时，右键托盘图标可重新显示或彻底退出。

## 界面预览

### 主卡片视图

- iOS 风格磨砂圆角卡片、白字高对比字体，三项倒计时统一字号，跨天显示为 `Xd HH:mm`（如 `6d 16:52`）。
- 5 小时、周额度右侧圆环显示 **Codex 真实剩余额度百分比**；dot 无法自动获取额度，明确标注「手动填写」。

![主卡片视图](assets/preview.png)

### 超窄迷你横条模式

- 点底栏「向上箭头」收起为一行超窄横条（三项时约 400px 宽、62px 高），隐藏某项后还会进一步自动变短。
- 横条内 5 小时与周额度标题旁同步显示剩余额度百分比；「向下箭头」展开回卡片。
- **支持按住横条任意位置（包括数字区域）拖动**，移动超过阈值判为拖动；原地轻点一下打开对应额度的修改窗口。

![迷你横条模式](assets/mini-strip-preview.png)

### 设置面板

![设置面板](assets/settings-preview.png)

## 功能特性

### 三类额度与刷新规则

| 额度     | 刷新规则                           | 默认刷新时间     | 到期行为         | 颜色标识 |
| ------ | ------------------------------ | ---------- | ------------ | ---- |
| 5 小时额度 | 每 5 小时刷新（同步 Codex 后以服务端重置时刻为准） | 当前时间 +5 小时 | 到期按 5 小时周期滚动 | 蓝    |
| 周额度    | 每周固定时刻刷新（同步 Codex 后以服务端重置时刻为准） | 下周一 08:00  | 到期按 7 天周期顺延  | 紫    |
| dot 额度 | 每日固定时刻刷新                       | 次日 00:00   | 每日按设定时刻顺延    | 橙    |

- **手动填写刷新时间或剩余时间**：点击卡片或「编辑」打开编辑面板。
  - 按剩余时间：填写天/时/分（支持滚轮、方向键、快捷时长），实时预览刷新时刻。
  - 按刷新时间：支持 `15:30`、`明天 08:00`、`周一 20:30` 等自然输入。
- **底部状态栏**：显示 `● 自动刷新 HH:mm`（最近一次的 Codex 同步时间，每分钟自动更新），右侧为透明背景的「同步Codex」按钮（手动同步成功只弹简短的「已同步 + 时间」通知）、横条切换、深浅色切换与设置按钮。
- 所有手动修改即时持久化到 `%AppData%\QuotaRefreshReminder\settings.json`。

### 圆环与百分比显示逻辑

- **有真实剩余额度百分比时**（从 Codex 实时读到）：圆环弧长按 `剩余百分比` 绘制，圆环中心显示整数百分比（悬停可查看已用百分比与数据时间）。
- **没有百分比时**（如 dot，或手动改过时间后）：只画当前周期剩余时间比例弧，**不显示伪装成额度的数字**。
- 手动编辑保存、点击「重开」或周期到期自动跨期时，会清除旧百分比缓存，回退为时间进度环，避免残留过期数字。
- 圆环中心半径与外轨道精确对齐（圆心 `(21,21)`、描边中心半径 `17.4`），三项圆环尺寸完全一致。

### 一键与每分钟自动同步 Codex

数据优先来自 Codex 官方本地 **`codex app-server`** 的 JSON-RPC 只读接口 **`account/rateLimits/read`**（约 1.9 秒返回），直接读取服务端实时的 `resetsAt`（重置时间戳）和 `usedPercent`（已用百分比）：

- **准确**：不使用历史 `rollout-*.jsonl` 里早已过期的旧快照，也不会把过期时间机械顺延出假的 5h 重置时间。
- **安全、不计费**：该只读方法不创建会话、不开对话轮次；由 Codex 自己管理登录态，小组件代码**不读取、不复制 `auth.json` 中的任何 token**。
- **离线兜底**：仅当实时接口失败/超时时回退读取本地会话 `rate_limits` 快照，并跳过已过期的 5h 时间。
- **每分钟自动同步（默认开启）**：启动约 3 秒后首次同步，之后每 60 秒后台静默同步一次，不弹窗打扰。
- **目录识别**：
  - 默认目录：优先环境变量 `CODEX_HOME`，否则 `%USERPROFILE%\.codex`。
  - 自选目录：设置面板或按钮右键菜单「选择目录…」，支持直接选 `.codex` 或它的上级目录（自动下探 `.codex`），以子进程环境变量 `CODEX_HOME` 传给 `codex app-server`；「默认目录」一键恢复默认。
- **Plus / Pro 套餐自适应**：
  - 按返回窗口时长分类（`windowDurationMins <= 720` 归为 5h，`>= 1000` 归为周额度），因此 Pro 把周窗口放在 `primary` 槽位也不会识别错。
  - Pro 及以上没有 5h 窗口时不会写入伪造的 5h 时间；也可在设置中手动关闭「显示 5 小时额度」。

### 显示开关与桌面交互

- 设置面板可分别开关：
  - **显示 5 小时额度**（Pro 及以上套餐可关闭）
  - **显示 dot 额度**（dot 时间需手动填写，不想看可隐藏；隐藏后卡片高度和横条宽度都会自动收紧）
- 拖动顶部标题栏移动卡片位置（自动记忆位置与屏幕边界约束）。
- 顶部图钉图标切换窗口置顶（开启时图标变蓝）；月亮图标切换深色 / 浅色磨砂；设置中滑杆调节磨砂不透明度。
- 右键卡片或托盘图标：快速修改额度、重开周期、切换迷你横条、切换窗口置顶、锁定鼠标穿透、开机自启、手动同步 Codex、退出等。
- 点右上角 `×` 或横条 `-` 只是隐藏到系统托盘继续计时；双击托盘图标重新显示，真正退出请右键托盘菜单选「退出」。

## 从源码构建与运行测试

环境要求：Windows 10 / 11，自带 .NET Framework 4.x（本仓库构建脚本直接使用系统目录 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`，**无需安装 Visual Studio 或 dotnet SDK**）。

### 一键编译并运行

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Run
```

不带 `-Run` 时仅编译生成 `QuotaWidget.exe`（会先结束正在运行的同名进程再覆盖）。

### 运行单元测试

测试同样用系统自带 `csc.exe` 编译（输出到临时目录运行）：

```powershell
$fw = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$csc = Join-Path $fw "csc.exe"
$sref = "/reference:$fw\System.Runtime.Serialization.dll"
$sxref = "/reference:$fw\System.Xml.dll"

& $csc /nologo /out:"$env:TEMP\LogicTests.exe" $sref $sxref src\Models.cs tests\LogicTests.cs
& "$env:TEMP\LogicTests.exe"   # 预期输出 PASSED: 28

& $csc /nologo /out:"$env:TEMP\CodexReaderTests.exe" src\CodexReader.cs tests\CodexReaderTests.cs
& "$env:TEMP\CodexReaderTests.exe"   # 预期输出 PASSED: 16 / 16
```

### 目录结构

```text
QuotaRefreshReminder/
├── assets/                  # 图标与 README 预览图（根目录保持简洁）
│   ├── icon.png             # 应用图标原图（512×512）
│   ├── preview.png          # 主卡片预览图
│   ├── mini-strip-preview.png # 超窄横条预览图
│   └── settings-preview.png # 设置面板预览图
├── QuotaWidget.exe          # 可直接双击运行的单文件产物
├── build.ps1                # 一键编译脚本（内嵌 MainWindow.xaml 与 app.ico）
├── src/
│   ├── app.ico              # 多尺寸应用与托盘图标（16~256px）
│   ├── MainWindow.xaml      # 卡片、横条、编辑面板与设置面板 XAML
│   ├── Models.cs            # 配置模型、倒计时格式化、时间解析与周期顺延
│   ├── CodexReader.cs       # app-server JSON-RPC 实时读取 + rollout 快照兜底
│   ├── FrostedGlass.cs      # 独立抓屏模糊与圆角烘焙磨砂引擎
│   ├── ToggleSwitch.cs      # iOS 风格开关控件
│   └── WidgetApp.cs         # 窗口控制、托盘/右键菜单、定时器与同步编排
└── tests/
    ├── LogicTests.cs        # 时间与周期顺延逻辑测试（28 项）
    └── CodexReaderTests.cs  # Codex 解析与窗口归类测试（16 项）
```

## 隐私说明

- 小组件自身的代码不读取 Codex 的 `auth.json`，登录与 token 刷新完全交给本机 `codex app-server` 进程处理。
- 配置与倒计时数据仅保存在本机 `%AppData%\QuotaRefreshReminder\settings.json`，不上传到任何第三方服务器。

## 参考资料

实时接口选型与浮窗交互参考了以下公开资料：

- Codex `app-server` `account/rateLimits/read` 协议与用法：
  - <https://ianlpaterson.com/blog/tracking-claude-codex-gemini-quotas-from-one-script/>
  - <https://pikori.io/blog/claude-code-codex-limits/>
  - `code-agent-orchestrator`（<https://github.com/QuillDawg/code-agent-orchestrator>，`docs/agent-cli-integration.md`）
- Codex 额度窗口规则（Plus/Business 含 5h + 周窗口，Pro 及以上仅周窗口）：
  - <https://meowdoro.com/guides/codex-usage-limits.html>
  - <https://aq.dev/guides/codex-usage-limits-explained/>

## License

[MIT](LICENSE)
