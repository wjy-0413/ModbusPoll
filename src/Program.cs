using System;
using System.IO;
using System.Windows.Forms;

namespace ModbusPoll
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += OnThreadException;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

            bool demo = HasArgument(args, "--demo");
            string configPath = GetArgumentValue(args, "--config");
            string language = GetArgumentValue(args, "--lang");

            if (HasArgument(args, "--selftest"))
            {
                string directory = Path.GetDirectoryName(Application.ExecutablePath);
                Environment.ExitCode = SelfTest.Run(directory);
                return;
            }

            SimulatedSlave slave = null;
            if (demo)
            {
                slave = new SimulatedSlave(15020, 1);
                try
                {
                    slave.Start();
                }
                catch (Exception ex)
                {
                    Console.WriteLine("演示从站启动失败：" + ex.Message);
                }
            }

            try
            {
                Application.Run(new MainForm(demo, configPath, language));
            }
            finally
            {
                if (slave != null) slave.Dispose();
            }
        }

        private static bool HasArgument(string[] args, string expected)
        {
            if (args == null) return false;
            foreach (string arg in args)
            {
                if (string.Equals(arg, expected, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static string GetArgumentValue(string[] args, string name)
        {
            if (args == null) return null;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    string value = args[i + 1];
                    if (!string.IsNullOrEmpty(value)) return value;
                }
            }
            return null;
        }

        private static void OnThreadException(object sender, System.Threading.ThreadExceptionEventArgs e)
        {
            ShowError(e.Exception);
        }

        private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            ShowError(e.ExceptionObject as Exception);
        }

        private static void ShowError(Exception ex)
        {
            if (ex == null) return;
            try
            {
                string path = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "error.log");
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " +
                    ex.GetType().Name + ": " + ex.Message + Environment.NewLine + ex.StackTrace + Environment.NewLine);
                Exception inner = ex.InnerException;
                while (inner != null)
                {
                    File.AppendAllText(path, "  ---> " + inner.GetType().Name + ": " + inner.Message + Environment.NewLine +
                        inner.StackTrace + Environment.NewLine);
                    inner = inner.InnerException;
                }
            }
            catch (Exception) { }

            try
            {
                MessageBox.Show(ex.Message, "Modbus Poll", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception) { }
        }
    }
}
