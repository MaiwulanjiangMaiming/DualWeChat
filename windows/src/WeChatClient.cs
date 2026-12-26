using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

internal sealed class WeChatClient
{
    internal string Executable, VersionName;
    internal Bitmap OfficialArt()
    {
        using (var icon = Icon.ExtractAssociatedIcon(Executable))
        {
            if (icon == null) throw new InvalidOperationException("未能提取官方微信图标。");
            return icon.ToBitmap();
        }
    }

    internal static WeChatClient Detect()
    {
        foreach (string exe in ClientCandidates())
        {
            try
            {
                var info = FileVersionInfo.GetVersionInfo(exe);
                string version = (info.ProductVersion ?? "").Replace(',', '.').Replace(" ", "");
                Version parsed;
                if (Version.TryParse(version, out parsed) && parsed.Major == 4)
                    return new WeChatClient { Executable = exe, VersionName = parsed.ToString() };
            }
            catch (IOException) { }
            catch (Win32Exception) { }
            catch (UnauthorizedAccessException) { }
        }
        return null;
    }

    internal static WeChatClient Require()
    {
        var client = Detect();
        if (client == null) throw new FileNotFoundException("找不到受支持的 Weixin.exe。请先安装微信 Windows 4.x 桌面版。");
        return client;
    }

    internal static int TryClientCount()
    {
        var client = Detect();
        return client == null ? 0 : ClientIds(client.Executable).Count;
    }

    internal static bool Running()
    {
        using (var previous = Previous()) return previous != null && !previous.HasExited;
    }

    internal static bool AnyRunning()
    {
        foreach (string name in new[] { "Weixin", "WeChat" })
        {
            var processes = Process.GetProcessesByName(name);
            try { if (processes.Length > 0) return true; }
            finally { foreach (var p in processes) p.Dispose(); }
        }
        return false;
    }

    internal static void RequireClosed()
    {
        if (AnyRunning()) throw new InvalidOperationException("请从系统托盘完全退出所有微信实例，再进行备份或恢复。");
    }

    private const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Weixin";

    internal static string InstalledExe(string folder)
    {
        if (String.IsNullOrWhiteSpace(folder)) return null;
        folder = Environment.ExpandEnvironmentVariables(folder.Trim().Trim('"'));
        if (!Path.IsPathRooted(folder)) return null;
        string exe = Path.Combine(folder, "Weixin.exe");
        return File.Exists(exe) ? exe : null;
    }

    private static IEnumerable<string> ClientCandidates()
    {
        // The installer can register a custom directory, including on another drive.
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        using (RegistryKey root = RegistryKey.OpenBaseKey(hive, view))
        using (RegistryKey key = root.OpenSubKey(Uninstall))
        {
            if (key == null) continue;
            string path = InstalledExe(key.GetValue("InstallLocation") as string);
            if (path != null) yield return path;
        }
        foreach (var folder in new[] { Environment.SpecialFolder.ProgramFiles,
                     Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData })
        {
            string path = InstalledExe(Path.Combine(Environment.GetFolderPath(folder), @"Tencent\Weixin"));
            if (path != null) yield return path;
        }
    }

    // One account can have several Weixin.exe helper processes. Count only
    // roots from this installation and Windows session, including tray clients.
    internal static List<int> RootIds(Dictionary<int, int> parents)
    {
        return new List<int>(parents.Keys).FindAll(id => !parents.ContainsKey(parents[id]));
    }

    // PROCESSENTRY32W. Use the read-only Windows process list instead of
    // counting windows, which disappear when a client is sent to the tray.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size, Usage;
        public int Id;
        public UIntPtr Heap;
        public uint Module, Threads;
        public int Parent, Priority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags, uint id);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Process32First(SafeFileHandle snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Process32Next(SafeFileHandle snapshot, ref ProcessEntry entry);

    internal static List<int> ClientIds(string exe)
    {
        var parents = new Dictionary<int, int>();
        int session;
        using (var current = Process.GetCurrentProcess()) session = current.SessionId;
        using (var snapshot = CreateToolhelp32Snapshot(2, 0)) // TH32CS_SNAPPROCESS
        {
            var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf(typeof(ProcessEntry)) };
            if (snapshot.IsInvalid || !Process32First(snapshot, ref entry))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            do
            {
                if (!String.Equals(entry.Name, "Weixin.exe", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    using (var process = Process.GetProcessById(entry.Id))
                    {
                        if (process.SessionId == session &&
                            String.Equals(exe, process.MainModule.FileName, StringComparison.OrdinalIgnoreCase))
                            parents[entry.Id] = entry.Parent;
                    }
                }
                catch (ArgumentException) { } // Exited between snapshot and lookup.
                catch (InvalidOperationException) { }
                catch (Win32Exception) { } // A helper may restrict access.
            } while (Process32Next(snapshot, ref entry));
        }
        return RootIds(parents);
    }

    // Remember exactly the process created for the secondary window. A PID by
    // itself can be recycled, so also match the creation time and login session.
    private static string Marker()
    {
        using (var p = Process.GetCurrentProcess())
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DualLaunchers", "DualWeChat", "client-" + p.SessionId + ".txt");
    }

    internal static void Remember(Process target)
    {
        string file = Marker();
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, target.Id + " " + target.StartTime.ToFileTimeUtc());
    }

    internal static Process Previous()
    {
        string file = Marker();
        if (!File.Exists(file)) return null;
        string[] saved = File.ReadAllText(file).Split(' ');
        int pid;
        long created;
        if (saved.Length != 2 || !Int32.TryParse(saved[0], out pid) ||
            !Int64.TryParse(saved[1], out created)) return null;
        Process found;
        try { found = Process.GetProcessById(pid); }
        catch (ArgumentException) { return null; }
        using (var current = Process.GetCurrentProcess())
        {
            if (found.SessionId == current.SessionId &&
                String.Equals(found.ProcessName, "Weixin", StringComparison.OrdinalIgnoreCase) &&
                found.StartTime.ToFileTimeUtc() == created) return found;
        }
        found.Dispose();
        return null;
    }


    // Launchers and backup operations share this lock across Windows sessions.
    internal sealed class Guard : IDisposable
    {
        private readonly Mutex mutex;
        internal Guard()
        {
            string sid;
            using (var identity = WindowsIdentity.GetCurrent()) sid = identity.User.Value;
            mutex = new Mutex(false, @"Global\DualWeChat.Data." + sid);
            try
            {
                if (!mutex.WaitOne(0)) throw new IOException("微信启动器正在处理另一项操作，请稍后再试。");
            }
            catch (AbandonedMutexException) { }
            catch { mutex.Dispose(); throw; }
        }
        public void Dispose() { mutex.ReleaseMutex(); mutex.Dispose(); }
    }
}
