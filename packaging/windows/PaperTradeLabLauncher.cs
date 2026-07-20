using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Threading;

[assembly: AssemblyTitle("PaperTrade Lab Launcher V1.0.1.0")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]

internal static class PaperTradeLabLauncher
{
    private const string Url = "http://127.0.0.1:5080/";

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(IntPtr hWnd, string text, string caption, uint type);

    [STAThread]
    private static void Main()
    {
        try
        {
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string runtime = Path.Combine(root, "runtime", "dotnet.exe");
            string appDir = Path.Combine(root, "app");
            string appDll = Path.Combine(appDir, "PaperTradeLab.dll");

            if (!File.Exists(runtime) || !File.Exists(appDll))
            {
                ShowError("程序文件不完整，请重新安装 PaperTrade Lab。");
                return;
            }

            if (!IsPaperTradeReady())
            {
                ProcessStartInfo server = new ProcessStartInfo();
                server.FileName = runtime;
                server.Arguments = "\"PaperTradeLab.dll\" --urls \"http://127.0.0.1:5080\"";
                server.WorkingDirectory = appDir;
                server.UseShellExecute = false;
                server.CreateNoWindow = true;
                server.WindowStyle = ProcessWindowStyle.Hidden;
                server.EnvironmentVariables["ASPNETCORE_ENVIRONMENT"] = "Production";
                server.EnvironmentVariables["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";

                Process process = Process.Start(server);
                if (process == null)
                {
                    ShowError("无法启动本地服务。");
                    return;
                }
                File.WriteAllText(Path.Combine(root, "papertrade.pid"), process.Id.ToString());

                bool ready = false;
                for (int i = 0; i < 40; i++)
                {
                    if (process.HasExited) break;
                    Thread.Sleep(250);
                    if (IsPaperTradeReady())
                    {
                        ready = true;
                        break;
                    }
                }
                if (!ready)
                {
                    ShowError("服务未能启动。请确认 5080 端口没有被其他程序占用。");
                    return;
                }
            }

            ProcessStartInfo browser = new ProcessStartInfo();
            browser.FileName = Url;
            browser.UseShellExecute = true;
            Process.Start(browser);
        }
        catch (Exception ex)
        {
            ShowError("启动失败：" + ex.Message);
        }
    }

    private static bool IsPaperTradeReady()
    {
        try
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(Url);
            request.Timeout = 800;
            request.ReadWriteTimeout = 800;
            request.Proxy = null;
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            using (StreamReader reader = new StreamReader(response.GetResponseStream()))
            {
                string html = reader.ReadToEnd();
                return response.StatusCode == HttpStatusCode.OK && html.IndexOf("PaperTrade Lab", StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }
        catch
        {
            return false;
        }
    }

    private static void ShowError(string message)
    {
        MessageBox(IntPtr.Zero, message, "PaperTrade Lab", 0x10);
    }
}
