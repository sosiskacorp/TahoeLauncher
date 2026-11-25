using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using IOPath = System.IO.Path;
using WpfPath = System.Windows.Shapes.Path;

namespace MacOSTahoe
{
    public static class Program
    {
        private static readonly object CrashLogLock = new object();

        /// <summary>
        /// Persists an unexpected exception so it can be diagnosed after the fact; the shell
        /// has no console and an unhandled exception used to leave no trace but an Event Log entry.
        /// </summary>
        private static void LogCrash(string source, Exception ex)
        {
            try
            {
                string dir = IOPath.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TahoeShell");
                Directory.CreateDirectory(dir);
                string path = IOPath.Combine(dir, "crash.log");

                StringBuilder sb = new StringBuilder();
                sb.Append('[').Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append("] ").Append(source).AppendLine();
                sb.AppendLine(ex == null ? "unknown exception" : ex.ToString());
                sb.AppendLine(new string('-', 70));

                lock (CrashLogLock)
                {
                    FileInfo fi = new FileInfo(path);
                    if (fi.Exists && fi.Length > 1024 * 1024) fi.Delete();
                    File.AppendAllText(path, sb.ToString());
                }
            }
            catch { }
        }

        [STAThread]
        public static void Main(string[] args)
        {
            try { NativeMethods.SetProcessDpiAwareness(2); }
            catch { try { NativeMethods.SetProcessDPIAware(); } catch { } }

            bool quitOnly = false;
            int replacePid = 0;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i].ToLowerInvariant();
                    if (a == "--quit" || a == "-x" || a == "--restore" || a == "-r")
                    {
                        quitOnly = true;
                    }
                    else if (a == "--replace" && i + 1 < args.Length)
                    {
                        int parsedPid;
                        if (int.TryParse(args[i + 1], out parsedPid) && parsedPid > 0)
                        {
                            replacePid = parsedPid;
                        }
                        i++;
                    }
                }
            }

            // P0: Register emergency crash recovery handlers to restore Taskbar & WorkArea
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                LogCrash("AppDomain", e.ExceptionObject as Exception);
                NativeMethods.RestoreAllNativeShell();
            };
            AppDomain.CurrentDomain.ProcessExit += delegate(object s, EventArgs e)
            {
                if (ShellController.Instance != null && !ShellController.Instance.IsCleanShutdown)
                {
                    NativeMethods.RestoreAllNativeShell();
                }
            };

            int myPid = 0;
            using (Process self = Process.GetCurrentProcess())
            {
                myPid = self.Id;
            }
            if (replacePid > 0 && replacePid != myPid)
            {
                try
                {
                    using (Process prevProc = Process.GetProcessById(replacePid))
                    {
                        prevProc.WaitForExit(2000);
                    }
                }
                catch { }
            }
            Process[] existing = Process.GetProcessesByName("MacOSTahoe");
            for (int i = 0; i < existing.Length; i++)
            {
                Process p = existing[i];
                try
                {
                    if (p.Id != myPid)
                    {
                        p.Kill();
                        p.WaitForExit(500);
                    }
                }
                catch { }
                finally
                {
                    try { p.Dispose(); } catch { }
                }
            }

            if (quitOnly)
            {
                NativeMethods.RestoreAllNativeShell();
                return;
            }

            Mutex mutex = null;
            bool hasHandle = false;
            try
            {
                mutex = new Mutex(false, "Local\\MacOSTahoeLauncher_SingleInstance");
                try { hasHandle = mutex.WaitOne(500, false); }
                catch (AbandonedMutexException) { hasHandle = true; }

                if (!hasHandle) return;

                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
                {
                    LogCrash("Dispatcher", e.Exception);
                    // The shell (dock, menu bar, hidden taskbar) must survive one faulty
                    // callback: swallowing it here is far cheaper than losing the desktop.
                    e.Handled = true;
                };

                NetworkHelper.Initialize();
                BluetoothHelper.Initialize();
                ShellController controller = new ShellController();
                controller.Start(args);
                app.Run();
            }
            finally
            {
                if (hasHandle && mutex != null)
                {
                    try { mutex.ReleaseMutex(); } catch { }
                }
                if (mutex != null) mutex.Dispose();
            }
        }
    }
}
