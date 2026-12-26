# DualWeChat for Windows

[English](README_EN.md) · [项目主页](../README.md) · [下载发布包](https://github.com/MaiwulanjiangMaiming/DualWeChat/releases)

## 第一次打开

1. 安装微信 Windows 4.x 桌面客户端，从官方入口登录主号并保持在线。
2. 下载 `DualWeChat-Windows-v*.zip` 并完整解压。双击 `DualWeChat Manager.exe`。
3. 点击 **打开副号**，在新登录窗口选择 **切换账号**，用第二个微信号扫码。以后可以直接使用 `DualWeChat.exe`，也可以从管理器安装开始菜单入口。

如果只打开了主号，请确认主号已登录，并检查客户端是否支持多开。若已从其他入口打开两个实例，先从托盘退出副号，再使用本工具打开，任务栏才会使用自定义图标。

## 管理器功能

| 页面 | 功能 |
| --- | --- |
| 安装与更新 | 检查本机官方微信版本，安装、更新或重装当前用户的副号启动入口。官方微信通过自己的更新入口维护。 |
| 图标主题 | 从十款大图标中选色或自定义配色，导入正方形 PNG、ICO 或含 PNG 图层的 ICNS，也可恢复原版图标。点 **保存并应用** 即可实时更新运行中的副号窗口。 |
| 数据与卸载 | 查看账号目录、创建备份、校验并恢复、卸载已安装的副号入口。卸载保留便携版、主题、备份和微信数据。 |

已固定的快捷方式和托盘图标保留原有图标。副号收起至托盘时，从任务栏通知区域找回窗口。

## 备份与恢复

1. 在微信设置里查看存储位置。进入 **数据与卸载**，选择 `xwechat_files` 下对应副号的账号子目录。
2. 完全退出所有微信实例，包括主号和托盘中的实例。点击 **创建备份** 会将选中账号的本地数据复制到 `%LOCALAPPDATA%\DualLaunchers\DualWeChat\Backups`。
3. 恢复时选择原账号目录和对应备份。管理器会校验备份，并在替换前备份现有账号目录。备份含聊天记录和附件且未加密，请妥善保管。还原文件所需的登录状态仍由官方客户端管理。

## 从源码构建

从仓库根目录进入 `windows`。使用 Windows PowerShell 5.1 和 .NET Framework 4.8。构建使用仓库根目录的主题素材。

```powershell
Set-Location windows
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\build.ps1
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\test.ps1
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\package.ps1
```

打包脚本先运行测试，再在 `dist` 生成签名状态为未签名的便携 ZIP 和 SHA-256 校验文件。可给 `test.ps1` 传 `-CheckInstalled` 验证本机微信路径。

项目使用 [CC BY-NC 4.0](../LICENSE)。商业用途见 [COMMERCIAL.md](../COMMERCIAL.md)。微信图标版权归腾讯所有。
