using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("ClearC")]
[assembly: System.Reflection.AssemblyDescription("Portable Windows system drive cleanup")]
[assembly: System.Reflection.AssemblyProduct("ClearC")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]

namespace ClearC
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool owned;
            using (var instance = new Mutex(true, @"Local\ClearC.SingleInstance", out owned))
            {
                if (!owned) return;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var main = new MainWindow())
                {
                    Application.Run(main);
                }
                instance.ReleaseMutex();
            }
        }

        internal static Process StartWindows(string executable, string arguments = "", bool elevated = false)
        {
            var settings = new ProcessStartInfo(Native.SystemExecutable(executable), arguments)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.Combine(Native.WindowsDirectory(), "System32"),
                Verb = elevated ? "runas" : "open"
            };
            return Process.Start(settings);
        }

        internal static void OpenSettings(string uri)
        {
            using (Process process = Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })) { }
        }
    }
}
