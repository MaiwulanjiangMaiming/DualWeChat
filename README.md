# DualWeChat

让两个微信账号在 macOS 上同时在线。

[English](README_EN.md) · [快速开始](#快速开始) · [图标主题](#图标主题) · [数据管理](#数据管理)

## 快速开始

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

在「图标主题」选一款配色，也可以导入正方形 PNG 或 ICNS，或恢复原版图标。应用图标后，管理器会按需重启副本。

## 数据管理

副本通过独立的 Bundle ID 使用自己的沙盒数据容器。

「数据与卸载」提供备份、恢复和卸载。卸载会将副本移到废纸篓，保留本地数据供重新安装时使用。管理器在本机读取并复制官方应用，仓库只提供工具源码和主题素材。

## 授权

项目采用 [CC BY-NC 4.0](LICENSE)。商业用途见 [COMMERCIAL.md](COMMERCIAL.md)。

项目灵感来自 [CLOUDUH/dual-wechat](https://github.com/CLOUDUH/dual-wechat)。微信图标版权归腾讯所有。贡献方式见 [CONTRIBUTING.md](CONTRIBUTING.md)。
