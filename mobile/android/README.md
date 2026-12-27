# 拾光 Todo 安卓版构建

APK 支持 Android 8.0 及以上版本。请保持系统 WebView 或 Chrome 为可用的新版本。应用界面来自随包发布的 [mobile/web](../web)，手机离线时也可以直接打开。原生部分负责本地文件、计划提醒和[同一 Wi-Fi 同步](../protocol.md)。

## 在 Windows 上构建 APK

在仓库根目录运行以下命令。需要 Android SDK Platform 30、Build Tools 30.0.2 和 JDK 8，或相互兼容的更高版本。构建过程不需要联网，也不需要 Gradle。

```powershell
& .\mobile\build-android.ps1
```

脚本会读取 `ANDROID_SDK_ROOT`、`ANDROID_HOME` 和 `JAVA_HOME`，也能识别部分 Unity Hub 自带的 SDK 和 OpenJDK。指定路径时可运行以下命令。

```powershell
& .\mobile\build-android.ps1 -Sdk 'D:\Android\Sdk' -Jdk 'D:\Java\jdk'
```

脚本完成编译、签名、验签和对齐检查后，将安装包放在 `bin\mobile-android\ShiguangTodo-Android.apk`。单独在手机上使用无需部署同步服务。

如需同时构建 Windows 版、安卓版和分发 ZIP，直接在仓库根目录执行 `& .\mobile\package.ps1`。输出为 `发布\拾光Todo.exe`、`发布\拾光Todo-Android.apk` 和同目录的完整 ZIP。两个脚本使用相同的签名文件。首次连接步骤见[手机使用说明](../手机使用说明.md)。

**只分发 APK。请单独妥善备份签名密钥。** 首次构建在 Git 忽略的 `bin\mobile-android\signing\` 下生成 `shiguang.p12` 和 `password.dpapi`。后者使用当前 Windows 用户的 DPAPI 保护签名密码。请保留这两个文件和对应的 Windows 用户环境。若准备更换电脑或重装系统，请先在原环境中安全迁移密钥与密码。新生成的密钥无法覆盖安装之前的版本。手机卸载前请先完成同步或导出数据。

## 原生部分

- `MainActivity.java` 只加载 APK 内的页面，禁用页面的外部导航、文件访问及网络请求。应用数据保存在私有目录下的 `data.json`，以原子写入更新。应用关闭系统自动备份。手动导出与恢复通过系统文档选择器进行，无需申请全盘访问权限。
- `SyncClient.java` 接受 RFC 1918 局域网 IPv4 地址，只通过 HTTPS 访问约定的四个路径。连接要求证书指纹匹配，不跟随重定向。指纹和地址应从自己电脑的同步服务取得。
- `Reminders.java` 在用户开启后使用系统通知渠道。只为下一次提醒设置系统闹钟，并在触发后安排后续提醒。重启后从本机恢复队列。Android 12 及以上版本未申请精确闹钟权限，系统调度和省电限制可能延迟通知。强行停止应用后需要重新打开。

## 回归测试

在 Windows 上安装 Node.js 22.13 及以上版本和 JDK。在仓库根目录运行以下命令。

```powershell
node --test mobile/android/tests/sync.test.js
node mobile/tests/win-e2e.js
```

两组测试都在本机回环地址启动临时服务并使用独立库。测试进程运行与 APK 相同的 Java 同步客户端。第一组检查证书、账号、双向修改、冲突选择和退出。第二组还会编译 Windows 客户端，验证两个平台之间的同步和计时结算。手机上的实际安装、系统通知、文件选择和局域网连通性需要另外在设备上验证。
