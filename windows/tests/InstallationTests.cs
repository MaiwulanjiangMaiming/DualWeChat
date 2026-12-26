using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;

internal static class InstallationTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Installation: " + message);
    }

    private static void Reject(Action operation)
    {
        try { operation(); }
        catch (IOException) { return; }
        catch (UnauthorizedAccessException) { return; }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Installation: expected a file conflict");
    }

    private static string Digest(Stream stream)
    {
        using (stream)
        using (var hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(stream));
    }

    internal static void Run(string tempRoot)
    {
        string sandbox = Path.Combine(tempRoot, "安装 " + Path.GetRandomFileName());
        string folder = Path.Combine(sandbox, "app");
        string programs = Path.Combine(sandbox, "menu");
        string link = Path.Combine(programs, "DualWeChat.lnk");
        string receipt = Path.Combine(folder, "DualWeChat.install");
        string unrelated = Path.Combine(folder, "notes.txt");
        string otherLink = Path.Combine(programs, "Other.lnk");
        string hash = Digest(Assembly.GetExecutingAssembly().GetManifestResourceStream("DualWeChat.launcher.exe"));
        var app = new Installation(folder, programs);
        const string first = "4.2.2.13", second = "4.2.3.1";
        Check(!app.Installed && app.InstalledVersion == null && !app.NeedsRepair, "empty");
        Check(!Directory.Exists(sandbox), "reading state must not create folders");

        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(programs);
        File.WriteAllText(unrelated, "keep");
        File.WriteAllText(otherLink, "keep too");
        File.WriteAllText(app.LauncherPath, "portable");
        Reject(() => app.Install(first));
        Reject(app.Uninstall);
        Check(File.ReadAllText(app.LauncherPath) == "portable", "preserve unregistered launcher");
        File.Delete(app.LauncherPath);
        File.WriteAllText(link, "user link");
        Reject(() => app.Install(first));
        Check(File.ReadAllText(link) == "user link" && !File.Exists(app.LauncherPath), "shortcut collision");
        File.Delete(link);

        // Force the shortcut rename to fail after the EXE has been published.
        Directory.CreateDirectory(link);
        Reject(() => app.Install(first));
        Check(!File.Exists(app.LauncherPath) && !File.Exists(receipt), "rollback on publish failure");
        Directory.Delete(link);

        app.Install(first);
        Check(app.Installed && app.InstalledVersion == first && !app.NeedsRepair, "install");
        Check(File.Exists(link) && Digest(File.OpenRead(app.LauncherPath)) == hash, "deployed bytes");
        app.Install(second);
        Check(app.InstalledVersion == second && !app.NeedsRepair, "update");
        // Simulate an older build with a valid receipt and different bytes.
        File.WriteAllText(app.LauncherPath, "old build");
        string[] old = File.ReadAllLines(receipt);
        old[2] = Digest(File.OpenRead(app.LauncherPath)).Replace("-", "");
        File.WriteAllLines(receipt, old);
        Check(app.NeedsRepair, "new launcher available");
        app.Install(second);
        Check(Digest(File.OpenRead(app.LauncherPath)) == hash, "update old build");
        File.WriteAllText(link, "unrecognized link");
        Check(app.NeedsRepair, "damaged link");
        Reject(() => app.Install(first));
        Check(File.ReadAllText(link) == "unrecognized link", "preserve unrecognized link");
        File.Delete(link);
        Check(app.NeedsRepair, "missing link");
        app.Install(second);
        Check(File.Exists(link) && !app.NeedsRepair, "repair link");
        File.Delete(app.LauncherPath);
        Check(app.NeedsRepair, "missing exe");
        app.Install(second);
        Check(!app.NeedsRepair, "repair exe");

        // A perfectly valid link to another deployment must not be overwritten.
        var other = new Installation(Path.Combine(sandbox, "other"), Path.Combine(sandbox, "menu2"));
        other.Install(first);
        File.Copy(Path.Combine(sandbox, "menu2", "DualWeChat.lnk"), link, true);
        Check(app.NeedsRepair, "wrong link target");
        Reject(app.Uninstall);
        Reject(() => app.Install(first));
        Check(File.Exists(link) && File.Exists(app.LauncherPath), "preserve foreign shortcut");
        File.Delete(link);
        other.Uninstall();
        app.Install(second);

        File.WriteAllText(app.LauncherPath, "foreign file");
        Check(app.NeedsRepair, "changed launcher");
        Reject(() => app.Install(first));
        Reject(app.Uninstall);
        Check(File.ReadAllText(app.LauncherPath) == "foreign file", "preserve replaced launcher");
        File.Delete(app.LauncherPath);
        app.Install(first);
        app.Uninstall();
        app.Uninstall();
        Check(!File.Exists(link) && !File.Exists(app.LauncherPath) && !File.Exists(receipt)
            && !app.Installed && app.InstalledVersion == null, "uninstall");
        Check(File.ReadAllText(unrelated) == "keep" && File.ReadAllText(otherLink) == "keep too",
            "preserve unrelated files");
        Check(Directory.GetFiles(folder).Length == 1 && Directory.GetFiles(programs).Length == 1,
            "unexpected residual files");
    }
}
