# DualWeChat

Use two WeChat accounts side by side on macOS or Windows, with a custom icon for the second account.

[简体中文](README.md) · [Quick start](#quick-start) · [Icon themes](#icon-themes) · [Data management](#data-management)

## Quick start

| Platform | Get started |
| --- | --- |
| Windows | [Download the portable ZIP](https://github.com/MaiwulanjiangMaiming/DualWeChat/releases/download/windows-v3.0.0/DualWeChat-Windows-v3.0.0.zip) · [Windows guide](windows/README_EN.md) |
| macOS | [Build from source](#macos-setup) · [Icon themes](#icon-themes) |

On **Windows**, sign in to the primary account in the official WeChat app. Extract the release ZIP and open `DualWeChat Manager.exe`. The manager uses native multi-account support in WeChat 4.x and updates the second account’s taskbar icon while it runs.

The first Windows portable build is an unsigned preview tested on Windows 11. The Windows interface is in Simplified Chinese.

## macOS setup

The manager requires macOS 14 or later and the official `WeChat.app` in `/Applications`. Building from source also requires the Xcode Command Line Tools.

```bash
git clone https://github.com/MaiwulanjiangMaiming/DualWeChat.git
cd DualWeChat
./manager/build.sh
```

Open **DualWeChat Manager** from `~/Applications` in Finder. Use the install section to create the copy, then sign in to each app.

The manager checks the locally installed version of the official app while its window is open. Use the update button after updating the official app.

On macOS 12 or 13, use the command-line installer. Run `./setup.sh` to install or `./update.sh` to check and update your copy. Run `./setup.sh --help` for options.

## Icon themes

![Ten DualWeChat icon themes](assets/manager-themes.png)

Use the icon section to choose a theme, import a square PNG or ICNS file, or restore the official artwork. The macOS manager restarts the copy when needed. Windows updates the icon live and also accepts ICO.

## Data management

The macOS copy uses its own sandbox container through a separate bundle identifier. On Windows, choose the second account’s data folder and fully quit both accounts before backing up or restoring. Backups can include chat history and attachments.

The data section offers backup, restore, and uninstall. On macOS, uninstall moves the copy to the Trash. On Windows, uninstall removes the optional Start menu entry and its launcher. Both preserve local data. The repository contains project source and theme assets.

## Licensing

The project uses [CC BY-NC 4.0](LICENSE). See [COMMERCIAL.md](COMMERCIAL.md) for commercial use.

Inspired by [CLOUDUH/dual-wechat](https://github.com/CLOUDUH/dual-wechat). Tencent owns the WeChat icon. See [CONTRIBUTING.md](CONTRIBUTING.md) to contribute.
