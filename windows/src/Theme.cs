using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

internal sealed class Theme
{
    internal string Key { get; private set; }
    internal string Label { get; private set; }

    private Theme(string key, string label) { Key = key; Label = label; }

    private static readonly Theme[] Presets = {
        new Theme("metal", "金属黑"), new Theme("aurora", "极光"), new Theme("neon", "霓虹"),
        new Theme("lava", "熔岩"), new Theme("matrix", "矩阵"), new Theme("sakura", "樱花"),
        new Theme("ocean", "深海"), new Theme("sunset", "日落"), new Theme("grape", "葡萄"),
        new Theme("crimson", "绯红")
    };

    private static Theme[] Catalog(string app)
    {
        if (app != "DualWeChat") throw new ArgumentException("未知的启动器。", "app");
        return Presets;
    }

    internal static Theme[] All(string app) { return (Theme[])Catalog(app).Clone(); }
    internal static string DefaultKey(string app) { Catalog(app); return "ocean"; }

    private static bool Known(string app, string key)
    {
        return Array.Exists(Catalog(app), item => item.Key == key) || key == "custom" || key == "original";
    }

    internal static Bitmap Load(string app, string key)
    {
        if (!Known(app, key)) throw new ArgumentException("未知的图标主题。", "key");
        if (key == "custom" || key == "original")
        {
            string selected;
            string path = Published(app, out selected);
            if (path == null || selected != key) throw new FileNotFoundException("请先导入或调色并应用图标。");
            return Import(path + ".png");
        }
        string resource = app + "." + key + ".png";
        using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
        {
            if (stream == null) throw new FileNotFoundException("缺少内置图标 " + resource);
            using (Image image = Image.FromStream(stream)) return WindowsArtwork(image, app);
        }
    }

    // The macOS artwork includes both transparent Dock margins and a large
    // coloured inset. Keep the entire mark, with a 4–5% inset on Windows.
    // This mapping is for the bundled images only. Never crop imported art.
    internal static Bitmap WindowsArtwork(Image image, string app)
    {
        Catalog(app);
        const int size = 336;
        int start = (image.Width - size) / 2;
        if (start < 0 || image.Width != image.Height)
            throw new InvalidDataException("内置图标尺寸不正确。");
        var result = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        int d = (int)(size * 0.396);
        using (var g = Graphics.FromImage(result))
        using (var brush = new TextureBrush(image, WrapMode.Clamp))
        using (var outline = new GraphicsPath())
        {
            brush.TranslateTransform(-start, -start);
            outline.AddArc(0, 0, d, d, 180, 90);
            outline.AddArc(size - d, 0, d, d, 270, 90);
            outline.AddArc(size - d, size - d, d, d, 0, 90);
            outline.AddArc(0, size - d, d, d, 90, 90);
            outline.CloseFigure();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillPath(brush, outline);
        }
        return result;
    }

    // All bitmaps returned to callers own their pixels and have no file locks.
    private static Bitmap Render(Image image, int size)
    {
        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bitmap))
        using (var attr = new ImageAttributes())
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            attr.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(image, new Rectangle(0, 0, size, size), 0, 0, image.Width, image.Height,
                GraphicsUnit.Pixel, attr);
        }
        return bitmap;
    }

    private static void ValidateSize(int width, int height)
    {
        if (width != height || width < 16 || width > 4096)
            throw new InvalidDataException("请选择边长 16 到 4096 像素的正方形图标。");
    }

    internal static Bitmap Import(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext != ".png" && ext != ".ico" && ext != ".icns") throw new InvalidDataException("请选择 PNG、ICO 或 ICNS 文件。");
        byte[] data;
        using (var file = File.OpenRead(path))
        using (var reader = new BinaryReader(file))
        {
            if (file.Length < 22 || file.Length > 16 * 1024 * 1024)
                throw new InvalidDataException("请选择有效的图标文件，大小不超过 16 MB。");
            data = reader.ReadBytes((int)file.Length);
        }
        if (ext == ".icns")
        {
            if (BigEndian(data, 0) != 0x69636e73 || BigEndian(data, 4) != data.Length)
                throw new InvalidDataException("无法识别此 ICNS 文件。");
            int best = 0, length = 0, edge = 0;
            for (int i = 8; i <= data.Length - 8; )
            {
                int n = BigEndian(data, i + 4);
                if (n < 8 || n > data.Length - i) throw new InvalidDataException("ICNS 文件不完整。");
                if (n >= 32 && BitConverter.ToUInt64(data, i + 8) == 0x0A1A0A0D474E5089UL)
                {
                    int w = BigEndian(data, i + 24);
                    if (w == BigEndian(data, i + 28) && w > edge && w <= 4096)
                        { best = i + 8; length = n - 8; edge = w; }
                }
                i += n;
            }
            if (best == 0) throw new InvalidDataException("仅支持包含 PNG 图层的 ICNS，也可以直接导入 PNG。");
            return ReadPng(data, best, length);
        }
        return ext == ".ico" ? ReadIcon(data) : ReadPng(data, 0, data.Length);
    }

    private static int BigEndian(byte[] data, int p)
    {
        return data[p] << 24 | data[p + 1] << 16 | data[p + 2] << 8 | data[p + 3];
    }

    private static Bitmap ReadPng(byte[] data, int offset, int length)
    {
        if (length < 24 || BitConverter.ToUInt64(data, offset) != 0x0A1A0A0D474E5089UL ||
            BigEndian(data, offset + 12) != 0x49484452)
            throw new InvalidDataException("无法识别此 PNG 文件。");
        // Check the IHDR dimensions before asking GDI+ to allocate image storage.
        ValidateSize(BigEndian(data, offset + 16), BigEndian(data, offset + 20));
        using (var stream = new MemoryStream(data, offset, length, false))
        using (Image image = Image.FromStream(stream, false, true))
        {
            ValidateSize(image.Width, image.Height);
            return Render(image, Math.Min(1024, image.Width));
        }
    }

    private static Bitmap ReadIcon(byte[] data)
    {
        int count = BitConverter.ToUInt16(data, 4);
        if (BitConverter.ToUInt32(data, 0) != 0x10000 || 6 + count * 16 > data.Length)
            throw new InvalidDataException("无法识别此 ICO 文件。");
        // System.Drawing.Icon can skip a 256 px PNG frame (encoded as width 0).
        int best = 0, size = 0, depth = 0;
        for (int i = 0; i < count; i++)
        {
            int p = 6 + i * 16;
            int width = data[p] == 0 ? 256 : data[p];
            int bits = BitConverter.ToUInt16(data, p + 6);
            if (data[p] != data[p + 1] || width < 16 || width < size ||
                (width == size && bits <= depth)) continue;
            best = p;
            size = width;
            depth = bits;
        }
        if (best == 0) throw new InvalidDataException("ICO 中没有可用的正方形图标。");
        int length = BitConverter.ToInt32(data, best + 8);
        int offset = BitConverter.ToInt32(data, best + 12);
        if (offset < 6 + count * 16 || length < 24 || offset > data.Length - length)
            throw new InvalidDataException("ICO 文件内容不完整。");
        if (data[offset] == 0x89) return ReadPng(data, offset, length);

        // Isolate a legacy DIB frame so Windows can decode its opacity mask.
        if (length < 40 || BitConverter.ToInt32(data, offset + 4) != size ||
            BitConverter.ToInt32(data, offset + 8) != size * 2)
            throw new InvalidDataException("无法读取此 ICO 图层，请尝试 PNG。");
        byte[] single = new byte[22 + length];
        single[2] = single[4] = 1;
        Buffer.BlockCopy(data, best, single, 6, 12);
        single[18] = 22;
        Buffer.BlockCopy(data, offset, single, 22, length);
        using (var stream = new MemoryStream(single, false))
        using (var icon = new Icon(stream, size, size)) return icon.ToBitmap();
    }

    // Map the strongest chromatic region to the chosen color. Interpolation
    // toward black and white preserves highlights, shadows and neutral glyphs.
    internal static Bitmap Tint(Bitmap original, Color color)
    {
        ValidateSize(original.Width, original.Height);
        Bitmap result = Render(original, Math.Min(1024, original.Width));
        var bounds = new Rectangle(0, 0, result.Width, result.Height);
        BitmapData bits = result.LockBits(bounds, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            byte[] pixels = new byte[bits.Stride * bits.Height];
            Marshal.Copy(bits.Scan0, pixels, 0, pixels.Length);
            long total = 0, weighted = 0;
            int darkest = 255, brightest = 0;
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int min = Math.Min(pixels[i], Math.Min(pixels[i + 1], pixels[i + 2]));
                int max = Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2]));
                int chroma = max - min;
                int weight = chroma * chroma * pixels[i + 3];
                int light = (max + min) / 2;
                if (pixels[i + 3] >= 50)
                {
                    darkest = Math.Min(darkest, light);
                    brightest = Math.Max(brightest, light);
                }
                pixels[i] = (byte)light;
                total += weight;
                weighted += (long)weight * light;
            }
            // A single-color mask (including the official white or black glyph)
            // has no highlights or shadows to preserve. Tint the mask itself.
            bool mask = darkest <= brightest && brightest - darkest < 10;
            int pivot = total == 0 ? 128 : Math.Max(32, Math.Min(223, (int)(weighted / total)));
            var palette = new byte[256, 3];
            int[] channels = { color.B, color.G, color.R };
            for (int l = 0; l < 256; l++)
            for (int c = 0; c < 3; c++)
            {
                int value = channels[c];
                palette[l, c] = (byte)(mask ? value : l <= pivot ? l * value / pivot :
                    value + (l - pivot) * (255 - value) / (255 - pivot));
            }
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int l = pixels[i];
                for (int c = 0; c < 3; c++) pixels[i + c] = palette[l, c];
            }
            Marshal.Copy(pixels, 0, bits.Scan0, pixels.Length);
        }
        finally { result.UnlockBits(bits); }
        return result;
    }

    private static byte[] Png(Bitmap image)
    {
        using (var stream = new MemoryStream())
        {
            image.Save(stream, ImageFormat.Png);
            return stream.ToArray();
        }
    }

    internal static byte[] IconBytes(Bitmap image)
    {
        int[] sizes = { 16, 20, 24, 28, 30, 32, 36, 40, 42, 44, 48, 56, 60, 64, 72, 80, 96, 128, 256 };
        using (var stream = new MemoryStream())
        using (var output = new BinaryWriter(stream))
        {
            output.Write((ushort)0);
            output.Write((ushort)1);
            output.Write((ushort)sizes.Length);
            int offset = 6 + sizes.Length * 16;
            foreach (int size in sizes)
            using (Bitmap frame = Render(image, size))
            {
                byte[] png = Png(frame);
                output.Write((byte)(size % 256));
                output.Write((byte)(size % 256));
                output.Write((ushort)0);
                output.Write((ushort)1);
                output.Write((ushort)32);
                output.Write(png.Length);
                output.Write(offset);
                long next = stream.Position;
                stream.Position = offset;
                output.Write(png);
                offset += png.Length;
                stream.Position = next;
            }
            return stream.ToArray();
        }
    }

    private static string Folder(string app)
    {
        Catalog(app);
#if ISOLATED_TEST
        return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fixtures", app);
#else
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DualLaunchers", app);
#endif
    }

    // theme.txt is the only mutable pointer. Readers keep using the previous
    // immutable files until a complete PNG/ICO pair has been published.
    private static string Published(string app, out string key)
    {
        key = DefaultKey(app);
        string folder = Folder(app);
        string manifest = Path.Combine(folder, "theme.txt");
        if (!File.Exists(manifest)) return null;
        using (var file = new FileStream(manifest, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete))
        using (var reader = new StreamReader(file))
        {
            if (file.Length > 256) return null;
            string saved = reader.ReadLine(), id = reader.ReadLine();
            if (!Known(app, saved) || id == null || id.Length != 64 ||
                !Array.TrueForAll(id.ToCharArray(), Uri.IsHexDigit)) return null;
            string path = Path.Combine(folder, id);
            if (!File.Exists(path + ".ico") || !File.Exists(path + ".png")) return null;
            key = saved;
            // Re-render the pre-Windows-layout built-ins on upgrade, preserving
            // the selected theme. Custom art belongs to the user and stays intact.
            if (key != "custom" && reader.ReadLine() != "windows-v2") return null;
            return path;
        }
    }

    internal static string Revision(string app)
    {
        string key;
        string path = Published(app, out key);
        return key + "|" + path;
    }

    internal static string CurrentKey(string app)
    {
        string key;
        Published(app, out key);
        return key;
    }

    internal static Bitmap CurrentImage(string app)
    {
        string key;
        string path = Published(app, out key);
        return path == null ? Load(app, key) : Import(path + ".png");
    }

    internal static string IconPath(string app)
    {
        string key;
        string path = Published(app, out key);
        if (path != null) return path + ".ico";
        using (Bitmap image = Load(app, key)) return Publish(app, key, image, true);
    }

    internal static string Save(string app, string key, Bitmap image)
    {
        if (!Known(app, key)) throw new ArgumentException("未知的图标主题。", "key");
        ValidateSize(image.Width, image.Height);
        return Publish(app, key, image, false);
    }

    private static string Publish(string app, string key, Bitmap image, bool onlyIfMissing)
    {
        string folder = Folder(app);
        Directory.CreateDirectory(folder);
        using (var gate = new Mutex(false, @"Local\DualLaunchers.Theme." + app))
        {
            try
            {
                if (!gate.WaitOne(5000)) throw new IOException("图标正在更新，请稍后重试。");
            }
            catch (AbandonedMutexException) { } // Ownership transferred after a writer exited.
            try
            {
                string selected;
                string existing = Published(app, out selected);
                if (onlyIfMissing && existing != null) return existing + ".ico";
                using (Bitmap source = Render(image, Math.Min(1024, image.Width)))
                {
                    byte[] png = Png(source);
                    string id;
                    using (SHA256 hash = SHA256.Create())
                        id = BitConverter.ToString(hash.ComputeHash(png)).Replace("-", "");
                    string path = Path.Combine(folder, id);
                    // Saving explicitly can restore a damaged cache entry.
                    if (!onlyIfMissing || !File.Exists(path + ".png")) WriteAtomic(path + ".png", png);
                    if (!onlyIfMissing || !File.Exists(path + ".ico")) WriteAtomic(path + ".ico", IconBytes(source));
                    WriteAtomic(Path.Combine(folder, "theme.txt"), Encoding.UTF8.GetBytes(key + "\n" + id + "\nwindows-v2"));
                    return path + ".ico";
                }
            }
            finally { gate.ReleaseMutex(); }
        }
    }

    private static void WriteAtomic(string path, byte[] bytes)
    {
        string temp = Path.Combine(Path.GetDirectoryName(path), Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllBytes(temp, bytes);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
