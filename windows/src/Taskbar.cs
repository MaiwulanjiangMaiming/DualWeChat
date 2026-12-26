using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// All changes belong to windows of the secondary process, never to the
// executable, a global class icon, Explorer settings or the primary instance.
internal sealed class Taskbar
{
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct Key
    {
        internal Guid Group;
        internal uint Id;
        internal Key(uint id)
        {
            Group = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");
            Id = id;
        }
    }

    // PROPVARIANT is 24 bytes on x64, 16 on x86.
    [StructLayout(LayoutKind.Sequential)]
    private struct Variant
    {
        internal ushort Type, Reserved1, Reserved2, Reserved3;
        internal IntPtr Value, Extra;
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount(out uint n);
        void GetAt(uint i, out Key key);
        void GetValue(ref Key key, out Variant value);
        void SetValue(ref Key key, ref Variant value);
        void Commit();
    }

    [DllImport("shell32.dll", PreserveSig = false)]
    private static extern void SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref Variant value);
    private delegate bool Visit(IntPtr hwnd, IntPtr unused);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Visit callback, IntPtr unused);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadImage(IntPtr module, string path, uint type, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeoutW(IntPtr hwnd, uint msg, IntPtr wp, IntPtr lp,
        uint flags, uint timeout, out IntPtr result);

    private const uint Command = 2, IconResource = 3, DisplayName = 4, AppId = 5;
    private const uint GetIcon = 0x7F, SetIcon = 0x80;
    private readonly Dictionary<IntPtr, WindowState> windows = new Dictionary<IntPtr, WindowState>();
    private readonly string app;
    private readonly Process client;
    private Icons icons;

    private sealed class WindowState
    {
        internal readonly string[] Original = new string[6];
        internal readonly IntPtr[] OldIcons = new IntPtr[2];
        internal string LastPath;
    }

    private sealed class Icons : IDisposable
    {
        internal readonly string Path;
        internal readonly IntPtr[] Handles = new IntPtr[2];
        internal Icons(string path)
        {
            Path = path;
            for (int i = 0; i <= 1; ++i)
            {
                int size = GetSystemMetrics(i == 0 ? 49 : 11); // SM_CXSMICON / SM_CXICON
                Handles[i] = LoadImage(IntPtr.Zero, path, 1, size, size, 0x10);
                if (Handles[i] == IntPtr.Zero)
                {
                    int code = Marshal.GetLastWin32Error();
                    Dispose();
                    throw new Win32Exception(code, "无法加载任务栏图标 " + path);
                }
            }
        }
        public void Dispose()
        {
            foreach (IntPtr h in Handles) if (h != IntPtr.Zero) DestroyIcon(h);
        }
    }

    private Taskbar(string app, Process client) { this.app = app; this.client = client; }
    private static IPropertyStore Store(IntPtr h)
    {
        Guid iid = typeof(IPropertyStore).GUID;
        IPropertyStore store;
        SHGetPropertyStoreForWindow(h, ref iid, out store);
        return store;
    }
    private static string Read(IPropertyStore store, uint id)
    {
        var key = new Key(id);
        Variant v;
        store.GetValue(ref key, out v);
        try { return v.Type == 31 ? Marshal.PtrToStringUni(v.Value) : null; }
        finally { PropVariantClear(ref v); }
    }
    private static void Write(IPropertyStore store, uint id, string value)
    {
        var key = new Key(id);
        var v = new Variant();
        if (value != null) { v.Type = 31; v.Value = Marshal.StringToCoTaskMemUni(value); }
        try { store.SetValue(ref key, ref v); }
        finally { PropVariantClear(ref v); }
    }
    private static IntPtr IconMessage(IntPtr h, uint message, int kind, IntPtr value)
    {
        IntPtr result;
        if (SendMessageTimeoutW(h, message, (IntPtr)kind, value, 0x22, 250, out result) == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "窗口暂时无法响应图标更新。");
        return result;
    }
    private static bool BelongsTo(IntPtr h, int pid)
    {
        int owner;
        return GetWindowThreadProcessId(h, out owner) != 0 && owner == pid;
    }
    private static List<IntPtr> VisibleWindows(int pid)
    {
        var result = new List<IntPtr>();
        EnumWindows(delegate(IntPtr h, IntPtr unused) {
            if (!IsWindowVisible(h) || !BelongsTo(h, pid)) return true;
            int style = GetWindowLongW(h, -20);
            if ((style & 0x80) == 0 && ((style & 0x40000) != 0 || GetWindow(h, 4) == IntPtr.Zero))
                result.Add(h);
            return true;
        }, IntPtr.Zero);
        return result;
    }

    private void Apply(IntPtr h, IPropertyStore store)
    {
        WindowState state;
        if (!windows.TryGetValue(h, out state))
        {
            state = new WindowState();
            for (uint k = Command; k <= AppId; ++k) state.Original[k] = Read(store, k);
            for (int i = 0; i <= 1; ++i) state.OldIcons[i] = IconMessage(h, GetIcon, i, IntPtr.Zero);
            windows.Add(h, state);
        }
        for (int i = 0; i <= 1; ++i)
        {
            if (IconMessage(h, GetIcon, i, IntPtr.Zero) != icons.Handles[i])
                IconMessage(h, SetIcon, i, icons.Handles[i]);
        }
        // Explorer caches a group's first icon even when its RelaunchIconResource
        // is updated. Use one deterministic group per app + rendered image.
        string id = "Local." + app + ".Second.I" + Path.GetFileNameWithoutExtension(icons.Path).Substring(0, 20);
        if (state.LastPath == icons.Path && Read(store, AppId) == id &&
            Read(store, IconResource) == icons.Path + ",0") return;
        // Explorer refreshes the group when the ID is assigned. Set it last.
        Write(store, Command, "\"" + Application.ExecutablePath + "\"");
        Write(store, IconResource, icons.Path + ",0");
        Write(store, DisplayName, app);
        Write(store, AppId, id);
        if (Read(store, AppId) != id) throw new InvalidOperationException("Windows 未保留独立任务栏分组。");
        state.LastPath = icons.Path;
    }

    private void Restore()
    {
        foreach (var pair in windows)
        {
            IntPtr h = pair.Key;
            if (client.HasExited || !BelongsTo(h, client.Id)) continue;
            try
            {
                var store = Store(h);
                try
                {
                    for (int i = 0; i <= 1; ++i)
                        if (IconMessage(h, GetIcon, i, IntPtr.Zero) == icons.Handles[i])
                            IconMessage(h, SetIcon, i, pair.Value.OldIcons[i]);
                    for (uint k = Command; k <= AppId; ++k) Write(store, k, pair.Value.Original[k]);
                }
                finally { Marshal.ReleaseComObject(store); }
            }
            catch (Exception) { /* The client can be exiting at the same time. */ }
        }
    }

    private void Refresh(string path)
    {
        foreach (IntPtr h in new List<IntPtr>(windows.Keys))
            if (!BelongsTo(h, client.Id)) windows.Remove(h);
        Icons previous = icons;
        if (icons == null || icons.Path != path) icons = new Icons(path);
        var targets = VisibleWindows(client.Id);
        // Also change previously visible windows now in the tray before freeing their old HICONs.
        if (icons != previous)
            foreach (var h in windows.Keys) if (!targets.Contains(h)) targets.Add(h);
        foreach (IntPtr h in targets)
        {
            if (client.HasExited || !BelongsTo(h, client.Id)) continue;
            var store = Store(h);
            try { Apply(h, store); }
            finally { Marshal.ReleaseComObject(store); }
        }
        if (previous != null && previous != icons) previous.Dispose();
    }

    private static string EventName(string app, int pid) { return @"Local\" + app + ".Stop." + pid; }
    internal static bool Watching(string app, int pid, bool stop)
    {
        EventWaitHandle handle;
        if (!EventWaitHandle.TryOpenExisting(EventName(app, pid), out handle)) return false;
        using (handle) { if (stop) handle.Set(); }
        return true;
    }

    internal static void Track(string app, Process client, Func<string> iconPath)
    {
        bool first;
        using (var stop = new EventWaitHandle(false, EventResetMode.ManualReset, EventName(app, client.Id), out first))
        {
            if (!first) return;
            var bar = new Taskbar(app, client);
            try
            {
                int failures = 0;
                while (!client.HasExited)
                {
                    try { bar.Refresh(iconPath()); failures = 0; }
                    catch (Exception) { if (!client.HasExited && ++failures >= 5) throw; }
                    if (stop.WaitOne(1000)) break;
                }
            }
            finally
            {
                bar.Restore();
                if (bar.icons != null) bar.icons.Dispose();
            }
        }
    }

    internal static string Describe(string app, int pid)
    {
        string text = "PID " + pid + (Watching(app, pid, false) ? " [守护中]" : "");
        foreach (IntPtr h in VisibleWindows(pid))
        {
            var store = Store(h);
            try
            {
                text += "\r\n  HWND " + h + "  AppID=" + Read(store, AppId) +
                    "  ICO=" + Read(store, IconResource) + "  HICON=" +
                    IconMessage(h, GetIcon, 0, IntPtr.Zero) + "/" + IconMessage(h, GetIcon, 1, IntPtr.Zero);
            }
            finally { Marshal.ReleaseComObject(store); }
        }
        return text;
    }
}
