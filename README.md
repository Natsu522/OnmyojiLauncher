# OnmyojiLauncher

适用于 **MuMu 模拟器阴阳师专版** 的 Windows 多开窗口管理工具。

本工具只做本地窗口管理：启动/接管游戏窗口、按布局摆放窗口、保存窗口布局、用老板键隐藏/显示窗口。它不读取账号信息、不修改游戏文件、不注入游戏进程、不做游戏内自动化操作。

本工具 100% 由 Codex 开发。

## 适用环境

- Windows 10 / Windows 11
- .NET Framework 4.8 运行环境
- MuMu 模拟器阴阳师专版
- 游戏目录结构包含：

```text
游戏目录\
  bin\onmyoji.exe
  icon.ico
```

首次运行时只需要选择“游戏目录”，程序会自动寻找 `bin\onmyoji.exe`。

## 功能

- 支持单开、双开、三开。
- 单开不改变窗口位置和大小。
- 双开/三开可自定义每个窗口的 `X / Y / 宽 / 高`。
- 可从托盘菜单保存当前窗口布局。
- 记住上次选择的开窗数量，下次启动默认聚焦对应按钮，按回车即可确认。
- 老板键可自定义，默认 `Alt+F`。
- 隐藏/显示时会枚举并处理同一游戏进程创建的可见顶层窗口，因此可一起隐藏部分独立浮动小窗。
- 图标默认使用 `游戏目录\icon.ico`，也可以在设置里自定义 `.ico`。
- 设置界面启用 DPI 感知，减少高缩放屏幕上的模糊。

## 关于窗口比例

MuMu 模拟器阴阳师专版会将游戏画面固定为 `16:9`。

设置界面里的宽高是 **窗口外框尺寸**，包含顶部标题栏。编辑布局时，修改宽度或高度会按 `16:9` 游戏画面比例自动联动另一个值，并保留固定标题栏高度。

启动器最终调用 Windows API 按配置里的外框尺寸移动/缩放窗口；如果随后模拟器自行修正尺寸，以模拟器实际结果为准。

## 使用方法

1. 下载并运行 `OnmyojiLauncher.exe`。
2. 首次运行选择游戏目录，例如 `E:\yys`。
3. 选择单开、双开或三开。
4. 运行后可右键托盘图标打开菜单。

配置文件保存在：

```text
%APPDATA%\OnmyojiLauncher\config.ini
```

## 托盘菜单

- 显示/隐藏：等同于老板键。
- 保存当前布局：记录当前双开/三开窗口位置和大小。
- 设置：修改游戏目录、图标、老板键、双开/三开布局。
- 退出启动器：只退出本工具，不关闭游戏。

## 技术实现

本工具是一个 WinForms 桌面程序，目标框架为 .NET Framework 4.8。

主要技术点：

- 使用 `Process.Start` 启动 `bin\onmyoji.exe`。
- 使用进程名查找已经存在的 `onmyoji` 窗口并接管。
- 使用 `GetWindowRect` 读取窗口外框位置和大小。
- 使用 `MoveWindow` 设置窗口外框位置和大小。
- 使用 `RegisterHotKey` 注册全局老板键。
- 使用 `ShowWindow` 隐藏/显示窗口。
- 使用 `EnumWindows` + `GetWindowThreadProcessId` 查找同一游戏进程下的可见顶层窗口。
- 使用 `%APPDATA%\OnmyojiLauncher\config.ini` 保存用户配置。
- 使用 `SetProcessDpiAwareness` / `SetProcessDPIAware` 启用 DPI 感知。

本工具不使用注入、Hook、内存读写、封包、图像识别或自动点击。

## 构建

需要 Windows 和 .NET Framework 4.8 Developer Pack 或 Visual Studio Build Tools。

使用 MSBuild：

```powershell
msbuild OnmyojiLauncher.csproj /p:Configuration=Release
```

或者直接使用系统 C# 编译器：

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /out:OnmyojiLauncher.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll OnmyojiLauncher.cs
```

如需给 exe 嵌入图标，可额外添加：

```powershell
/win32icon:path\to\icon.ico
```

## 免责声明

- 本项目为个人自用性质的窗口管理工具，与网易、阴阳师、MuMu 模拟器及其相关公司无关。
- 本项目 100% 由 Codex 开发和生成，使用者应自行审阅代码并判断是否适合自己的使用场景。
- 本工具不保证适用于所有版本的 MuMu 模拟器或阴阳师客户端。
- 使用本工具造成的窗口布局异常、客户端异常、数据丢失或其他问题，由使用者自行承担风险。
- 本工具不提供任何绕过游戏规则、自动化游戏行为、修改客户端或影响公平性的功能。
- 请遵守游戏和模拟器的用户协议。若你不确定某项使用方式是否合规，请不要使用。
