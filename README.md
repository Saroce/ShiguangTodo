<h1 align="center">拾光 Todo</h1>

<p align="center">在 Windows 桌面安排一周，在 Android 手机上随手记下待办。<br>两端都能离线使用，回到同一局域网后再同步。</p>

<p align="center">
  <a href="#开始使用"><strong>开始使用</strong></a> ·
  <a href="发布/使用说明.md">Windows 手册</a> ·
  <a href="mobile/手机使用说明.md">安卓与同步</a> ·
  <a href="开发说明.md">开发指南</a> ·
  <a href="LICENSE">MIT</a>
</p>

![拾光 Todo 周视图。不同颜色区分工作、学习和生活，重叠日程可展开查看](docs/screenshots/week.png)

## 开始使用

| 想用哪个版本 | 获取方式 |
| --- | --- |
| Windows 免安装版 | 从 [GitHub Releases](https://github.com/Saroce/ShiguangTodo/releases/latest) 下载 Windows ZIP，解压后双击 `拾光Todo.exe`。 |
| 当前 Windows 版、安卓版和局域网同步 | 下载 [main 源码 ZIP](https://github.com/Saroce/ShiguangTodo/archive/refs/heads/main.zip)，解压后[从源码构建](#从源码构建)。 |

本文展示 `main` 分支。**v1.0.0 只提供 Windows 版**，不含下方的安卓客户端和手机同步。已有日程的用户请先[备份数据库](发布/使用说明.md#数据与恢复)，再从托盘退出旧版。旧版无法直接读取升级后的数据库。

## 从待办到一周计划

- **随手记。** 输入 `明天下午三点 阅读 30 分钟`，确认识别出的日期和时长。还没想好什么时候做的事，先放进收件箱。
- **排日程。** 在周视图框选空白时段，拖动任务改期。每天可以挑出 3 项重点，复杂任务可拆成步骤或单独排期的子任务。
- **开始专注。** 选连续计时或番茄钟，把迷你专注窗口留在桌面。跨午夜的用时按天拆分，番茄休息单独计算。
- **回顾投入。** 对照预计时长和实际用时，按分类查看每周目标。重复安排同一件事时，可以参考过去的平均用时。

| 桌面月历 | 今日便签 |
| :---: | :---: |
| ![桌面月历中的农历、节气与分类标记](docs/screenshots/calendar.png) | ![便签中的任务、计时与今日进度](docs/screenshots/todo.png) |

<details>
<summary>查看日计划、月历、习惯打卡和时间统计</summary>

![日计划和任务用时](docs/screenshots/day.png)

![按月查看日程](docs/screenshots/month.png)

![习惯周表，支持指定星期、每周次数和补打卡](docs/screenshots/habits.png)

![深色模式下的一周投入、分类占比和目标进度](docs/screenshots/dark.png)

</details>

## 在手机上接着用

<p align="center">
  <img src="docs/screenshots/android-day.png" width="29%" alt="安卓当日日程和今日重点">
  <img src="docs/screenshots/android-month.png" width="29%" alt="安卓月历和分类筛选">
  <img src="docs/screenshots/android-habits.png" width="29%" alt="安卓习惯打卡">
</p>

单独使用任一端都无需注册。要让两端共享数据，先把电脑和手机连到同一个可信的局域网。电脑可以用网线连接同一路由器。

1. **电脑**安装 [Node.js](https://nodejs.org/) 22.13 或更新的 LTS 版本。打开拾光的「设置 → 数据与备份 → 手机同步」，注册本机账号并完成首次同步。
2. **手机**打开「设置 → 同一 Wi-Fi 同步」，粘贴电脑显示的完整手机连接地址，用同一账号登录。首次同步会合并两端已有数据。
3. **日常使用**时，开启自动同步，让电脑端保持运行，收进托盘也可以。外出时新增的任务保存在手机上。回家后把手机应用切到前台，两端约每 20 秒检查一次更新。

共享副本保存在自己的电脑上。两端修改了同一字段时，可以逐项选择保留哪个版本。详见[首次配对与连接排查](mobile/手机使用说明.md)和[同步服务说明](sync-server/README.md)。

## 从源码构建

使用 64 位 Windows 10 或 11 和 .NET Framework 4.8。在解压后的项目根目录打开 PowerShell，构建并运行 Windows 版。

```powershell
& .\build.ps1
.\发布\拾光Todo.exe
```

如需同时生成安卓 APK，先准备 [Android SDK 和 JDK](mobile/android/README.md)，再运行完整打包脚本。手机需 Android 8.0 或更高版本。

```powershell
& .\mobile\package.ps1
```

`发布` 目录会生成同一个 Windows 程序、`拾光Todo-Android.apk` 和完整 ZIP。构建脚本只打包分发文件，个人日程和签名密钥留在本机。

## 参与开发

[开发说明](开发说明.md)介绍项目结构、数据库升级和测试方法。[开发清单](开发清单.md)列出已实现和计划中的功能。欢迎通过 [Issues](https://github.com/Saroce/ShiguangTodo/issues) 反馈问题，请附上系统版本和复现步骤，并隐去日程、账号和连接信息。

项目采用 [MIT 许可证](LICENSE)。截图使用演示数据。
