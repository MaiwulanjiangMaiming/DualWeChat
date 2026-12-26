# DualWeChat for Windows

[简体中文](README.md) · [Project home](../README_EN.md) · [Releases](https://github.com/MaiwulanjiangMaiming/DualWeChat/releases)

## Get started

1. Install the official WeChat 4.x desktop app and sign in to your primary account through its regular shortcut.
2. Download `DualWeChat-Windows-v*.zip`, extract all files into a dedicated folder and open `DualWeChat Manager.exe`.
3. Choose **打开副号**. In the new sign-in window, choose **切换账号** and scan the code with your second account. You can also add a per-user Start menu entry using the manager. Keep both executables together for portable use.

If both instances were started outside DualWeChat, fully quit the second instance from the tray and open it through DualWeChat to apply the custom icon. Use the official client to sign in.

## Manager tabs

| Tab | What it does |
| --- | --- |
| 安装与更新 | Check the local WeChat version and install, update or reinstall the secondary launcher. WeChat manages its own app updates. |
| 图标主题 | Choose one of ten themes, tint it, restore the original icon or import a square PNG, ICO or PNG-based ICNS. Choose **保存并应用** to immediately change the running window’s taskbar icon. Pinned shortcuts and tray icons retain their usual artwork. |
| 数据与卸载 | View the selected account folder, back up or restore it, or remove the installed Start menu entry. Uninstall keeps the portable files, personal data, themes and backups. |

## Back up and restore

Check your storage path in WeChat settings, then select the second account’s folder inside `xwechat_files`. Fully quit **all** WeChat instances from the tray. Backups are stored under `%LOCALAPPDATA%\DualLaunchers\DualWeChat\Backups`. Restore verifies the selected backup and saves a copy of existing data before replacing the account folder. Keep backups private since they are unencrypted and can include messages and attachments. WeChat still manages sign-in and any account keys.

## Build and test

Use Windows PowerShell 5.1 and .NET Framework 4.8. The build uses the theme artwork in the root `assets` folder.

```powershell
Set-Location windows
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\build.ps1
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\test.ps1
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\package.ps1
```

The last command tests the build and packages the two unsigned EXEs in `dist` with a separate SHA-256 checksum.

This project uses [CC BY-NC 4.0](../LICENSE). See [Commercial Licensing](../COMMERCIAL.md). WeChat artwork belongs to Tencent.
