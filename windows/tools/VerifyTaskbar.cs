// Optional visual regression test for the Windows 11 primary taskbar.
// Compare opaque logo pixels in memory. No image is saved or printed.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Collections.Generic;

internal static class VerifyTaskbar
{
    private struct Rect { public int Left, Top, Right, Bottom; }
    private struct Sample { internal int Offset, R, G, B; }
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindow(string name, string caption);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Rect bounds);

    private static int Locate(Bitmap logo, byte[] pixels, int w, int h, string name)
    {
        double best = 255;
        int left = -1, size = 0;
        // Windows can draw reduced icons, including fractional DPI scales.
        for (int edge = Math.Max(14, h / 3 - 2); edge <= Math.Min(h - 2, h * 2 / 3 + 2); ++edge)
        using (var icon = new Bitmap(edge, edge))
        {
            using (Graphics g = Graphics.FromImage(icon))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(logo, 0, 0, edge, edge);
            }
            var check = new List<Sample>();
            for (int y = 0; y < edge; y += 2)
            for (int x = 0; x < edge; x += 2)
            {
                Color c = icon.GetPixel(x, y);
                if (c.A > 240) check.Add(new Sample { Offset = (y * w + x) * 4, R = c.R, G = c.G, B = c.B });
            }
            if (check.Count < 24) continue;
            var points = check.ToArray();
            int limit = (int)(best * points.Length * 3);
            int middle = (h - edge) / 2;
            for (int y = Math.Max(0, middle - 7); y <= Math.Min(h - edge, middle + 5); ++y)
            for (int x = 0; x <= w - edge; ++x)
            {
                int total = 0, start = (y * w + x) * 4;
                foreach (Sample c in points)
                {
                    int p = start + c.Offset;
                    total += Math.Abs(pixels[p] - c.B) + Math.Abs(pixels[p+1] - c.G) + Math.Abs(pixels[p+2] - c.R);
                    if (total >= limit) break;
                }
                if (total >= limit) continue;
                best = total / (points.Length * 3.0);
                left = x; size = edge; limit = total;
            }
        }
        Console.WriteLine("{0}   mean RGB error={1:0.00}/255  x={2}  size={3}", name, best, left, size);
        return best < 22 ? left : -1;
    }

    private static int Main()
    {
        SetProcessDPIAware();
        Rect r;
        if (!GetWindowRect(FindWindow("Shell_TrayWnd", null), out r)) return 2;
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        if (w < 300 || h < 25 || h > 150) return 2;
        var pixels = new byte[w * h * 4];
        using (var strip = new Bitmap(w, h))
        {
            using (Graphics g = Graphics.FromImage(strip)) g.CopyFromScreen(r.Left, r.Top, 0, 0, strip.Size);
            var data = strip.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            strip.UnlockBits(data);
        }
        const string app = "DualWeChat";
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DualLaunchers", app);
        string[] entry = File.ReadAllLines(Path.Combine(root, "theme.txt"));
        if (entry.Length < 2 || entry[1].Length != 64 || !Array.TrueForAll(entry[1].ToCharArray(), Uri.IsHexDigit)) return 2;
        using (var bitmap = new Bitmap(Path.Combine(root, entry[1] + ".png")))
            return Locate(bitmap, pixels, w, h, app + " " + entry[0]) >= 0 ? 0 : 1;
    }
}
