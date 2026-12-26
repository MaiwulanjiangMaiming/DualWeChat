using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;

internal sealed partial class Manager
{
    private Label officialVersion, installedVersion, launcherState, location, installHint;
    private Label archiveCount, accountText;
    private Choice chooseAccount;
    private string accountPath;
    private bool? anyWeChat;
    private Choice install, remove, create, restore, browse, reveal;
    private ComboBox picker;
    private string[] archivePaths = new string[0];
    private string preferredBackup;
    private bool hasVersion;

    private void UpdateInstallAction()
    {
        install.Enabled = hasVersion && (!package.Installed || alive == false);
    }

    private void SoftCard(int top, int height)
    {
        host.Paint += delegate(object sender, PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            RoundBox(e.Graphics, new Rectangle(Px(28), Px(top), Px(704), Px(height)), Px(13), Surface, null);
        };
    }

    private Label Field(string title, int y)
    {
        Caption(title, 47, y, 161, 34, 14, false).BackColor = Surface;
        var label = Caption("—", 211, y, 502, 34, 14, true);
        label.TextAlign = ContentAlignment.MiddleRight;
        label.BackColor = Surface;
        return label;
    }

    private void BuildOverview()
    {
        Caption("本机版本", 28, 11, 370, 32, 17, true);
        ButtonAt("检查更新", 618, 8, 114, 36, Style.Link, delegate {
            RefreshPackage();
            RefreshStatus(false);
            Tell("已于 " + DateTime.Now.ToString("HH:mm:ss") + " 重新检查本机版本。");
        });
        SoftCard(54, 193);
        officialVersion = Field("官方微信", 66);
        installedVersion = Field("上次安装对应版本", 110);
        launcherState = Field("副号启动器", 154);
        location = Field("安装位置", 198);
        installHint = Caption("", 30, 254, 697, 73, 14, false);
        ButtonAt("选择图标", 468, 343, 124, 43, Style.Normal, () => ShowPage(Page.Icons));
        install = ButtonAt("安装副号入口", 602, 343, 130, 43, Style.Primary, Install);
    }

    private void RefreshPackage()
    {
        client = WeChatClient.Detect();
        bool installed = package.Installed;
        bool repair = installed && package.NeedsRepair;
        Version version;
        hasVersion = client != null && Version.TryParse(client.VersionName, out version);
        bool update = installed && hasVersion && (client.VersionName != package.InstalledVersion || repair);
        activePath = installed && !repair ? package.LauncherPath : File.Exists(portable) ? portable : null;
        mode = update ? "可更新" : repair ? "需要修复" : installed ? "已安装" : activePath == null ? "待安装" : "便携模式";
        string name = client == null ? "未安装" : client.VersionName;
        subtitle.Text = mode + "   ·   微信  " + name;
        officialVersion.Text = name;
        tips.SetToolTip(officialVersion, client == null ? "" : client.Executable);
        installedVersion.Text = installed ? package.InstalledVersion : "尚未安装到开始菜单";
        launcherState.Text = "v" + typeof(Manager).Assembly.GetName().Version.ToString(3) + "   ·   " + mode;
        location.Text = Path.GetDirectoryName(package.LauncherPath).Replace(Local(""), "%LOCALAPPDATA%");
        tips.SetToolTip(location, package.LauncherPath);
        install.Text = !installed ? "安装副号入口" : update ? "更新副号入口" : "重新安装";
        UpdateInstallAction();
        installHint.Text = !hasVersion ? "未能获取官方版本。请先安装最新版微信 Windows 4.x 桌面版，并打开一次。" :
            update ? "本机客户端或启动器已经变化。更新会重新部署启动入口，保留副号图标和本地数据。" :
            installed ? "开始菜单已添加 DualWeChat。主副号由官方微信管理，启动器为副号提供独立的任务栏图标。" :
            "安装后可从开始菜单打开 DualWeChat。开始菜单入口使用官方微信的原生多账号功能。" +
            (activePath == null ? "" : "\r\n也可直接使用右上角按钮，通过同目录下的便携启动器打开副号。");
        remove.Enabled = installed && alive == false;
        open.Enabled = !busy && client != null && activePath != null;
    }

    private void Install()
    {
        if (dirty && !ConfirmChanges(true, true)) return;
        if (package.Installed && !Confirm("将替换已安装的副号启动器和开始菜单入口。账号和本地数据保持不变。继续吗？", install.Text)) return;
        Work("正在写入并校验副号启动器…", delegate {
            using (var guard = new WeChatClient.Guard())
            {
                if (package.Installed && WeChatClient.Running())
                    throw new InvalidOperationException("请从系统托盘完全退出副号，再更新启动器。");
                package.Install(WeChatClient.Require().VersionName);
                return "副号入口已安装并校验。可从开始菜单打开 DualWeChat。";
            }
        });
    }

    private void BuildStorage()
    {
        Caption("本机备份", 28, 10, 220, 32, 17, true);
        archiveCount = Caption("", 442, 10, 288, 32, 14, false);
        archiveCount.TextAlign = ContentAlignment.MiddleRight;
        SoftCard(53, 232);
        Caption("仅备份你选中的微信账号目录。备份未加密，包含聊天记录与附件。", 46, 64, 665, 32, 14, false)
            .BackColor = Surface;
        accountText = Caption("请选择副号的账号目录", 46, 104, 520, 38, 14, true);
        accountText.BackColor = Surface;
        chooseAccount = ButtonAt("选择账号目录…", 563, 102, 150, 39, Style.Normal, ChooseAccount);
        reveal = ButtonAt("查看数据", 45, 154, 115, 39, Style.Normal, () => Reveal(accountPath));
        browse = ButtonAt("查看备份", 169, 154, 115, 39, Style.Normal, () => Reveal(archives));
        create = ButtonAt("创建备份", 585, 154, 128, 39, Style.Primary, CreateBackup);
        Caption("恢复至", 47, 220, 73, 40, 14, true).BackColor = Surface;
        picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = UiFont(15, false),
            IntegralHeight = true, MaxDropDownItems = 8, AccessibleName = "选择该账号的本机备份" };
        Place(picker, 122, 226, 441, 35);
        restore = ButtonAt("恢复…", 585, 220, 128, 39, Style.Normal, RestoreBackup);
        foreach (Choice action in new[] { reveal, browse, create, restore, chooseAccount }) action.BackColor = Surface;
        Caption("卸载副号入口", 28, 298, 370, 32, 17, true);
        Caption("仅移除已安装的启动器和开始菜单入口。\r\n官方微信、便携版、账号目录、主题和备份都会保留。", 29, 339, 550, 52, 14, false);
        remove = ButtonAt("卸载入口…", 602, 342, 130, 43, Style.Danger, Uninstall);
    }

    private void ChooseAccount()
    {
        using (var dialog = new Form {
            Text = "选择微信副号数据目录", ClientSize = new Size(Px(658), Px(206)), AutoScaleMode = AutoScaleMode.None,
            FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false,
            StartPosition = FormStartPosition.CenterParent, BackColor = Color.White, ShowInTaskbar = false
        })
        {
            Control previousHost = host;
            host = dialog;
            try
            {
                Caption("在微信的设置中查看存储位置。选择 xwechat_files 下对应副号的文件夹。", 22, 13, 612, 45, 14, false);
                var field = new TextBox { Font = UiFont(14, false), Text = accountPath ?? "",
                    AccessibleName = "副号账号目录的完整路径", WordWrap = false };
                Place(field, 22, 74, 482, 31);
                ButtonAt("浏览…", 520, 66, 116, 40, Style.Normal, delegate {
                    using (var directory = new FolderBrowserDialog {
                        Description = "选择 xwechat_files 下对应副号的文件夹",
                        SelectedPath = Directory.Exists(field.Text) ? field.Text :
                            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                        ShowNewFolderButton = false
                    })
                    {
                        if (directory.ShowDialog(dialog) == DialogResult.OK) field.Text = directory.SelectedPath;
                    }
                });
                Label validation = Caption("", 22, 110, 610, 37, 13, false);
                validation.ForeColor = Rust;
                Choice cancel = ButtonAt("取消", 392, 150, 114, 40, Style.Normal, () => dialog.DialogResult = DialogResult.Cancel);
                Choice apply = ButtonAt("确认账号目录", 516, 150, 120, 40, Style.Primary, delegate {
                    try
                    {
                        string path = Path.GetFullPath(field.Text.Trim().Trim('"')).TrimEnd('\\');
                        var service = new ProfileBackups(path, archives, WeChatClient.RequireClosed);
                        bool isAccount = ProfileBackups.IsAccountFolder(path);
                        if (!isAccount && (Directory.Exists(path) || service.List().Count == 0))
                        {
                            validation.Text = "请选择有效的账号子目录，或输入已有备份所对应的原路径。";
                            return;
                        }
                        accountPath = path;
                        backups = service;
                        archivePaths = new string[0];
                        dialog.DialogResult = DialogResult.OK;
                    }
                    catch (Exception error) { validation.Text = error.Message; }
                });
                dialog.CancelButton = cancel;
                dialog.AcceptButton = apply;
            }
            finally { host = previousHost; }
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
        }
        accountText.Text = "所选账号   " + Path.GetFileName(accountPath);
        tips.SetToolTip(accountText, accountPath);
        LoadBackups();
        Hint();
    }

    private static void Reveal(string path)
    {
        if (String.IsNullOrEmpty(path) || !Directory.Exists(path))
            throw new DirectoryNotFoundException("目录尚未创建。");
        using (Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })) { }
    }

    private void LoadBackups()
    {
        string selected = preferredBackup;
        if (selected == null && picker.SelectedIndex >= 0 && picker.SelectedIndex < archivePaths.Length)
            selected = archivePaths[picker.SelectedIndex];
        preferredBackup = null;
        var paths = backups == null ? new string[0] : backups.List().ToArray();
        if (!paths.SequenceEqual(archivePaths) || picker.Items.Count == 0)
        {
            picker.BeginUpdate();
            try
            {
                archivePaths = paths;
                picker.Items.Clear();
                if (paths.Length == 0) picker.Items.Add(backups == null ? "请先选择账号目录" : "该账号暂无备份");
                foreach (string path in paths) picker.Items.Add(ProfileBackups.GetBackupLabel(path));
            }
            finally { picker.EndUpdate(); }
        }
        picker.SelectedIndex = Math.Max(0, Array.IndexOf(paths, selected));
        archiveCount.Text = backups == null ? "尚未选择账号目录" : "共 " + paths.Length + " 份备份";
        UpdateDataActions();
    }

    private void UpdateDataActions()
    {
        bool hasData = accountPath != null && Directory.Exists(accountPath);
        reveal.Enabled = hasData;
        browse.Enabled = Directory.Exists(archives);
        picker.Enabled = archivePaths.Length > 0;
        restore.Enabled = anyWeChat == false && picker.Enabled;
        create.Enabled = anyWeChat == false && hasData;
        remove.Enabled = alive == false && package.Installed;
    }

    private void CreateBackup()
    {
        if (backups == null) return;
        Work("正在复制并校验微信账号数据，请勿打开微信…", delegate {
            using (var guard = new WeChatClient.Guard())
            {
                preferredBackup = backups.Create();
                return "已创建备份 " + ProfileBackups.GetBackupLabel(preferredBackup);
            }
        });
    }

    private void RestoreBackup()
    {
        if (backups == null || picker.SelectedIndex < 0 || picker.SelectedIndex >= archivePaths.Length) return;
        string chosen = archivePaths[picker.SelectedIndex];
        if (!Confirm("将恢复到以下微信账号目录。\r\n" + accountPath +
            "\r\n\r\n如目录已有数据，会先创建安全备份。请确认选中的是副号，并已完全退出所有微信实例。", "备份当前数据并恢复")) return;
        Work("正在校验备份并恢复所选微信账号目录…", delegate {
            using (var guard = new WeChatClient.Guard())
            {
                string safety = backups.Restore(chosen);
                return String.IsNullOrEmpty(safety) ? "已恢复微信账号数据。" : "已恢复。原数据已备份至 " + ProfileBackups.GetBackupLabel(safety);
            }
        });
    }

    private void Uninstall()
    {
        if (!Confirm("确认移除管理器安装的启动器和开始菜单快捷方式？\r\n\r\n官方微信、数据、主题和备份都会保留。", "卸载副号入口")) return;
        Work("正在校验安装记录并卸载副号入口…", delegate {
            using (var guard = new WeChatClient.Guard())
            {
                if (WeChatClient.Running()) throw new InvalidOperationException("请先完全退出副号，再卸载副号入口。");
                package.Uninstall();
                return "副号入口已移除。官方微信和本地数据已保留。";
            }
        });
    }
}
