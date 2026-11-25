using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace MacOSTahoe
{
    /// <summary>
    /// Owns a WH_KEYBOARD_LL hook on a dedicated STA thread that runs its own message loop.
    ///
    /// Why: a low-level keyboard hook is invoked on the thread that installed it, and Windows
    /// drops the callback (and with it the keystroke) when that thread is busy longer than
    /// LowLevelHooksTimeout. Installing the hook on the WPF UI thread therefore turned every
    /// layout pass or animation hitch into a system-wide keyboard stall. The hook thread is
    /// independent here: the UI can block as long as it likes while input keeps flowing.
    /// </summary>
    public sealed class KeyboardHookHost : IDisposable
    {
        private const int WH_KEYBOARD_LL = 13;
        private const uint WM_QUIT = 0x0012;

        private readonly Func<int, IntPtr, IntPtr, bool> _handler;
        private readonly NativeMethods.LowLevelKeyboardProc _proc; // held in a field so the GC keeps the thunk alive
        private readonly ManualResetEvent _ready = new ManualResetEvent(false);

        private Thread _thread;
        private uint _threadId;
        private IntPtr _hook = IntPtr.Zero;
        private volatile bool _disposed;
        private long _eventCount;

        /// <param name="handler">Returns true to swallow the keystroke, false to pass it on.</param>
        public KeyboardHookHost(Func<int, IntPtr, IntPtr, bool> handler)
        {
            if (handler == null) throw new ArgumentNullException("handler");
            _handler = handler;
            _proc = new NativeMethods.LowLevelKeyboardProc(HookProc);
        }

        /// <summary>Number of key events seen by the hook; useful for diagnostics.</summary>
        public long EventCount
        {
            get { return Interlocked.Read(ref _eventCount); }
        }

        private static readonly object TraceLock = new object();

        private static void Trace(string message)
        {
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TahoeShell");
                Directory.CreateDirectory(dir);
                string logPath = Path.Combine(dir, "hook.log");
                string line = "[" + DateTime.Now.ToString("HH:mm:ss.fff") + "] " + message + Environment.NewLine;
                lock (TraceLock)
                {
                    FileInfo fi = new FileInfo(logPath);
                    if (fi.Exists && fi.Length > 1024 * 1024) fi.Delete();
                    File.AppendAllText(logPath, line);
                }
            }
            catch { }
        }

        public static void TraceAsync(string message)
        {
            try
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    Trace(message);
                });
            }
            catch { }
        }

        public bool IsInstalled
        {
            get { return _hook != IntPtr.Zero; }
        }

        public bool Start()
        {
            if (_disposed || _thread != null) return IsInstalled;

            _thread = new Thread(ThreadMain);
            _thread.IsBackground = true;
            _thread.Name = "Tahoe keyboard hook";
            _thread.Priority = ThreadPriority.Highest;
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();

            // Message-only threads need a queue before PostThreadMessage works; waiting for
            // SetWindowsHookEx here also creates one and bounds the startup latency.
            _ready.WaitOne(3000);
            return _hook != IntPtr.Zero;
        }

        private void ThreadMain()
        {
            _threadId = NativeMethods.GetCurrentThreadId();
            try
            {
                IntPtr module = NativeMethods.GetModuleHandle(null);
                _hook = NativeMethods.SetWindowsHookEx(WH_KEYBOARD_LL, _proc, module, 0);
                if (_hook == IntPtr.Zero)
                {
                    Trace("SetWindowsHookEx failed: err=" + Marshal.GetLastWin32Error() + " module=" + module);
                }
                else
                {
                    Trace("hook installed on thread " + _threadId);
                }
            }
            catch (Exception ex)
            {
                _hook = IntPtr.Zero;
                Trace("SetWindowsHookEx threw: " + ex);
            }
            _ready.Set();

            if (_hook == IntPtr.Zero) return;

            NativeMethods.MSG msg;
            int result;
            while ((result = NativeMethods.GetMessage(out msg, IntPtr.Zero, 0, 0)) > 0)
            {
                NativeMethods.TranslateMessage(ref msg);
                NativeMethods.DispatchMessage(ref msg);
            }
            Trace("hook loop ended: GetMessage=" + result + " err=" + Marshal.GetLastWin32Error() + " events=" + EventCount);

            if (_hook != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(_hook);
                _hook = IntPtr.Zero;
            }
        }

        private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && !_disposed)
            {
                Interlocked.Increment(ref _eventCount);
                bool swallow = false;
                long t0 = Stopwatch.GetTimestamp();
                try
                {
                    swallow = _handler(nCode, wParam, lParam);
                }
                catch
                {
                    // A broken handler must never wedge system input.
                }
                long elapsedMs = (Stopwatch.GetTimestamp() - t0) * 1000L / Stopwatch.Frequency;
                if (elapsedMs >= 50)
                {
                    int vk = 0;
                    try { vk = Marshal.ReadInt32(lParam); } catch { }
                    TraceAsync("slow hook callback: " + elapsedMs + "ms vk=" + vk);
                }
                if (swallow) return (IntPtr)1;
            }
            return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            try
            {
                if (_threadId != 0)
                {
                    NativeMethods.PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
                }
            }
            catch { }

            try
            {
                if (_thread != null && !_thread.Join(1500) && _hook != IntPtr.Zero)
                {
                    NativeMethods.UnhookWindowsHookEx(_hook);
                    _hook = IntPtr.Zero;
                }
            }
            catch { }

            try { _ready.Close(); } catch { }
        }
    }
}
