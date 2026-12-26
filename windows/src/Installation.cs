using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text;

// Only three fixed paths participate in installation. The receipt contains no
// paths, so it cannot redirect an update or removal to profile/backup files.
internal sealed class Installation
{
    private const string Product = "DualWeChat";
    private const string AppId = "Local.DualWeChat.Second";
    private const string Format = "DualWeChat launcher v1";
    private readonly string receipt, shortcut;
    internal string LauncherPath { get; private set; }

    internal Installation(string installDir, string programsDir)
    {
        LauncherPath = Path.Combine(Path.GetFullPath(installDir), Product + ".exe");
        receipt = Path.Combine(Path.GetFullPath(installDir), Product + ".install");
        shortcut = Path.Combine(Path.GetFullPath(programsDir), Product + ".lnk");
    }

    private static Stream Embedded()
    {
        Stream file = Assembly.GetExecutingAssembly().GetManifestResourceStream(Product + ".launcher.exe");
        if (file == null) throw new InvalidDataException("管理器缺少内置启动器，请重新构建。");
        return file;
    }

    private static string Digest(Stream data)
    {
        using (data)
        using (var hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(data)).Replace("-", "");
    }

    private static readonly Lazy<string> Expected = new Lazy<string>(() => Digest(Embedded()));

    private static bool RegularFile(string path)
    {
        return File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0;
    }

    // Line two records the official Weixin.exe version observed at install time.
    // Line three identifies the launcher deployed by that build of the manager.
    private string[] Receipt()
    {
        if (!RegularFile(receipt) || new FileInfo(receipt).Length > 512) return null;
        string[] lines = File.ReadAllLines(receipt);
        Version version;
        return lines.Length == 3 && lines[0] == Format && Version.TryParse(lines[1], out version)
            && lines[2].Length == 64 && Array.TrueForAll(lines[2].ToCharArray(), Uri.IsHexDigit) ? lines : null;
    }

    internal string InstalledVersion
    {
        get { string[] record = Receipt(); return record == null ? null : record[1]; }
    }

    internal bool Installed { get { return InstalledVersion != null; } }

    internal bool NeedsRepair
    {
        get
        {
            string[] record = Receipt();
            return record != null && (record[2] != Expected.Value || !MatchesLauncher(record) || !OwnLink(shortcut));
        }
    }

    private bool MatchesLauncher(string[] record)
    {
        return RegularFile(LauncherPath) && Digest(File.OpenRead(LauncherPath)) == record[2];
    }

    private void VerifyOwnership()
    {
        string[] record = Receipt();
        if (record == null && File.Exists(receipt))
            throw new InvalidDataException("无法验证安装记录，已保留原文件。请检查 " + receipt);
        if (File.Exists(LauncherPath) && (record == null || !MatchesLauncher(record)))
            throw new IOException("同名程序不属于这次安装或内容已更改。请先移走该文件再重试。" +
                Environment.NewLine + LauncherPath);
        if (File.Exists(shortcut) && (record == null || !OwnLink(shortcut)))
            throw new IOException("同名快捷方式的归属无法确认。请先将它改名再重试。" +
                Environment.NewLine + shortcut);
    }

    internal void Install(string officialVersion)
    {
        Version version;
        if (!Version.TryParse(officialVersion, out version))
            throw new ArgumentException("无法确定微信桌面版的版本号。", "officialVersion");
        var binary = new Change(LauncherPath);
        var link = new Change(shortcut);
        var metadata = new Change(receipt);
        VerifyOwnership();
        Directory.CreateDirectory(Path.GetDirectoryName(LauncherPath));
        Directory.CreateDirectory(Path.GetDirectoryName(shortcut));
        bool complete = false;
        try
        {
            using (Stream source = Embedded())
            using (Stream output = File.Open(binary.Temp, FileMode.CreateNew, FileAccess.Write))
                source.CopyTo(output);
            if (Digest(File.OpenRead(binary.Temp)) != Expected.Value)
                throw new InvalidDataException("写入的启动器未通过 SHA-256 校验。");
            File.WriteAllLines(metadata.Temp, new[] { Format, version.ToString(), Expected.Value });
            // Shell links can capture the destination file identity. Create
            // the link after publishing the verified EXE at its final path.
            binary.Publish();
            CreateLink(link.Temp);
            if (!OwnLink(link.Temp)) throw new IOException("无法验证开始菜单快捷方式。");
            link.Publish();
            metadata.Publish();
            if (NeedsRepair || InstalledVersion != version.ToString())
                throw new IOException("安装结果校验失败，正在恢复上一次安装。");
            complete = true;
        }
        finally
        {
            // A locked shortcut must not prevent restoring the executable.
            try { metadata.Finish(complete); }
            finally
            {
                try { link.Finish(complete); }
                finally { binary.Finish(complete); }
            }
        }
    }

    internal void Uninstall()
    {
        VerifyOwnership();
        if (!Installed) return;
        // Remove the receipt last so an interrupted uninstall can be retried.
        if (File.Exists(shortcut)) File.Delete(shortcut);
        if (File.Exists(LauncherPath)) File.Delete(LauncherPath);
        File.Delete(receipt);
    }

    // Each rename stays on the target volume even when the user's Start menu
    // has been redirected. Keep rollback files until all checks have passed.
    private sealed class Change
    {
        internal readonly string Temp;
        private readonly string target, backup;
        private bool published;

        internal Change(string path)
        {
            target = path;
            string prefix = Path.Combine(Path.GetDirectoryName(path), Guid.NewGuid().ToString("N"));
            Temp = prefix + Path.GetExtension(path);
            backup = File.Exists(path) ? prefix + ".bak" : null;
        }

        internal void Publish()
        {
            if (backup == null) File.Move(Temp, target);
            else File.Replace(Temp, target, backup);
            published = true;
        }

        internal void Finish(bool complete)
        {
            if (!published) { if (File.Exists(Temp)) File.Delete(Temp); return; }
            if (complete) { if (backup != null) File.Delete(backup); }
            else if (backup != null) File.Replace(backup, target, null);
            else File.Delete(target);
        }
    }

    // Use the native Shell Link property store so the Start menu has an
    // explicit application ID independent of the official WeChat client.
    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLink
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int count, IntPtr data, uint flags);
        void GetIDList(out IntPtr id);
        void SetIDList(IntPtr id);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int count);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int count);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int count);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out ushort key);
        void SetHotkey(ushort key);
        void GetShowCmd(out int cmd);
        void SetShowCmd(int cmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int count, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(IntPtr window, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct Key { internal Guid Group; internal uint Id; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Variant { internal ushort Type, R1, R2, R3; internal IntPtr Value, Extra; }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out Key key);
        void GetValue(ref Key key, out Variant value);
        void SetValue(ref Key key, ref Variant value);
        void Commit();
    }

    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref Variant value);
    private static readonly Key AppIdKey = new Key { Group = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };

    private void CreateLink(string path)
    {
        var link = (IShellLink)new ShellLink();
        try
        {
            link.SetPath(LauncherPath);
            link.SetWorkingDirectory(Path.GetDirectoryName(LauncherPath));
            link.SetDescription("打开微信副号");
            var store = (IPropertyStore)link;
            Key key = AppIdKey;
            var value = new Variant { Type = 31, Value = Marshal.StringToCoTaskMemUni(AppId) };
            try { store.SetValue(ref key, ref value); }
            finally { PropVariantClear(ref value); }
            store.Commit();
            ((IPersistFile)link).Save(path, true);
        }
        finally { Marshal.ReleaseComObject(link); }
    }

    private bool OwnLink(string path)
    {
        if (!RegularFile(path)) return false;
        var link = (IShellLink)new ShellLink();
        try
        {
            ((IPersistFile)link).Load(path, 0);
            var target = new StringBuilder(32768);
            var args = new StringBuilder(32768);
            link.GetPath(target, target.Capacity, IntPtr.Zero, 4); // SLGP_RAWPATH, never resolve or launch
            link.GetArguments(args, args.Capacity);
            if (args.Length != 0 || !String.Equals(target.ToString(), LauncherPath, StringComparison.OrdinalIgnoreCase))
                return false;
            Key key = AppIdKey;
            Variant value;
            ((IPropertyStore)link).GetValue(ref key, out value);
            try { return value.Type == 31 && Marshal.PtrToStringUni(value.Value) == AppId; }
            finally { PropVariantClear(ref value); }
        }
        catch (COMException) { return false; }
        finally { Marshal.ReleaseComObject(link); }
    }
}
