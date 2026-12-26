# DualWeChat

在 macOS 或 Windows 上同时使用两个微信账号，为副号选择独立的应用图标。

[English](README_EN.md) · [快速开始](#快速开始) · [图标主题](#图标主题) · [数据管理](#数据管理)

## 快速开始

| 平台 | 开始使用 |
| --- | --- |
| Windows | [下载便携包](https://github.com/MaiwulanjiangMaiming/DualWeChat/releases/download/windows-v3.0.0/DualWeChat-Windows-v3.0.0.zip) · [使用说明](windows/README.md) |
| macOS | [从源码安装](#macos-安装) · [图标主题](#图标主题) |

在 Windows 上先登录官方微信主号，解压发布包后打开 `DualWeChat Manager.exe`。管理器使用微信 4.x 的原生多账号，并支持独立任务栏图标和实时换色。

首个 Windows 便携包为预览版，已在 Windows 11 上测试。程序未签名。

## macOS 安装

管理器需要 macOS 14 或更高版本。请先将官方 `WeChat.app` 安装到 `/Applications`。从源码构建还需要 Xcode 命令行工具。

```bash
git clone https://github.com/MaiwulanjiangMaiming/DualWeChat.git
cd DualWeChat
./manager/build.sh
```

在 Finder 的 `~/Applications` 中双击 **DualWeChat Manager**，点击「安装副本」。完成后分别在原版和副本中登录。

管理器打开时会检测本机的官方应用版本。官方应用更新后，在管理器里点击「更新副本」即可。

macOS 12 或 13 可使用命令行安装。运行 `./setup.sh` 安装，运行 `./update.sh` 检查并更新副本。查看可用选项请运行 `./setup.sh --help`。

## 图标主题

![DualWeChat 的十款图标主题](assets/manager-themes.png)

在「图标主题」选一款配色，也可以导入正方形 PNG 或 ICNS，或恢复原版图标。macOS 管理器会按需重启副本。Windows 会实时换色，并支持导入 ICO。

## 数据管理

macOS 副本通过独立的 Bundle ID 使用自己的沙盒数据容器。Windows 版按用户选择的微信账号目录进行备份和恢复。操作前需退出所有微信实例，备份可能包含聊天记录和附件。

「数据与卸载」提供备份、恢复和卸载。macOS 卸载会将副本移到废纸篓，Windows 卸载会移除已安装的副号启动器和开始菜单入口。两个平台都保留本地数据。仓库提供工具源码和主题素材。

## 授权

项目采用 [CC BY-NC 4.0](LICENSE)。商业用途见 [COMMERCIAL.md](COMMERCIAL.md)。

项目灵感来自 [CLOUDUH/dual-wechat](https://github.com/CLOUDUH/dual-wechat)。微信图标版权归腾讯所有。贡献方式见 [CONTRIBUTING.md](CONTRIBUTING.md)。
