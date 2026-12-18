<p align="center">
  <img src="assets/icon.png" alt="轻简，黑蓝双色书法图标" width="104">
</p>

<h1 align="center">轻简 · QingJian</h1>
<p align="center">QQ群发助手-在电脑上整理群聊、核对通知内容，再逐群确认发送。</p>
<p align="center"><strong>Windows x64</strong> · C# / WPF · .NET Framework 4.8 · 简体中文</p>

轻简通过 Windows 界面自动化操作已登录的电脑版 QQ，适用于群管理员和活动组织者向同意接收通知的群同步安排。程序不要求提供 QQ 密码，不附加广告或推广链接。

![轻简主界面，使用模拟群聊与消息](assets/preview.png)

## 快速开始

1. 从仓库的 **Releases** 下载 `QingJian-v2.0.3-win-x64.zip`，可用随附的 `SHA256SUMS.txt` 校验。便携版未做代码签名。
2. 退出旧版，解压后运行 `QingJian.exe`。需要 64 位 Windows、.NET Framework 4.8 或兼容的更高 4.x 版本，以及已登录的电脑版 QQ。
3. 在 QQ 打开「联系人 → 群聊」，让主窗口保持可见。点击「全量采集」，查看「诊断与日志」中的缺口和待定位项。
4. 先选一个有权限的测试群，点击「试跑」。它会打开会话并检查输入框，可能将消息标为已读，不会填入或发送消息。
5. 编辑通知，核对预览中的全部群名和群号。建议保留默认的逐群确认，在 QQ 手动发送后点击「继续」。

**已有草稿会保留。** 若出现「待核实」，请先在 QQ 核实是否已经发送。程序无法从输入框清空判断消息是否送达，停止任务也无法撤回已提交的内容。

## 功能与边界

| 功能 | 行为 |
| --- | --- |
| 采集与去重 | 逐组展开、滚动、核对资料，尝试恢复原分组状态。优先按群号去重。 |
| 同名群 | 展示群号、分组与序号。缺少群号时使用分组路径和控件指纹。群名不单独用于定位。 |
| 目录补充 | 支持当前页补采及 UTF-8 CSV、JSON 导入。未关联到 QQ 目录的记录会跳过。 |
| 图文与定时 | 文字和最多 9 张静态图片。按本机时间定时，群间隔可调。 |
| 任务控制 | 主界面、托盘和热键均可操作。支持暂停、继续、停止及紧急中止。 |
| 诊断 | 记录失败阶段，支持导出脱敏日志。列表中的隐藏群统计包括采集前折叠的群。 |

QQ 客户端升级、控件缺失、备注变化、禁言或窗口遮挡都可能影响效果。请保持电脑解锁，任务运行时不要切换账号或操作其他聊天窗口。自动模式会尝试核对文字与图片数量，无法核实时可能转为手动确认。它不能验证图片画面本身。

## 隐私与使用范围

- 正式发送会占用鼠标、前台窗口和剪贴板，覆盖之前的剪贴板内容。操作前请自行保留重要内容。
- 偏好设置保存在 `%LOCALAPPDATA%\QingJian\settings-v2.json`。目录、消息和运行记录保留在应用进程中，QQ 自身的草稿和聊天记录由 QQ 处理。
- 提交问题前请隐去群号、昵称、通知正文、文件路径和截图中的个人信息。示例目录使用模拟数据，请勿将其用于实际发送。
- 仅用于已获授权的群通知，遵守平台规则和群规。轻简是独立开发的非官方工具，与腾讯无隶属关系。

## 从源码构建

在 Windows x64 上解压或克隆源码，在仓库根目录运行以下命令。命令行构建调用系统 .NET Framework 编译器，不需要下载 NuGet 包。

```powershell
.\build.cmd
.\test.cmd
```

生成 `QingJian.exe` 与 `SelfTest.exe`。本版离线测试预期输出 `ALL PASS  32`。测试使用模拟数据和临时热键、托盘图标，不需要登录 QQ，不会操作真实聊天。若需要界面预览，执行 `.\test.cmd --render`。

也可使用安装了 .NET Framework 4.8 目标包及桌面开发工具的 Visual Studio 打开 `QingJian.csproj`。运行 `.\tools\icon.cmd` 可根据 `assets/icon.png` 重建含 10 种尺寸的 `App.ico`。

### 打包

在 PowerShell 执行 `.\tools\package.ps1`。脚本会重新编译并运行离线测试，成功后生成以下文件。

- `dist/QingJian-v2.0.3-win-x64.zip`，内含程序、使用说明和版本记录
- `dist/SHA256SUMS.txt`，用于校验同次构建的便携包

[Windows 工作流](.github/workflows/windows.yml)仅构建、测试并上传产物。配套说明见 [发布清单](docs/PUBLISH.md)。

## 源码导航

| 文件 | 内容 |
| --- | --- |
| `Main.xaml`、`App.cs` | 主界面、目标选择、预览及任务调度 |
| `Catalog.cs`、`Scanner.cs` | 目录模型、导入、群资料核对与去重 |
| `QQ.cs`、`Batch.cs` | 窗口控制、输入框检查、任务队列及结果状态 |
| `Desktop.cs`、`Hotkeys.cs` | 窗口效果、托盘、配置与快捷键 |
| `SelfTest.cs`、`samples/` | 离线测试与模拟数据 |
| `Version.cs`、`App.manifest`、`App.ico` | 版本、桌面权限及应用图标 |

[使用说明](GUIDE.txt) · [版本记录](CHANGELOG.md) · [CSV 示例](samples/groups.csv) · [JSON 示例](samples/groups.json)

