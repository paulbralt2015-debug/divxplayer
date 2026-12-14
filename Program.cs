using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace DivXPlayerModern
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main(string[] args)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => Report(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Report(e.ExceptionObject as Exception);

            try
            {
                try { SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm(args));
            }
            catch (Exception ex)
            {
                Report(ex);
            }
        }

        /// <summary>Affiche l'erreur complète et l'enregistre dans %AppData%\DivXPlayerModern\erreur.log</summary>
        internal static void Report(Exception ex)
        {
            var sb = new StringBuilder();
            sb.AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("Windows : " + Environment.OSVersion + " — processus " + (Environment.Is64BitProcess ? "64" : "32") + " bits");
            sb.AppendLine(".NET : " + Environment.Version);
            sb.AppendLine();
            sb.AppendLine(ex != null ? ex.ToString() : "Erreur inconnue");

            string logPath = null;
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DivXPlayerModern");
                Directory.CreateDirectory(dir);
                logPath = Path.Combine(dir, "erreur.log");
                File.AppendAllText(logPath, sb + Environment.NewLine + new string('-', 60) + Environment.NewLine);
            }
            catch { }

            string shortMsg = ex != null ? ex.GetType().Name + " : " + ex.Message : "Erreur inconnue";
            try
            {
                MessageBox.Show(
                    "DivX Operational Player a rencontré une erreur.\n\n" + shortMsg +
                    (logPath != null ? "\n\nDétails enregistrés dans :\n" + logPath : ""),
                    "Erreur", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        }
    }
}
