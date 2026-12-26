using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

[assembly: AssemblyTitle("DualWeChat")]
[assembly: AssemblyDescription("微信原生多账号启动器")]

internal static partial class Launcher
{
    private const string Title = "DualWeChat";
    private const string ClientName = "Weixin";
    internal static string InstalledExe(string folder) { return WeChatClient.InstalledExe(folder); }
    internal static List<int> RootIds(Dictionary<int, int> parents) { return WeChatClient.RootIds(parents); }
    private static List<int> ClientIds(string exe) { return WeChatClient.ClientIds(exe); }

    private static ProcessStartInfo Prepare()
    {
        string exe = WeChatClient.Require().Executable;
        return new ProcessStartInfo(exe) {
            UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)
        };
    }

    private static string Describe(ProcessStartInfo start)
    {
        return "微信版本  " + FileVersionInfo.GetVersionInfo(start.FileName).ProductVersion +
            Environment.NewLine + "当前会话中的微信实例数  " + ClientIds(start.FileName).Count;
    }

    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);

    private static void ActivateLatest(List<int> ids)
    {
        IntPtr window = IntPtr.Zero;
        DateTime latest = DateTime.MinValue;
        foreach (int id in ids)
        {
            try
            {
                using (var process = Process.GetProcessById(id))
                {
                    if (process.StartTime <= latest) continue;
                    latest = process.StartTime;
                    window = process.MainWindowHandle;
                }
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
        }
        if (window == IntPtr.Zero)
        {
            MessageBox.Show("请从任务栏右侧的托盘图标打开微信。", Title);
            return;
        }
        if (IsIconic(window)) ShowWindowAsync(window, 9); // SW_RESTORE
        SetForegroundWindow(window);
    }

    private static Process Launch(ProcessStartInfo start)
    {
        List<int> ids = ClientIds(start.FileName);
        foreach (int id in ids)
        {
            if (!Taskbar.Watching(Title, id, false)) continue;
            ActivateLatest(new List<int> { id });
            return null;
        }
        Process previous = WeChatClient.Previous();
        if (previous != null)
        {
            if (ids.Contains(previous.Id))
            {
                ActivateLatest(new List<int> { previous.Id });
                return previous;
            }
            previous.Dispose();
        }
        if (ids.Count >= 2)
        {
            ActivateLatest(ids);
            // Ambiguous ownership: never retag an existing login on a guess.
            return null;
        }
        if (ids.Count == 0)
            throw new InvalidOperationException("请先打开官方微信、登录主号并保持在线，再通过 DualWeChat 打开副号。");
        // Exactly one normal invocation. The official client controls login.
        Process client = StartClient(start);
        if (!client.WaitForExit(1100)) return client;
        using (client)
        {
            if (client.ExitCode != 0)
                throw new InvalidOperationException("微信启动失败，退出码 " + client.ExitCode + "。");
            List<int> added = ClientIds(start.FileName).FindAll(id => !ids.Contains(id));
            if (added.Count == 1) return Process.GetProcessById(added[0]);
            if (ids.Count == 1 && added.Count == 0)
                MessageBox.Show("未检测到第二个微信进程。如果没有出现新登录窗口，请确认主号已登录，并检查微信是否支持账号多开。", Title);
        }
        return null;
    }
}
