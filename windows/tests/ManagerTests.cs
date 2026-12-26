using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Text;
using System.Windows.Forms;
using System.Reflection;
#if !ISOLATED_TEST
#error Compile with ISOLATED_TEST to keep theme changes inside the fixture directory.
#endif

internal static class ManagerTests
{
    [STAThread]
    private static int Main()
    {
        string root = Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fixtures")).FullName;
        try
        {
            Manager.CheckPages(root);
            Console.WriteLine("PASS  Three manager pages, ICO and ICNS import, theme save/reload and running-state controls");
            System.Threading.Tasks.Task.Run(() => InstallationTests.Run(root)).GetAwaiter().GetResult();
            Console.WriteLine("PASS  Install, update, rollback and uninstall with isolated Start menu");
            ProfileBackupsTests.Run(root);
            Console.WriteLine("PASS  Account isolation, backup integrity, restore and rollback");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { Directory.Delete(root, true); }
    }
}

internal sealed partial class Manager
{
    private static void AssertUI(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    internal static void CheckPages(string root)
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        CheckImages(root);
        using (var ui = new Manager())
        {
            ui.alive = false;
            ui.anyWeChat = true;
            ui.UpdateActivity();
            AssertUI(!ui.create.Enabled && !ui.restore.Enabled, "Live account protection");
            foreach (Page page in Enum.GetValues(typeof(Page)))
            {
                ui.ShowPage(page);
                AssertUI(ui.page == page && ui.views[(int)page].Controls.Count > 0, "Page routing");
            }
            AssertUI(!ui.create.Enabled && ui.archivePaths.Length == 0, "Explicit account selection");
            ui.ShowPage(Page.Icons);
            string previous = Theme.IconPath(Product);
            ui.SelectTheme("aurora");
            AssertUI(ui.dirty && ui.save.Enabled && ui.undo.Enabled, "Theme preview");
            ui.SaveChanges();
            AssertUI(previous != Theme.IconPath(Product) && File.Exists(previous), "Publish new taskbar artwork");
            ui.SelectTheme("ocean");
            ui.SaveChanges();
            AssertUI(previous == Theme.IconPath(Product), "Reapply previous theme");

            string published = Path.ChangeExtension(previous, ".png");
            File.WriteAllText(published, "not a PNG");
            ui.LoadSaved();
            AssertUI(ui.dirty && ui.save.Enabled, "Damaged theme keeps manager usable");
            ui.SaveChanges();
            using (var repaired = Theme.CurrentImage(Product))
                AssertUI(repaired.Width == 336, "Saving repairs the theme cache");
        }
    }

    private static void CheckImages(string root)
    {
        string path = Path.Combine(root, "logo.icns");
        using (var art = Theme.Load(Product, "ocean"))
        using (var png = new MemoryStream())
        {
            art.Save(png, ImageFormat.Png);
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                writer.Write(Encoding.ASCII.GetBytes("icns"));
                writer.Write(IPAddress.HostToNetworkOrder((int)png.Length + 16));
                writer.Write(Encoding.ASCII.GetBytes("ic10"));
                writer.Write(IPAddress.HostToNetworkOrder((int)png.Length + 8));
                writer.Write(png.ToArray());
            }
            using (var icon = Theme.Import(path)) AssertUI(icon.Size == art.Size, "ICNS import");
            Theme.Save(Product, "ocean", art);
        }
        using (var glyph = new Bitmap(32,32))
        {
            using (var g = Graphics.FromImage(glyph)) g.FillEllipse(Brushes.White, 4, 4, 24, 24);
            using (var painted = Theme.Tint(glyph, Color.Coral))
            {
                AssertUI(painted.GetPixel(16, 16).ToArgb() == Color.Coral.ToArgb(), "Monochrome glyph tint");
                AssertUI(painted.GetPixel(0, 0).A == 0 && LightGlyph(glyph), "Glyph transparency and contrast");
            }
        }
    }

}
