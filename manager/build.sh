#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"

destination_dir="${1:-$HOME/Applications}"
mkdir -p "$destination_dir"
destination_dir="$(cd "$destination_dir" && pwd -P)"
stage=$(mktemp -d "$destination_dir/.manager.XXXXXXXX")
trap 'rm -rf -- "$stage"' EXIT

if [[ -f ../launch.m ]]; then
    product=DualChatGPT
    flag=CHATGPT
    artwork=indigo
else
    product=DualWeChat
    flag=WECHAT
    artwork=aurora
fi
name="$product Manager"
app="$stage/$name.app"
destination="$destination_dir/$name.app"
contents="$app/Contents"
mkdir -p "$contents/MacOS" "$contents/Resources"
cat > "$contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<plist version="1.0"><dict>
<key>CFBundleExecutable</key><string>Manager</string>
<key>CFBundleIdentifier</key><string>local.$product.manager</string>
<key>CFBundleName</key><string>$name</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>1.6</string>
<key>CFBundleVersion</key><string>7</string>
<key>CFBundleIconFile</key><string>Manager.icns</string>
<key>LSMinimumSystemVersion</key><string>14.0</string>
</dict></plist>
PLIST

sources=(Installer.swift Manager.swift)
if [[ "$product" == DualChatGPT ]]; then
    cp ../icons/*.png ../projects.py "$contents/Resources/"
    xcrun clang -fobjc-arc -Wall -Wextra -Werror -framework Foundation ../launch.m -o "$contents/MacOS/DualCodex"
    sources+=(../DockIcon.swift ../DockPin.swift)
else
    for file in ../assets/icon-*.png; do
        cp "$file" "$contents/Resources/${file##*/icon-}"
    done
fi
bash ../package_icon.sh "$contents/Resources/$artwork.png" "$contents/Resources/Manager.icns"
xcrun swiftc -D "$flag" -O "${sources[@]}" -o "$contents/MacOS/Manager"
codesign --force --sign - "$app"
codesign --verify --deep --strict "$app"
if [[ -e "$destination" || -L "$destination" ]]; then
    /usr/bin/swift - "$app" "$destination" "local.$product.manager" <<'SWIFT'
import AppKit
let args = CommandLine.arguments
let destination = URL(fileURLWithPath: args[2])
guard try destination.resourceValues(forKeys: [.isSymbolicLinkKey]).isSymbolicLink == false,
      Bundle(url: destination)?.bundleIdentifier == args[3],
      NSRunningApplication.runningApplications(withBundleIdentifier: args[3]).isEmpty,
      renamex_np(args[1], args[2], UInt32(RENAME_SWAP)) == 0 else {
    print("请关闭管理器并检查安装位置。")
    exit(1)
}
SWIFT
else
    mv -n "$app" "$destination"
    [[ ! -e "$app" ]] || exit 1
fi
echo "$destination"
