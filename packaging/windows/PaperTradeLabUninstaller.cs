using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("PaperTrade Lab Uninstaller V1.0.1.0")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]

internal static class PaperTradeLabUninstaller
{
    private const string DisplayVersion = "V1.0.1.0";

    [STAThread]
    private static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try
        {
            if (args.Length == 2 && args[0] == "--worker")
            {
                Application.Run(new UninstallForm(args[1]));
                return;
            }

            string root = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
            string tempExe = Path.Combine(Path.GetTempPath(), "PaperTradeLab-Uninstaller-" + Guid.NewGuid().ToString("N") + ".exe");
            File.Copy(Process.GetCurrentProcess().MainModule.FileName, tempExe, true);
            Process.Start(new ProcessStartInfo(tempExe, "--worker \"" + root + "\"") { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "卸载程序启动失败", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private sealed class UninstallForm : Form
    {
        private readonly string installDir;
        private readonly Label statusLabel = new Label();
        private readonly ProgressBar progressBar = new ProgressBar();
        private readonly Button confirmButton = new Button();
        private readonly Button cancelButton = new Button();
        private readonly Button finishButton = new Button();
        private bool busy;
        private bool selfDeleteScheduled;

        internal UninstallForm(string root)
        {
            installDir = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
            Text = "卸载 PaperTrade Lab " + DisplayVersion;
            Icon applicationIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (applicationIcon != null) Icon = applicationIcon;
            ClientSize = new Size(610, 350);
            MinimumSize = MaximumSize = new Size(626, 389);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            Font = new Font("Microsoft YaHei UI", 9F);
            BackColor = Color.White;
            FormClosing += OnFormClosing;

            Panel header = new Panel { Left = 0, Top = 0, Width = 610, Height = 86, BackColor = Color.FromArgb(127, 29, 29) };
            header.Controls.Add(new Label { Left = 26, Top = 18, Width = 430, Height = 32, Text = "卸载 PaperTrade Lab", ForeColor = Color.White, Font = new Font(Font.FontFamily, 18F, FontStyle.Bold) });
            header.Controls.Add(new Label { Left = 28, Top = 54, Width = 400, Height = 20, Text = "将从此电脑中移除程序和本地训练数据", ForeColor = Color.FromArgb(254, 202, 202) });
            header.Controls.Add(new Label { Left = 500, Top = 28, Width = 82, Height = 24, Text = DisplayVersion, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.White, BackColor = Color.FromArgb(153, 27, 27) });
            Controls.Add(header);

            Controls.Add(new Label { Left = 28, Top = 106, Width = 540, Height = 30, Text = "确认卸载", Font = new Font(Font.FontFamily, 13F, FontStyle.Bold), ForeColor = Color.FromArgb(15, 23, 42) });
            Controls.Add(new Label { Left = 28, Top = 143, Width = 545, Height = 45, Text = "点击“确认卸载”后将删除程序、模拟账户和训练记录。开始卸载后不能取消或关闭窗口。", ForeColor = Color.FromArgb(71, 85, 105) });
            Controls.Add(new Label { Left = 28, Top = 190, Width = 545, Height = 22, Text = "安装位置：" + installDir, ForeColor = Color.FromArgb(100, 116, 139), AutoEllipsis = true });

            statusLabel.SetBounds(28, 224, 545, 28);
            statusLabel.Text = "请选择确认卸载或取消。";
            statusLabel.ForeColor = Color.FromArgb(71, 85, 105);
            Controls.Add(statusLabel);

            progressBar.SetBounds(28, 258, 545, 24);
            progressBar.Visible = false;
            Controls.Add(progressBar);

            confirmButton.SetBounds(396, 302, 92, 32);
            confirmButton.Text = "确认卸载";
            confirmButton.BackColor = Color.FromArgb(185, 28, 28);
            confirmButton.ForeColor = Color.White;
            confirmButton.FlatStyle = FlatStyle.Flat;
            confirmButton.Click += delegate { BeginUninstall(); };
            Controls.Add(confirmButton);

            cancelButton.SetBounds(498, 302, 76, 32);
            cancelButton.Text = "取消";
            cancelButton.Click += delegate { ScheduleSelfDelete(); Close(); };
            Controls.Add(cancelButton);

            finishButton.SetBounds(486, 302, 88, 32);
            finishButton.Text = "完成";
            finishButton.BackColor = Color.FromArgb(22, 163, 74);
            finishButton.ForeColor = Color.White;
            finishButton.FlatStyle = FlatStyle.Flat;
            finishButton.Visible = false;
            finishButton.Click += delegate { ScheduleSelfDelete(); Close(); };
            Controls.Add(finishButton);
        }

        private void BeginUninstall()
        {
            busy = true;
            ControlBox = false;
            confirmButton.Visible = false;
            cancelButton.Visible = false;
            progressBar.Visible = true;
            progressBar.Value = 0;
            statusLabel.Text = "正在准备卸载…";

            Task.Factory.StartNew(delegate
            {
                try
                {
                    UninstallProduct(installDir, ReportProgress);
                    BeginInvoke((MethodInvoker)delegate
                    {
                        busy = false;
                        progressBar.Value = 100;
                        statusLabel.Text = "卸载完成。点击“完成”退出卸载程序。";
                        statusLabel.ForeColor = Color.FromArgb(22, 163, 74);
                        finishButton.Visible = true;
                    });
                }
                catch (Exception ex)
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        busy = false;
                        ControlBox = true;
                        statusLabel.Text = "卸载失败，可点击重试。日志位于系统临时目录。";
                        statusLabel.ForeColor = Color.FromArgb(185, 28, 28);
                        confirmButton.Text = "重试";
                        confirmButton.Visible = true;
                        cancelButton.Text = "关闭";
                        cancelButton.Visible = true;
                        MessageBox.Show(this, ex.Message + "\n\n日志：" + Path.Combine(Path.GetTempPath(), "PaperTradeLab-Uninstall.log"), "卸载失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    });
                }
            }, TaskCreationOptions.LongRunning);
        }

        private void ReportProgress(int value, string text)
        {
            if (IsDisposed) return;
            BeginInvoke((MethodInvoker)delegate { progressBar.Value = Math.Max(0, Math.Min(100, value)); statusLabel.Text = text; });
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (busy)
            {
                e.Cancel = true;
                MessageBox.Show(this, "卸载已经开始，必须等待卸载完成。", "PaperTrade Lab", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else ScheduleSelfDelete();
        }

        private void ScheduleSelfDelete()
        {
            if (selfDeleteScheduled) return;
            selfDeleteScheduled = true;
            try
            {
                string executable = Process.GetCurrentProcess().MainModule.FileName;
                ProcessStartInfo cleanup = new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 >nul & del /f /q \"" + executable + "\"");
                cleanup.UseShellExecute = false;
                cleanup.CreateNoWindow = true;
                cleanup.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(cleanup);
            }
            catch { }
        }
    }

    private static void UninstallProduct(string root, Action<int, string> report)
    {
        string log = Path.Combine(Path.GetTempPath(), "PaperTradeLab-Uninstall.log");
        try
        {
            string marker = Path.Combine(root, ".papertrade-product");
            bool knownProduct = File.Exists(marker) || File.Exists(Path.Combine(root, "PaperTradeLab.exe")) || File.Exists(Path.Combine(root, "app", "PaperTradeLab.dll"));
            if (!knownProduct) throw new InvalidOperationException("所选目录不是有效的 PaperTrade Lab 安装目录。为了保护其他文件，卸载已停止。");

            AppendLog(log, "Starting uninstall from " + root);
            report(8, "正在停止 PaperTrade Lab 后台服务…");
            StopInstalledProcesses(root, log);
            report(22, "后台服务已停止，正在释放程序文件…");
            Thread.Sleep(400);

            Exception last = null;
            for (int attempt = 1; attempt <= 30; attempt++)
            {
                try
                {
                    if (Directory.Exists(root)) Directory.Delete(root, true);
                    if (!Directory.Exists(root)) { last = null; break; }
                }
                catch (Exception ex) { last = ex; AppendLog(log, "Delete attempt " + attempt + " failed: " + ex.Message); }
                report(22 + Math.Min(63, attempt * 3), "正在删除程序文件… 第 " + attempt + " 次检查");
                Thread.Sleep(500);
            }
            if (Directory.Exists(root)) throw new IOException("安装目录仍被其他程序占用。" + (last == null ? "" : " " + last.Message));

            report(90, "正在清理桌面和开始菜单快捷方式…");
            TryDeleteFile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "PaperTrade Lab.lnk"));
            TryDeleteDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "PaperTrade Lab"));
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\PaperTradeLab", false); } catch { }
            report(100, "卸载完成。");
            AppendLog(log, "Uninstall completed");
        }
        catch (Exception ex) { AppendLog(log, "Uninstall failed: " + ex.Message); throw; }
    }

    private static void StopInstalledProcesses(string root, string log)
    {
        string pidFile = Path.Combine(root, "papertrade.pid");
        if (File.Exists(pidFile))
        {
            int savedPid;
            if (Int32.TryParse(File.ReadAllText(pidFile).Trim(), out savedPid)) StopProcess(savedPid, log);
        }
        foreach (Process process in Process.GetProcesses())
        {
            try
            {
                string path = process.MainModule.FileName;
                if (path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) StopProcess(process.Id, log);
            }
            catch { }
            finally { process.Dispose(); }
        }
    }

    private static void StopProcess(int processId, string log)
    {
        if (processId == Process.GetCurrentProcess().Id) return;
        try { using (Process process = Process.GetProcessById(processId)) { AppendLog(log, "Stopping process " + processId); process.Kill(); process.WaitForExit(10000); } } catch { }
    }

    private static void TryDeleteFile(string path) { try { if (File.Exists(path)) File.Delete(path); } catch { } }
    private static void TryDeleteDirectory(string path) { try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { } }
    private static void AppendLog(string log, string message) { try { File.AppendAllText(log, DateTime.Now.ToString("u") + " " + message + Environment.NewLine); } catch { } }
}
