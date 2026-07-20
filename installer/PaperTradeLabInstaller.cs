using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("PaperTrade Lab Setup V1.0.1.0")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]

internal static class PaperTradeLabInstaller
{
    internal const string DisplayVersion = "V1.0.1.0";
    internal const string NumericVersion = "1.0.1.0";
    internal const string ProductMarker = "PaperTradeLab|V1.0.1.0";

    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new InstallerForm());
    }

    private sealed class InstallerForm : Form
    {
        private readonly Panel pathPage = new Panel();
        private readonly Panel progressPage = new Panel();
        private readonly Panel finishPage = new Panel();
        private readonly TextBox pathBox = new TextBox();
        private readonly ProgressBar progressBar = new ProgressBar();
        private readonly Label progressLabel = new Label();
        private readonly Button nextButton = new Button();
        private readonly Button cancelButton = new Button();
        private readonly Button finishButton = new Button();
        private bool busy;
        private string installedPath;

        internal InstallerForm()
        {
            Text = "PaperTrade Lab 安装向导 " + DisplayVersion;
            Icon applicationIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (applicationIcon != null) Icon = applicationIcon;
            ClientSize = new Size(640, 420);
            MinimumSize = MaximumSize = new Size(656, 459);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            Font = new Font("Microsoft YaHei UI", 9F);
            BackColor = Color.White;
            FormClosing += OnFormClosing;

            Panel header = new Panel { Left = 0, Top = 0, Width = 640, Height = 92, BackColor = Color.FromArgb(15, 23, 42) };
            header.Controls.Add(new Label { Left = 28, Top = 20, Width = 450, Height = 34, Text = "PaperTrade Lab 安装向导", ForeColor = Color.White, Font = new Font(Font.FontFamily, 19F, FontStyle.Bold) });
            header.Controls.Add(new Label { Left = 30, Top = 58, Width = 470, Height = 20, Text = "虚拟炒股与投资决策训练平台", ForeColor = Color.FromArgb(148, 163, 184) });
            header.Controls.Add(new Label { Left = 530, Top = 30, Width = 82, Height = 26, Text = DisplayVersion, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.FromArgb(56, 189, 248), BackColor = Color.FromArgb(30, 41, 59), Font = new Font(Font.FontFamily, 9F, FontStyle.Bold) });
            Controls.Add(header);

            Label steps = new Label { Left = 30, Top = 108, Width = 575, Height = 22, Text = "1  选择安装路径     ›     2  安装进度     ›     3  安装完成", ForeColor = Color.FromArgb(71, 85, 105) };
            Controls.Add(steps);

            ConfigurePathPage();
            ConfigureProgressPage();
            ConfigureFinishPage();
            Controls.Add(pathPage);
            Controls.Add(progressPage);
            Controls.Add(finishPage);

            nextButton.SetBounds(430, 368, 88, 32);
            nextButton.Text = "下一步";
            nextButton.BackColor = Color.FromArgb(2, 132, 199);
            nextButton.ForeColor = Color.White;
            nextButton.FlatStyle = FlatStyle.Flat;
            nextButton.Click += delegate { BeginInstall(); };
            Controls.Add(nextButton);

            cancelButton.SetBounds(526, 368, 84, 32);
            cancelButton.Text = "取消";
            cancelButton.Click += delegate { Close(); };
            Controls.Add(cancelButton);

            finishButton.SetBounds(506, 368, 104, 32);
            finishButton.Text = "完成并打开";
            finishButton.BackColor = Color.FromArgb(22, 163, 74);
            finishButton.ForeColor = Color.White;
            finishButton.FlatStyle = FlatStyle.Flat;
            finishButton.Visible = false;
            finishButton.Click += delegate
            {
                try
                {
                    string launcher = Path.Combine(installedPath, "PaperTradeLab.exe");
                    Process.Start(new ProcessStartInfo(launcher) { WorkingDirectory = installedPath, UseShellExecute = true });
                }
                catch (Exception ex) { MessageBox.Show(ex.Message, "启动失败", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                Close();
            };
            Controls.Add(finishButton);
        }

        private void ConfigurePathPage()
        {
            pathPage.SetBounds(30, 142, 580, 205);
            pathPage.Controls.Add(new Label { Left = 0, Top = 0, Width = 560, Height = 28, Text = "选择安装位置", Font = new Font(Font.FontFamily, 13F, FontStyle.Bold), ForeColor = Color.FromArgb(15, 23, 42) });
            pathPage.Controls.Add(new Label { Left = 0, Top = 38, Width = 560, Height = 42, Text = "请选择 PaperTrade Lab 的安装目录。已有版本的数据会在覆盖安装时保留。", ForeColor = Color.FromArgb(71, 85, 105) });
            pathBox.SetBounds(0, 93, 450, 30);
            pathBox.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PaperTradeLab");
            pathPage.Controls.Add(pathBox);
            Button browse = new Button { Left = 462, Top = 91, Width = 92, Height = 30, Text = "浏览…" };
            browse.Click += delegate
            {
                using (FolderBrowserDialog dialog = new FolderBrowserDialog())
                {
                    dialog.Description = "选择 PaperTrade Lab 安装目录";
                    dialog.SelectedPath = Directory.Exists(pathBox.Text) ? pathBox.Text : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    if (dialog.ShowDialog(this) == DialogResult.OK) pathBox.Text = dialog.SelectedPath;
                }
            };
            pathPage.Controls.Add(browse);
            pathPage.Controls.Add(new Label { Left = 0, Top = 137, Width = 560, Height = 48, Text = "提示：请选择空目录、现有 PaperTrade Lab 目录，或创建一个名为 PaperTradeLab 的新目录。", ForeColor = Color.FromArgb(100, 116, 139) });
        }

        private void ConfigureProgressPage()
        {
            progressPage.SetBounds(30, 142, 580, 205);
            progressPage.Visible = false;
            progressPage.Controls.Add(new Label { Left = 0, Top = 0, Width = 560, Height = 28, Text = "正在安装", Font = new Font(Font.FontFamily, 13F, FontStyle.Bold), ForeColor = Color.FromArgb(15, 23, 42) });
            progressLabel.SetBounds(0, 50, 560, 44);
            progressLabel.Text = "正在准备安装…";
            progressLabel.ForeColor = Color.FromArgb(71, 85, 105);
            progressPage.Controls.Add(progressLabel);
            progressBar.SetBounds(0, 105, 554, 28);
            progressBar.Minimum = 0;
            progressBar.Maximum = 100;
            progressPage.Controls.Add(progressBar);
            progressPage.Controls.Add(new Label { Left = 0, Top = 150, Width = 560, Height = 40, Text = "安装期间请不要关闭计算机。", ForeColor = Color.FromArgb(100, 116, 139) });
        }

        private void ConfigureFinishPage()
        {
            finishPage.SetBounds(30, 142, 580, 205);
            finishPage.Visible = false;
            finishPage.Controls.Add(new Label { Left = 0, Top = 0, Width = 560, Height = 35, Text = "✓  安装完成", Font = new Font(Font.FontFamily, 16F, FontStyle.Bold), ForeColor = Color.FromArgb(22, 163, 74) });
            finishPage.Controls.Add(new Label { Left = 0, Top = 55, Width = 560, Height = 65, Text = "PaperTrade Lab " + DisplayVersion + " 已安装成功。\n点击“完成并打开”后，将启动本地服务并在默认浏览器中打开软件。", ForeColor = Color.FromArgb(51, 65, 85) });
            finishPage.Controls.Add(new Label { Left = 0, Top = 140, Width = 560, Height = 32, Text = "桌面和开始菜单中已经创建快捷方式。", ForeColor = Color.FromArgb(100, 116, 139) });
        }

        private void BeginInstall()
        {
            string fullPath;
            try { fullPath = ValidateInstallPath(pathBox.Text); }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "安装路径不可用", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            busy = true;
            installedPath = fullPath;
            ControlBox = false;
            pathPage.Visible = false;
            progressPage.Visible = true;
            finishPage.Visible = false;
            nextButton.Visible = false;
            cancelButton.Visible = false;
            progressBar.Value = 0;

            Task.Factory.StartNew(delegate
            {
                try
                {
                    InstallProduct(fullPath, ReportProgress);
                    BeginInvoke((MethodInvoker)delegate
                    {
                        busy = false;
                        progressPage.Visible = false;
                        finishPage.Visible = true;
                        finishButton.Visible = true;
                        progressBar.Value = 100;
                    });
                }
                catch (Exception ex)
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        busy = false;
                        ControlBox = true;
                        progressPage.Visible = false;
                        pathPage.Visible = true;
                        nextButton.Visible = true;
                        cancelButton.Visible = true;
                        MessageBox.Show(this, ex.Message, "安装失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    });
                }
            }, TaskCreationOptions.LongRunning);
        }

        private void ReportProgress(int value, string text)
        {
            if (IsDisposed) return;
            BeginInvoke((MethodInvoker)delegate
            {
                progressBar.Value = Math.Max(0, Math.Min(100, value));
                progressLabel.Text = text;
            });
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (busy)
            {
                e.Cancel = true;
                MessageBox.Show(this, "安装正在进行，请等待安装完成。", "PaperTrade Lab", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }

    private static string ValidateInstallPath(string requestedPath)
    {
        if (String.IsNullOrWhiteSpace(requestedPath)) throw new InvalidOperationException("请选择安装目录。");
        string fullPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(requestedPath)).TrimEnd(Path.DirectorySeparatorChar);
        string root = Path.GetPathRoot(fullPath).TrimEnd(Path.DirectorySeparatorChar);
        if (fullPath.Equals(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("不能直接安装到磁盘根目录。");

        if (Directory.Exists(fullPath))
        {
            string[] entries = Directory.GetFileSystemEntries(fullPath);
            bool existingProduct = File.Exists(Path.Combine(fullPath, ".papertrade-product")) ||
                File.Exists(Path.Combine(fullPath, "PaperTradeLab.exe")) ||
                File.Exists(Path.Combine(fullPath, "app", "PaperTradeLab.dll"));
            if (entries.Length > 0 && !existingProduct) throw new InvalidOperationException("所选目录不是空目录，也不是已有的 PaperTrade Lab 安装目录。请重新选择。");
        }
        else Directory.CreateDirectory(fullPath);

        string probe = Path.Combine(fullPath, ".papertrade-write-test");
        try { File.WriteAllText(probe, "test"); File.Delete(probe); }
        catch { throw new UnauthorizedAccessException("当前用户无权写入该目录，请选择其他位置。"); }
        return fullPath;
    }

    private static void InstallProduct(string installDir, Action<int, string> report)
    {
        string tempZip = Path.Combine(Path.GetTempPath(), "PaperTradeLab-" + Guid.NewGuid().ToString("N") + ".zip");
        string backup = Path.Combine(Path.GetTempPath(), "PaperTradeLab-Data-" + Guid.NewGuid().ToString("N") + ".json");
        bool backedUp = false;
        bool backupSafeToDelete = false;
        try
        {
            report(5, "正在停止旧版本后台服务…");
            StopInstalledProcesses(installDir);

            string existingData = Path.Combine(installDir, "app", "data", "papertrade.json");
            if (File.Exists(existingData)) { File.Copy(existingData, backup, true); backedUp = true; }

            report(15, "正在清理旧版本程序文件…");
            DeleteDirectoryWithRetry(installDir);
            Directory.CreateDirectory(installDir);

            report(24, "正在读取内置安装文件…");
            using (Stream resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("PaperTradeLab.Payload"))
            {
                if (resource == null) throw new InvalidDataException("安装包内部文件缺失。");
                using (FileStream output = File.Create(tempZip)) resource.CopyTo(output);
            }

            ExtractPayload(tempZip, installDir, report);

            report(82, "正在恢复模拟账户与训练记录…");
            if (backedUp)
            {
                string dataDir = Path.Combine(installDir, "app", "data");
                Directory.CreateDirectory(dataDir);
                File.Copy(backup, Path.Combine(dataDir, "papertrade.json"), true);
                backupSafeToDelete = true;
            }

            File.WriteAllText(Path.Combine(installDir, ".papertrade-product"), ProductMarker);
            string launcher = Path.Combine(installDir, "PaperTradeLab.exe");
            string uninstaller = Path.Combine(installDir, "PaperTradeLab.Uninstaller.exe");
            if (!File.Exists(launcher) || !File.Exists(uninstaller)) throw new InvalidDataException("安装文件不完整。");

            report(90, "正在创建桌面和开始菜单快捷方式…");
            CreateShortcuts(installDir, launcher);
            report(96, "正在注册卸载程序…");
            RegisterUninstaller(installDir, launcher, uninstaller);
            report(100, "安装完成。");
        }
        catch (Exception installError)
        {
            if (backedUp)
            {
                try
                {
                    string dataDir = Path.Combine(installDir, "app", "data");
                    Directory.CreateDirectory(dataDir);
                    File.Copy(backup, Path.Combine(dataDir, "papertrade.json"), true);
                    backupSafeToDelete = true;
                }
                catch (Exception restoreError)
                {
                    throw new AggregateException("安装失败，并且无法自动恢复原有模拟账户数据。数据备份保留在：" + backup, installError, restoreError);
                }
            }
            throw;
        }
        finally
        {
            TryDeleteFile(tempZip);
            if (!backedUp || backupSafeToDelete) TryDeleteFile(backup);
        }
    }

    private static void ExtractPayload(string zipPath, string installDir, Action<int, string> report)
    {
        string safeRoot = Path.GetFullPath(installDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        using (ZipArchive archive = ZipFile.OpenRead(zipPath))
        {
            int total = Math.Max(1, archive.Entries.Count);
            for (int index = 0; index < archive.Entries.Count; index++)
            {
                ZipArchiveEntry entry = archive.Entries[index];
                string destination = Path.GetFullPath(Path.Combine(installDir, entry.FullName));
                if (!destination.StartsWith(safeRoot, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("安装包包含不安全的路径。");
                if (String.IsNullOrEmpty(entry.Name)) Directory.CreateDirectory(destination);
                else
                {
                    string parent = Path.GetDirectoryName(destination);
                    if (!String.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                    entry.ExtractToFile(destination, true);
                }
                int value = 28 + (int)Math.Round((index + 1) * 50.0 / total);
                report(value, "正在安装程序文件… " + (index + 1) + " / " + total);
            }
        }
    }

    private static void StopInstalledProcesses(string installDir)
    {
        string pidFile = Path.Combine(installDir, "papertrade.pid");
        if (File.Exists(pidFile))
        {
            int savedPid;
            if (Int32.TryParse(File.ReadAllText(pidFile).Trim(), out savedPid)) StopProcess(savedPid);
        }
        foreach (Process process in Process.GetProcesses())
        {
            try
            {
                string path = process.MainModule.FileName;
                if (path.StartsWith(installDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) StopProcess(process.Id);
            }
            catch { }
            finally { process.Dispose(); }
        }
    }

    private static void StopProcess(int processId)
    {
        if (processId == Process.GetCurrentProcess().Id) return;
        try { using (Process process = Process.GetProcessById(processId)) { process.Kill(); process.WaitForExit(10000); } } catch { }
    }

    private static void DeleteDirectoryWithRetry(string path)
    {
        Exception last = null;
        for (int attempt = 1; attempt <= 30; attempt++)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, true); if (!Directory.Exists(path)) return; }
            catch (Exception ex) { last = ex; }
            Thread.Sleep(500);
        }
        throw new IOException("旧版本目录仍被其他程序占用，请关闭相关程序后重试。", last);
    }

    private static void CreateShortcuts(string installDir, string launcher)
    {
        Type shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType == null) throw new InvalidOperationException("Windows 快捷方式服务不可用。");
        dynamic shell = Activator.CreateInstance(shellType);
        dynamic desktop = shell.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "PaperTrade Lab.lnk"));
        desktop.TargetPath = launcher; desktop.WorkingDirectory = installDir; desktop.Description = "PaperTrade Lab " + DisplayVersion; desktop.Save();
        Marshal.FinalReleaseComObject(desktop);
        string menuDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "PaperTrade Lab");
        Directory.CreateDirectory(menuDir);
        dynamic menu = shell.CreateShortcut(Path.Combine(menuDir, "PaperTrade Lab " + DisplayVersion + ".lnk"));
        menu.TargetPath = launcher; menu.WorkingDirectory = installDir; menu.Description = "PaperTrade Lab " + DisplayVersion; menu.Save();
        Marshal.FinalReleaseComObject(menu);
        Marshal.FinalReleaseComObject(shell);
    }

    private static void RegisterUninstaller(string installDir, string launcher, string uninstaller)
    {
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\PaperTradeLab"))
        {
            if (key == null) throw new InvalidOperationException("无法注册卸载程序。");
            key.SetValue("DisplayName", "PaperTrade Lab " + DisplayVersion);
            key.SetValue("DisplayVersion", NumericVersion);
            key.SetValue("Publisher", "PaperTrade Lab Local Build");
            key.SetValue("DisplayIcon", launcher);
            key.SetValue("InstallLocation", installDir);
            key.SetValue("UninstallString", "\"" + uninstaller + "\"");
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
    }

    private static void TryDeleteFile(string path) { try { if (File.Exists(path)) File.Delete(path); } catch { } }
}
