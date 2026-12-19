using System;
using System.Threading;
using System.Windows.Forms;

namespace Win11Tweak
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => ShowError(e.Exception);

            using (var mutex = new Mutex(true, "Win11Tweak.SingleInstance", out bool first))
            {
                if (!first)
                {
                    MessageBox.Show("Win11 Tweak is already running.", "Win11 Tweak",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Application.Run(new MainForm());
            }
        }

        static void ShowError(Exception ex)
        {
            MessageBox.Show("Unexpected error:\n\n" + ex.Message, "Win11 Tweak",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
