using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed partial class Manager
{
    private void BuildThemes()
    {
        host.Paint += delegate(object sender, PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            RoundBox(e.Graphics, new Rectangle(Px(516), Px(18), Px(216), Px(301)), Px(15), Surface, null);
        };
        Caption("内置主题", 28, 12, 200, 30, 17, true);
        ButtonAt("恢复默认", 401, 10, 94, 34, Style.Link, () => SelectTheme(Theme.DefaultKey(Product)));
        for (int i = 0; i < cards.Length; i++)
        {
            int index = i;
            cards[i] = ButtonAt("", 28 + i % 5 * 95, 53 + i / 5 * 126, 87, 115, Style.Tile,
                () => SelectTheme(cards[index].Key));
        }
        preview = Art(567, 35, 114);
        previewName = Caption("", 525, 153, 198, 30, 16, true);
        previewName.TextAlign = ContentAlignment.MiddleCenter;
        previewName.BackColor = Surface;
        color = ButtonAt("选择颜色…", 534, 189, 180, 37, Style.Normal, ChooseColor);
        color.BackColor = Surface;
        ButtonAt("导入图片…", 534, 230, 180, 37, Style.Normal, ImportImage).BackColor = Surface;
        ButtonAt("原版图标", 534, 271, 180, 37, Style.Normal, UseOfficial).BackColor = Surface;
        themeInfo = Caption("", 28, 344, 295, 43, 15, true);
        themeInfo.ForeColor = Accent;
        undo = ButtonAt("沿用当前", 468, 343, 124, 43, Style.Normal, LoadSaved);
        save = ButtonAt("保存并应用", 602, 343, 130, 43, Style.Primary, SaveChanges);
    }

    private void UseOfficial()
    {
        SetOriginal("original", WeChatClient.Require().OfficialArt(), true);
    }

    private void LoadThemes()
    {
        Theme[] themes = Theme.All(Product);
        for (int i = 0; i < themes.Length; i++)
        using (Bitmap source = Theme.Load(Product, themes[i].Key))
        {
            var icon = new Bitmap(Px(64), Px(64));
            using (Graphics g = Graphics.FromImage(icon))
                DrawIconImage(g, source, new Rectangle(Point.Empty, icon.Size));
            cards[i].SetTheme(themes[i], icon);
        }
        LoadSaved();
    }

    private string savedRevision;
    private void LoadSaved()
    {
        savedRevision = Theme.Revision(Product);
        savedKey = Theme.CurrentKey(Product);
        Bitmap art;
        try { art = Theme.CurrentImage(Product); }
        catch (InvalidDataException) { RecoverPreview(); return; }
        catch (IOException) { RecoverPreview(); return; }
        catch (ArgumentException) { RecoverPreview(); return; }
        catch (UnauthorizedAccessException) { RecoverPreview(); return; }
        catch (ExternalException) { RecoverPreview(); return; }
        SetOriginal(savedKey, art, false);
    }

    private void RecoverPreview()
    {
        string fallback = Theme.DefaultKey(Product);
        SetOriginal(fallback, Theme.Load(Product, fallback), true);
        themeInfo.Text = "当前图标无法读取，请重新保存";
    }

    private void SetOriginal(string nextKey, Bitmap image, bool changed)
    {
        if (original != null) original.Dispose();
        if (tinted != null) tinted.Dispose();
        original = image;
        tinted = null;
        color.Swatch = Color.Empty;
        key = nextKey;
        dirty = changed;
        UpdatePreview();
    }

    private void SelectTheme(string nextKey)
    {
        if (nextKey != key) SetOriginal(nextKey, Theme.Load(Product, nextKey), nextKey != savedKey);
    }

    private void ImportImage()
    {
        using (var dialog = new OpenFileDialog {
            Title = "选择正方形图标", Filter = "图标文件 (*.png, *.ico, *.icns)|*.png;*.ico;*.icns",
            CheckFileExists = true, RestoreDirectory = true
        })
        {
            if (dialog.ShowDialog(this) == DialogResult.OK)
                SetOriginal("custom", Theme.Import(dialog.FileName), true);
        }
    }

    private void ChooseColor()
    {
        using (var dialog = new ColorDialog {
            FullOpen = true, AnyColor = true, Color = color.Swatch.IsEmpty ? Accent : color.Swatch
        })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            // Always recolor the source, never the output of an earlier tint.
            Bitmap result = Theme.Tint(original, dialog.Color);
            if (tinted != null) tinted.Dispose();
            tinted = result;
            color.Swatch = dialog.Color;
            key = "custom";
            dirty = true;
            UpdatePreview();
        }
    }

    // Some Store builds provide a white glyph on a transparent background.
    // Sample the artwork, ignoring transparent edges and keeping opaque tiles intact.
    private static bool LightGlyph(Bitmap art)
    {
        int samples = 0, light = 0, clear = 0;
        int step = Math.Max(1, art.Width / 32);
        for (int x = 0; x < art.Width; x += step)
        for (int y = 0; y < art.Height; y += step)
        {
            Color pixel = art.GetPixel(x, y);
            if (pixel.A < 50) { clear++; continue; }
            samples++;
            if (pixel.GetBrightness() > 0.75f) light++;
        }
        return clear * 5 > samples && light * 4 > samples * 3;
    }

    private void UpdatePreview()
    {
        string name = key == "original" ? "原版图标" : tinted == null ? "自定义图标" : "自定义  #" + (color.Swatch.ToArgb() & 0xffffff).ToString("X6");
        foreach (Choice card in cards)
        {
            card.Current = card.Key == savedKey;
            card.Mark(card.Key == key);
            if (card.Key == key) name = card.Text;
        }
        previewName.Text = name;
        bool dark = LightGlyph(tinted ?? original);
        badge.BackColor = dark ? Ink : Color.White;
        preview.BackColor = dark ? Ink : Surface;
        badge.Invalidate();
        preview.Invalidate();
        color.Invalidate();
        undo.Enabled = save.Enabled = dirty;
        string current = savedKey == "custom" ? "自定义图标" : savedKey == "original" ? "原版图标" :
            Array.Find(Theme.All(Product), item => item.Key == savedKey).Label;
        themeInfo.Text = "当前图标  ·  " + current;
        if (page == Page.Icons) Hint();
    }

    private void SaveChanges()
    {
        Theme.Save(Product, key, tinted ?? original);
        savedKey = key;
        savedRevision = Theme.Revision(Product);
        dirty = false;
        UpdatePreview();
        Tell("已保存  ·  " + previewName.Text + (alive == true ? "。副号任务栏图标将自动刷新。" : "。下次打开副号时生效。"));
    }

    private bool ConfirmChanges(bool opening, bool installing = false)
    {
        if (!dirty) return true;
        string question = "要先保存并应用 微信 副号的图标更改吗？";
        question += installing ? "\n选择“否”将沿用已保存的图标进行安装，保留当前预览。"
            : opening ? "\n选择“否”将使用已保存的图标打开副号，保留当前预览。"
                            : "\n选择“否”将放弃本次更改。";
        DialogResult answer = MessageBox.Show(this, question, Text, MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question);
        if (answer == DialogResult.Yes) SaveChanges();
        return answer != DialogResult.Cancel;
    }

}
