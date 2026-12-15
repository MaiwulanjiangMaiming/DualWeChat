import Combine
import SwiftUI
import UniformTypeIdentifiers

@main
struct Manager: App {
    var body: some Scene {
        Window("\(product) 管理器", id: "main") {
            Dashboard()
        }.windowResizability(.contentSize)
    }
}

struct Entry: Identifiable, Decodable {
    let id: String
    let name: String
    let detail: String
    let kind: String
}

enum Page: String, CaseIterable {
    case install = "安装与更新"
    case icons = "图标主题"
    #if !WECHAT
    case projects = "项目同步"
    #endif
    case data = "数据与卸载"

    var symbol: String {
        switch self {
        case .install: return "arrow.down.app"
        case .icons: return "paintpalette"
        #if !WECHAT
        case .projects: return "folder.badge.plus"
        #endif
        case .data: return "externaldrive"
        }
    }
}

#if !WECHAT
func projectCommand(_ arguments: [String]) throws -> Data {
    guard let script = Bundle.main.url(forResource: "projects", withExtension: "py") else {
        throw InstallError("缺少项目同步组件。")
    }
    let command = Process()
    command.executableURL = URL(fileURLWithPath: "/usr/bin/python3")
    command.arguments = ["-I", script.path] + arguments
    let output = Pipe()
    command.standardOutput = output
    command.standardError = output
    try command.run()
    let result = output.fileHandleForReading.readDataToEndOfFile()
    command.waitUntilExit()
    guard command.terminationStatus == 0 else { throw InstallError(String(decoding: result, as: UTF8.self)) }
    return result
}
#endif

struct Dashboard: View {
    @State private var page = Page.install
    @State private var installed = ""
    @State private var available = ""
    @State private var busy = false
    @State private var notice = ""
    @State private var failure = ""
    @State private var theme = "keep"
    @State private var custom: NSImage?
    @State private var backups: [URL] = []
    @State private var chosenBackup: URL?
    @State private var entries: [Entry] = []
    @State private var selection: Set<String> = []
    @State private var confirmation = ""
    @State private var running = false
    @State private var currentTheme = ""
    @State private var currentIcon = NSImage()
    private let clock = Timer.publish(every: 30, on: .main, in: .common).autoconnect()
    private var missing: Bool { installed == "未安装" }
    private var upgrade: Bool { !missing && available != "未安装" && available != installed }

    func refresh() {
        let target = applicationURL()
        installed = version(target)
        available = version(original)
        if missing && theme == "keep" { theme = themes[0].0 }
        running = !runningCopies.isEmpty
        currentIcon = installedIcon(at: missing ? original : target)
        currentTheme = (try? plist(target)["DualIconTheme"] as? String) ?? ""
        backups = (try? fm.contentsOfDirectory(at: archives, includingPropertiesForKeys: [.isDirectoryKey],
                    options: .skipsHiddenFiles))?.filter { validBackup($0) }.sorted { $0.path > $1.path } ?? []
        if !backups.contains(where: { $0 == chosenBackup }) { chosenBackup = backups.first }
    }

    func image(_ key: String) -> NSImage {
        if key == "keep" { return currentIcon }
        if key == "original" { return NSWorkspace.shared.icon(forFile: original.path) }
        if key == "custom" { return custom ?? currentIcon }
        return Bundle.main.url(forResource: key, withExtension: "png").flatMap(NSImage.init(contentsOf:)) ?? currentIcon
    }

    func perform(_ title: String, action: @escaping () throws -> String) {
        busy = true
        notice = title
        DispatchQueue.global(qos: .userInitiated).async {
            let result = Result { try action() }
            DispatchQueue.main.async {
                busy = false
                notice = ""
                switch result {
                case .success(let message): notice = message
                case .failure(let error): failure = error.localizedDescription
                }
                refresh()
            }
        }
    }

    func rebuild() {
        let key = theme
        let icon = custom?.copy() as? NSImage
        let target = applicationURL()
        perform("正在构建副本并验证签名…") {
            try install(target: target, theme: key, custom: icon)
            DispatchQueue.main.async { theme = "keep" }
            return "\(product) 已安装，签名验证通过。"
        }
    }

    func applyIcon() {
        if missing { rebuild(); return }
        let copies = runningCopies
        if !copies.isEmpty {
            let dialog = NSAlert()
            dialog.messageText = "退出并更换 \(product) 图标？"
            dialog.informativeText = "请先保存工作，等待进行中的任务结束。换好图标后会重新打开副本。"
            dialog.addButton(withTitle: "退出、更换并重开")
            dialog.addButton(withTitle: "取消")
            guard dialog.runModal() == .alertFirstButtonReturn else { return }

        }
        let target = applicationURL()
        let key = theme
        let icon = custom?.copy() as? NSImage
        perform("正在准备图标并验证签名…") {
            var requestedExit = false
            defer {
                if requestedExit && runningCopies.isEmpty {
                    DispatchQueue.main.async {
                        if !NSWorkspace.shared.open(target) {
                            failure = "请手动重新打开副本。"
                        }
                    }
                }
            }
            try install(target: target, theme: key, custom: icon, iconOnly: true) {
                guard !copies.isEmpty else { return }
                DispatchQueue.main.sync {
                    notice = "已完成校验，正在重启副本…"
                    for app in copies where !app.isTerminated {
                        if app.terminate() { requestedExit = true }
                    }
                }
                for _ in 0..<100 {
                    if runningCopies.isEmpty { break }
                    Thread.sleep(forTimeInterval: 0.2)
                }
                try requireClosed()
            }
            DispatchQueue.main.async { theme = "keep" }
            return "图标已更换，签名校验通过。"
        }
    }

    func chooseIcon() {
        let picker = NSOpenPanel()
        picker.allowedContentTypes = [.png, .icns]
        guard picker.runModal() == .OK, let file = picker.url else { return }
        guard let bitmap = NSImage(contentsOf: file), bitmap.isValid, bitmap.size.width == bitmap.size.height else {
            failure = "请选择正方形 PNG 或 ICNS。"
            return
        }
        custom = bitmap
        theme = "custom"
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 18) {
            HStack(spacing: 16) {
                Image(nsImage: image(theme)).resizable().frame(width: 76, height: 76)
                VStack(alignment: .leading, spacing: 5) {
                    Text(product).font(.system(size: 24, weight: .semibold))
                    Label(missing ? "待安装" : upgrade ? "可更新" : "已安装 · " + installed,
                          systemImage: upgrade ? "arrow.up.circle.fill" : missing ? "circle" : "checkmark.circle.fill")
                        .foregroundStyle(upgrade ? Color.orange : Color.secondary)
                }
                Spacer()
                Button("打开副本") {
                    if !NSWorkspace.shared.open(applicationURL()) { failure = "启动失败，请检查副本。" }
                }.disabled(missing)
            }
            Picker("功能", selection: $page) {
                ForEach(Page.allCases, id: \.self) { item in
                    Label(item.rawValue, systemImage: item.symbol).tag(item)
                }
            }.labelsHidden().pickerStyle(.segmented)
            Group {
                switch page {
                case .install: overview
                case .icons: palette
                #if !WECHAT
                case .projects: projectPicker
                #endif
                case .data: storage
                }
            }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
            Divider()
            HStack {
                if busy { ProgressView().controlSize(.small) }
                Text(notice.isEmpty ? hint : notice)
                    .font(.callout).foregroundStyle(.secondary).lineLimit(2)
                Spacer()
            }.frame(height: 36)
        }
        .padding(26).frame(width: 620, height: 560)
        .disabled(busy)
        .onAppear { refresh() }
        .onReceive(clock) { _ in if !busy { refresh() } }
        .onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in
            if !busy { refresh() }
        }
        .onReceive(NSWorkspace.shared.notificationCenter.publisher(for: NSWorkspace.didTerminateApplicationNotification)) { _ in
            running = !runningCopies.isEmpty
        }
        .onReceive(NSWorkspace.shared.notificationCenter.publisher(for: NSWorkspace.didLaunchApplicationNotification)) { _ in
            running = !runningCopies.isEmpty
        }
        .onChange(of: page) { notice = "" }
        .onChange(of: theme) { if theme != "keep" { notice = "" } }
        .alert("操作未完成", isPresented: Binding(get: { !failure.isEmpty }, set: { _ in failure = "" })) {
            Button("好") { failure = "" }
        } message: { Text(failure) }
        .confirmationDialog(confirmation, isPresented: Binding(get: { !confirmation.isEmpty },
                            set: { if !$0 { confirmation = "" } }), titleVisibility: .visible) {
            if confirmation.hasPrefix("卸载") {
                Button("移到废纸篓", role: .destructive) {
                    perform("正在卸载…") {
                        try uninstall(applicationURL())
                        return "已卸载。重新安装即可继续使用原数据。"
                    }
                }
            } else if let backup = chosenBackup {
                Button("备份当前数据并恢复", role: .destructive) {
                    perform("正在恢复…") {
                        try restore(backup)
                        return "已恢复所选备份。"
                    }
                }
            }
            Button("取消", role: .cancel) {}
        }
    }

    var overview: some View {
        VStack(alignment: .leading, spacing: 16) {
            GroupBox {
                VStack(spacing: 14) {
                    LabeledContent("官方版本", value: available)
                    LabeledContent("副本版本", value: installed)
                    Divider()
                    LabeledContent("安装位置", value: applicationURL().path.replacingOccurrences(of: home.path, with: "~"))
                }.padding(12)
            }
            Text("打开管理器时自动检查本机官方版本，窗口打开期间每 30 秒复查。更新副本会沿用当前图标，除非你选择了新主题。")
                .foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
            if available == "未安装" { Text("请先安装 \(original.lastPathComponent)。").foregroundStyle(.orange) }
            Spacer()
            HStack {
                Button("检查更新") { refresh(); notice = "已重新读取本机版本。" }
                Spacer()
                Button("选择图标") { page = .icons }
                Button(missing ? "安装副本" : upgrade ? "更新副本" : "重新安装", action: rebuild)
                    .buttonStyle(.borderedProminent).disabled(available == "未安装")
            }
        }
    }

    var hint: String {
        if page == .icons && !missing {
            if running { return "副本运行中。确认后会退出副本，换好图标再自动打开。" }
            return "选择主题或导入图片，点击“应用图标”即可更换。"
        }
        return running ? "更改副本前，请用 ⌘Q 退出 \(product)。" : ""
    }

    var palette: some View {
        VStack {
            LazyVGrid(columns: Array(repeating: GridItem(.flexible()), count: 5), spacing: 8) {
                ForEach(themes, id: \.0) { key, name in
                    Button { theme = key; notice = "" } label: {
                        VStack(spacing: 4) {
                            Image(nsImage: image(key)).resizable().frame(width: 72, height: 72)
                            Text(currentTheme == key ? name + " · 当前" : name).font(.callout)
                        }.frame(width: 98, height: 108)
                            .background(theme == key ? Color.accentColor.opacity(0.14) : .clear, in: RoundedRectangle(cornerRadius: 14))
                            .overlay(RoundedRectangle(cornerRadius: 14).stroke(theme == key ? Color.accentColor : .clear, lineWidth: 2))
                            .contentShape(Rectangle())
                    }.buttonStyle(.plain)
                }
            }
            Spacer()
            HStack {
                Button("导入图片…", action: chooseIcon)
                Button("原版图标") { theme = "original" }
                if !missing { Button("沿用当前") { theme = "keep" } }
                Spacer()
                Button(missing ? "安装副本" : running ? "重启并换图标…" : "应用图标", action: applyIcon)
                    .buttonStyle(.borderedProminent)
                    .disabled(theme == "keep" || ((missing || theme == "original") && available == "未安装"))
            }
        }
    }

    var storage: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text("本机备份").font(.headline)
            #if WECHAT
            Text("备份副本容器的 Documents 文件夹。恢复时会先备份现有内容。")
            #else
            Text("备份包含副本的登录数据、Codex 历史和桌面设置。项目源文件另存于原位置。")
            #endif
            HStack {
                Button("创建备份") {
                    perform("正在创建本机备份…") {
                        let saved = try snapshot()
                        DispatchQueue.main.async { chosenBackup = saved }
                        return "已备份至本机。"
                    }
                }.disabled(!fm.fileExists(atPath: container.path))
                Button("查看数据") { NSWorkspace.shared.activateFileViewerSelecting([container]) }
                Button("查看备份") { NSWorkspace.shared.open(archives) }.disabled(backups.isEmpty)
            }
            HStack {
                Picker("恢复至", selection: $chosenBackup) {
                    if backups.isEmpty { Text("暂无备份").tag(nil as URL?) }
                    ForEach(backups, id: \.self) { Text($0.lastPathComponent).tag(Optional($0)) }
                }
                Button("恢复…") { confirmation = "恢复将替换当前数据，并先保存一份备份。" }.disabled(chosenBackup == nil)
            }
            Spacer()
            Divider()
            HStack {
                Text("卸载后保留账号数据和本机备份。").foregroundStyle(.secondary)
                Spacer()
                Button("卸载副本…", role: .destructive) { confirmation = "卸载 \(product) 并保留数据？" }.disabled(missing)
            }
        }
    }

    #if !WECHAT
    var projectPicker: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("从官方 ChatGPT 合并到副本，保留已有项目。远程主机需先在副本中连接。").font(.callout)
            List {
                ForEach(["本地项目", "远程项目", "分类"], id: \.self) { kind in
                    let items = entries.filter { $0.kind == kind }
                    Section {
                        ForEach(items) { item in
                            Toggle(isOn: Binding(get: { selection.contains(item.id) }, set: { on in
                                if on { selection.insert(item.id) } else { selection.remove(item.id) }
                            })) {
                                VStack(alignment: .leading) {
                                    Text(item.name)
                                    Text(item.detail).font(.caption).foregroundStyle(.secondary).lineLimit(1).truncationMode(.middle)
                                }
                            }.toggleStyle(.checkbox).help(item.detail)
                        }
                    } header: {
                        HStack {
                            Text("\(kind) · \(items.count)")
                            Spacer()
                            Button("全选") { selection.formUnion(items.map(\.id)) }.buttonStyle(.plain)
                        }
                    }
                }
            }.clipShape(RoundedRectangle(cornerRadius: 10))
            HStack {
                Button("全选") { selection = Set(entries.map(\.id)) }
                Button("清空") { selection.removeAll() }
                Spacer()
                Button("同步所选 (\(selection.count))") {
                    let chosen = Array(selection)
                    perform("正在备份并合并项目…") {
                        try requireClosed()
                        _ = try snapshot()
                        try requireClosed()
                        return String(decoding: try projectCommand(["sync"] + chosen), as: UTF8.self)
                    }
                }.disabled(selection.isEmpty || missing).buttonStyle(.borderedProminent)
            }
        }.onAppear {
            do {
                entries = try JSONDecoder().decode([Entry].self, from: projectCommand(["list"]))
                selection.formIntersection(entries.map(\.id))
            } catch { failure = error.localizedDescription }
        }
    }
    #endif
}
