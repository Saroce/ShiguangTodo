# 拾光 Todo

一款离线使用的 Windows 桌面待办工具。把月历和便签放在桌面上，按周安排工作、学习和生活，再用计时记录看看时间花在了哪里。

**[下载 Windows x64 免安装版](https://github.com/Saroce/ShiguangTodo/releases/latest)** · [使用说明](发布/使用说明.md) · [从源码构建](#从源码构建) · [MIT 许可](LICENSE)

![拾光 Todo 周视图，按工作、学习、生活三类显示一周日程](docs/screenshots/week.png)

## 开始使用

1. 准备好装有 .NET Framework 4.8 或更高兼容版本的 Windows 10 / 11（64 位）。
2. 在[最新版本](https://github.com/Saroce/ShiguangTodo/releases/latest)的附件中下载 `ShiguangTodo-Windows-x64.zip`，解压后双击 **拾光Todo.exe**。无需安装或注册账号。
3. 按 **Ctrl + N**，输入第一条任务的标题，按回车保存。也可以双击周视图里的空白时间格，直接安排到对应时段。

首次启动时默认有**工作、学习、生活**三个分类，任务列表为空。截图中的日程是演示数据。分类名称、颜色和每周目标都可以修改，也可以新建分类。

## 桌面月历与便签

点击月历上的日期，便签就会切换到那一天。点任务左侧的圆圈标记完成，点右侧的播放键开始计时。月历会显示农历、节日和二十四节气，日期下方的彩色圆点对应当天的任务分类。

| 桌面月历 | 今日便签 |
| :---: | :---: |
| ![带农历和节气的桌面月历](docs/screenshots/calendar.png) | ![正在计时的任务和当天完成进度](docs/screenshots/todo.png) |

两个组件可以独立隐藏、置顶、锁定和调节大小。想专注一类任务时，点击分类旁的图钉，就能把这一类单独贴到桌面。组件显示在主屏幕上。

## 安排日程

- **日、周、月和列表**　周视图覆盖全天 24 小时，拖动定时任务可以按整点改期。列表支持跨日期搜索标题和备注、筛选任务状态。
- **提醒与重复**　可以设置优先级、提醒和重复截止日期，按天、工作日、周或月生成任务。提醒需要程序在运行，并允许 Windows 通知。
- **任务管理**　右键可切换状态、顺延或删除。删除重复任务时，可以只删当前一条，也可以连同后续任务一起删除。

<details>
<summary>查看日视图和月视图</summary>

![日视图中的任务状态、预计时长与实际用时](docs/screenshots/day.png)

![月视图中的农历、节气和分类日程](docs/screenshots/month.png)

</details>

## 计时与统计

开始另一项任务时，上一个计时器会自动暂停。计划时长按任务安排日期统计，实际用时跨过午夜时会分到两天。可以按日、周、月或自定义范围查看完成率、分类占比和目标进度，也可以导出 CSV。

![深色模式下的每日投入、分类占比和目标进度](docs/screenshots/dark.png)

## 退出与数据备份

- 关闭计划中心后，程序仍在托盘运行，计时也会继续。双击托盘图标再次打开，右键选择 **显示月历和便签** 可以找回隐藏的组件。要完全关闭，选择 **退出拾光**。
- 数据默认保存在 `%LOCALAPPDATA%\ShiguangTodo\shiguang.db`。在 **设置 → 本地数据** 可查看实际位置、备份数据库或迁移到新目录。迁移后原文件保留，后续修改只写入新位置。
- 每天首次保存时自动生成备份。数据库、备份和导出的 CSV 均未加密，请妥善保管。恢复步骤见[使用说明](发布/使用说明.md#数据与恢复)。

## 从源码构建

项目使用 C#、WPF 和 Windows 自带的 SQLite 接口。构建脚本直接调用 .NET Framework 64 位编译器并引用系统 WinMetadata，无需安装 Visual Studio 或还原 NuGet 包。

在上述 Windows 环境中，用 PowerShell 执行以下命令。如果已下载并解压源码，可从项目根目录直接执行最后两行。

```powershell
git clone https://github.com/Saroce/ShiguangTodo.git
cd ShiguangTodo
& .\build.ps1
.\Shiguang.exe
```

编译结果为项目根目录的 `Shiguang.exe`，发布时重命名为 `拾光Todo.exe`。两者共用同一份本地数据。重新构建前请先退出正在使用该文件的程序。

### 运行测试

在构建完成后执行以下命令，检查数据读写、重复任务、日历、计时和界面渲染。

```powershell
$p = Start-Process .\Shiguang.exe -ArgumentList '--test' -Wait -PassThru
Get-Content .\测试\result.txt -Encoding UTF8
if ($p.ExitCode -ne 0) { throw "测试失败，请检查测试目录中的 error.log" }
```

将参数换成 `--smoke` 可在交互式桌面上测试真实窗口和组件操作。两种模式都使用程序旁的 `测试` 目录，会覆盖测试数据。请勿将个人数据库放入该目录。更多细节见[开发说明](开发说明.md)。

## 许可

本项目采用 [MIT 许可证](LICENSE)。允许使用、修改、分发和商业使用，分发时请保留版权声明及许可文本。
