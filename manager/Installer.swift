import AppKit
import CoreServices

struct InstallError: LocalizedError {
    let message: String
    var errorDescription: String? { message }
    init(_ message: String) { self.message = message }
}

func run(_ executable: String, _ arguments: [String]) throws {
    let process = Process()
    process.executableURL = URL(fileURLWithPath: executable)
    process.arguments = arguments
    let diagnostics = Pipe()
    process.standardError = diagnostics
    process.standardOutput = FileHandle.nullDevice
    try process.run()
    let data = diagnostics.fileHandleForReading.readDataToEndOfFile()
    process.waitUntilExit()
    if process.terminationStatus != 0 {
        throw InstallError(String(decoding: data, as: UTF8.self).isEmpty ? "操作失败，\(executable)" : String(decoding: data, as: UTF8.self))
    }
}

func plist(_ app: URL) throws -> [String: Any] {
    let data = try Data(contentsOf: app.appendingPathComponent("Contents/Info.plist"))
    guard let info = try PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any] else {
        throw InstallError("无法读取应用信息。")
    }
    return info
}

func makeIcon(_ image: NSImage, in folder: URL, output: URL) throws {
    let set = folder.appendingPathComponent("Preview.iconset")
    try FileManager.default.createDirectory(at: set, withIntermediateDirectories: false)
    for size in [16, 32, 128, 256, 512] {
        for scale in [1, 2] {
            let pixels = size * scale
            guard let bitmap = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: pixels, pixelsHigh: pixels,
                bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
                colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0),
                let context = NSGraphicsContext(bitmapImageRep: bitmap) else { throw InstallError("无法绘制图标。") }
            NSGraphicsContext.saveGraphicsState()
            NSGraphicsContext.current = context
            context.imageInterpolation = .high
            image.draw(in: NSRect(x: 0, y: 0, width: pixels, height: pixels))
            NSGraphicsContext.restoreGraphicsState()
            let suffix = scale == 2 ? "@2x" : ""
            let file = set.appendingPathComponent("icon_\(size)x\(size)\(suffix).png")
            guard let png = bitmap.representation(using: .png, properties: [:]) else { throw InstallError("图标编码失败。") }
            try png.write(to: file)
        }
    }
    try run("/usr/bin/iconutil", ["-c", "icns", set.path, "-o", output.path])
}

let fm = FileManager.default
let home = fm.homeDirectoryForCurrentUser
#if WECHAT
let product = "DualWeChat"
let originalID = "com.tencent.xinWeChat"
let identifier = originalID + ".dual"
let original = URL(fileURLWithPath: "/Applications/WeChat.app")
let container = home.appendingPathComponent("Library/Containers/com.tencent.xinWeChat.dual/Data/Documents")
let themes = [("metal","金属黑"),("aurora","极光"),("neon","霓虹"),("lava","熔岩"),("matrix","矩阵"),
              ("sakura","樱花"),("ocean","深海"),("sunset","日落"),("grape","葡萄"),("crimson","绯红")]
let iconName = "AppIcon.icns"
#else
let product = "DualChatGPT"
let originalID = "com.openai.codex"
let identifier = "local.dualcodex.side"
let original = URL(fileURLWithPath: "/Applications/ChatGPT.app")
let container = home.appendingPathComponent("Library/Application Support/DualCodex")
let themes = [("teal","青绿"),("blue","深蓝"),("purple","紫罗兰"),("yellow","明黄"),("white","白色"),
              ("rose","玫红"),("mint","薄荷"),("orange","橙黄"),("indigo","靛蓝"),("red","朱红")]
let iconName = "DualCodex.icns"
#endif
let archives = home.appendingPathComponent("Library/Application Support/\(product) Manager/Backups")

func applicationURL() -> URL {
    let system = URL(fileURLWithPath: "/Applications/\(product).app")
    if fm.fileExists(atPath: system.path) { return system }
    return home.appendingPathComponent("Applications/\(product).app")
}

var runningCopies: [NSRunningApplication] {
    NSRunningApplication.runningApplications(withBundleIdentifier: identifier).filter { !$0.isTerminated }
}

func requireClosed() throws {
    guard runningCopies.isEmpty else {
        throw InstallError("请用 ⌘Q 退出 \(product)，再试一次。")
    }
}

func validate(_ url: URL, expected: String) throws {
    guard try plist(url)["CFBundleIdentifier"] as? String == expected,
          try url.resourceValues(forKeys: [.isSymbolicLinkKey]).isSymbolicLink != true else {
        throw InstallError("应用标识或路径不匹配，请检查 \(url.path)")
    }
}

func version(_ url: URL) -> String {
    guard let info = try? plist(url), let name = info["CFBundleShortVersionString"] as? String,
          let build = info["CFBundleVersion"] as? String else { return "未安装" }
    return "\(name) (\(build))"
}

func replace(_ staged: URL, at destination: URL, expected: NSNumber?) throws {
    try requireClosed()
    let inode = try? fm.attributesOfItem(atPath: destination.path)[.systemFileNumber] as? NSNumber
    guard inode == expected else { throw InstallError("目标已发生变化，请重新检查。") }
    let flags = expected == nil ? RENAME_EXCL : RENAME_SWAP
    guard renamex_np(staged.path, destination.path, UInt32(flags)) == 0 else {
        throw InstallError(String(cString: strerror(errno)))
    }
}

func clone(_ source: URL, at destination: URL) throws {
    try fm.createDirectory(at: destination.deletingLastPathComponent(), withIntermediateDirectories: true)
    try run("/bin/cp", ["-cR", source.path, destination.path])
}

func installedIcon(at target: URL) -> NSImage {
    if let info = try? plist(target), info["CFBundleIconName"] == nil,
       let file = info["CFBundleIconFile"] as? String,
       let image = NSImage(contentsOf: target.appendingPathComponent("Contents/Resources/" + file)) {
        return image
    }
    return NSWorkspace.shared.icon(forFile: target.path)
}

func install(target: URL, source: URL = original, theme: String, custom: NSImage?, iconOnly: Bool = false,
             beforeExchange: (() throws -> Void)? = nil) throws {
    if !iconOnly || beforeExchange == nil { try requireClosed() }
    if !iconOnly || theme == "original" { try validate(source, expected: originalID) }
    if iconOnly && theme == "keep" { throw InstallError("请先选择图标。") }
    let exists = fm.fileExists(atPath: target.path)
    if exists || iconOnly { try validate(target, expected: identifier) }
    let inode = try? fm.attributesOfItem(atPath: target.path)[.systemFileNumber] as? NSNumber
    let work = target.deletingLastPathComponent().appendingPathComponent(".dual-\(UUID())")
    try fm.createDirectory(at: work, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
    defer { try? fm.removeItem(at: work) }
    let app = work.appendingPathComponent(target.lastPathComponent)
    try clone(iconOnly ? target : source, at: app)
    let resources = app.appendingPathComponent("Contents/Resources")
    var info = try plist(app)
    if !iconOnly {
        info["CFBundleIdentifier"] = identifier
        info["CFBundleDisplayName"] = product
        info["CFBundleName"] = product
        for key in ["SUEnableAutomaticChecks","SUAllowsAutomaticUpdates","SUAutomaticallyUpdate"] {
            info[key] = false
        }
        #if WECHAT
        for locale in try fm.contentsOfDirectory(at: resources, includingPropertiesForKeys: nil) where locale.pathExtension == "lproj" {
            let file = locale.appendingPathComponent("InfoPlist.strings")
            guard let data = try? Data(contentsOf: file),
                  var names = try? PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any] else { continue }
            let keys = ["CFBundleName", "CFBundleDisplayName"].filter { names[$0] != nil }
            if keys.isEmpty { continue }
            for key in keys { names[key] = product }
            try PropertyListSerialization.data(fromPropertyList: names, format: .binary, options: 0).write(to: file, options: .atomic)
        }
        #else
        guard let launcher = Bundle.main.url(forAuxiliaryExecutable: "DualCodex") else { throw InstallError("缺少启动程序。") }
        try fm.copyItem(at: launcher, to: app.appendingPathComponent("Contents/MacOS/DualCodex"))
        info["CFBundleExecutable"] = "DualCodex"
        info["DualCodexHome"] = container.appendingPathComponent("codex").path
        info["DualCodexDesktopData"] = container.appendingPathComponent("desktop").path
        for key in ["CFBundleURLTypes","CFBundleDocumentTypes","CFBundleAlternateNames"] { info.removeValue(forKey: key) }
        #endif
    }
    let output = resources.appendingPathComponent(iconName)
    var themed = false
    if theme == "keep", exists {
        let previous = try plist(target)
        if previous["CFBundleIconName"] == nil {
            let saved = target.appendingPathComponent("Contents/Resources/\(iconName)")
            try Data(contentsOf: saved).write(to: output, options: .atomic)
            themed = true
        }
    } else if iconOnly && theme == "original" {
        let defaults = try plist(source)
        info["CFBundleIconName"] = defaults["CFBundleIconName"]
        info["CFBundleIconFile"] = defaults["CFBundleIconFile"]
        #if WECHAT
        let file = source.appendingPathComponent("Contents/Resources/" + iconName)
        try Data(contentsOf: file).write(to: output, options: .atomic)
        #else
        if fm.fileExists(atPath: output.path) { try fm.removeItem(at: output) }
        #endif
    } else if theme != "original" {
        let image = theme == "custom" ? custom : Bundle.main.url(forResource: theme, withExtension: "png").flatMap(NSImage.init(contentsOf:))
        guard let image = image else { throw InstallError("无法读取所选图标。") }
        try makeIcon(image, in: work, output: output)
        themed = true
    }
    if theme != "keep" { info["DualIconTheme"] = theme }
    else if exists { info["DualIconTheme"] = try plist(target)["DualIconTheme"] }
    if themed {
        guard NSImage(contentsOf: output)?.isValid == true else { throw InstallError("图标文件校验失败。") }
        info.removeValue(forKey: "CFBundleIconName")
        info["CFBundleIconFile"] = iconName
    }
    #if !WECHAT
    try configureDock(resources: resources, icon: themed ? output : nil, info: &info)
    #endif
    try PropertyListSerialization.data(fromPropertyList: info, format: .xml, options: 0)
        .write(to: app.appendingPathComponent("Contents/Info.plist"), options: .atomic)
    if iconOnly {
        try run("/usr/bin/codesign", ["--force","--sign","-",app.path])
    } else {
        #if WECHAT
        try run("/usr/bin/codesign", ["--force","--deep","--sign","-",app.path])
        #else
        try run("/usr/bin/codesign", ["--force","--sign","-",app.appendingPathComponent("Contents/MacOS/ChatGPT").path])
        try run("/usr/bin/codesign", ["--force","--sign","-",app.path])
        #endif
    }
    try run("/usr/bin/codesign", ["--verify","--deep","--strict",app.path])
    try validate(app, expected: identifier)
    #if !WECHAT
    for name in ["codex","desktop"] {
        try fm.createDirectory(at: container.appendingPathComponent(name), withIntermediateDirectories: true,
                               attributes: [.posixPermissions: 0o700])
    }
    #endif
    try fm.setAttributes([.modificationDate: Date()], ofItemAtPath: app.path)
    try beforeExchange?()
    try replace(app, at: target, expected: inode)
    LSRegisterURL(target as CFURL, true)
    NSWorkspace.shared.noteFileSystemChanged(target.path)
    #if !WECHAT
    try refreshDockPin(target, custom: themed)
    #endif
}

func snapshot(_ source: URL = container, into directory: URL = archives) throws -> URL {
    try requireClosed()
    guard try source.resourceValues(forKeys: [.isSymbolicLinkKey]).isSymbolicLink != true else {
        throw InstallError("数据目录是链接，无法备份。")
    }
    try fm.createDirectory(at: directory, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
    let temporary = directory.appendingPathComponent(".new-\(UUID())")
    defer { try? fm.removeItem(at: temporary) }
    try clone(source, at: temporary)
    try requireClosed()
    let date = DateFormatter()
    date.dateFormat = "yyyy-MM-dd HH.mm.ss"
    let result = directory.appendingPathComponent(date.string(from: Date()) + " " + UUID().uuidString.prefix(5))
    let stamp = directory.appendingPathComponent("." + result.lastPathComponent + ".backup")
    try Data(identifier.utf8).write(to: stamp, options: .atomic)
    try fm.moveItem(at: temporary, to: result)
    return result
}

func validBackup(_ url: URL, directory: URL = archives) -> Bool {
    let stamp = directory.appendingPathComponent("." + url.lastPathComponent + ".backup")
    guard let info = try? url.resourceValues(forKeys: [.isDirectoryKey, .isSymbolicLinkKey]),
          info.isDirectory == true, info.isSymbolicLink != true,
          url.deletingLastPathComponent().standardizedFileURL.path == directory.standardizedFileURL.path,
          (try? String(contentsOf: stamp, encoding: .utf8)) == identifier else { return false }
    return true
}

func uninstall(_ target: URL) throws {
    try requireClosed()
    try validate(target, expected: identifier)
    try fm.trashItem(at: target, resultingItemURL: nil)
}

func restore(_ backup: URL, destination: URL = container, directory: URL = archives) throws {
    try requireClosed()
    guard validBackup(backup, directory: directory) else {
        throw InstallError("请选择有效备份。")
    }
    let inode = try? fm.attributesOfItem(atPath: destination.path)[.systemFileNumber] as? NSNumber
    if inode != nil { _ = try snapshot(destination, into: directory) }
    let staging = destination.deletingLastPathComponent().appendingPathComponent(".restore-\(UUID())")
    defer { try? fm.removeItem(at: staging) }
    try clone(backup, at: staging)
    try replace(staging, at: destination, expected: inode)
}
