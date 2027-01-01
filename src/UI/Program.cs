// Entry point: command line, single instance, then the tray icon.

using System;
using System.IO;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Forms = System.Windows.Forms;

namespace OpenAE5.Desktop
{
    static class Program
    {
        static TrayController tray;
        static EndpointState outputs;
        static volatile bool pendingSettings;
        static bool verifyMica;

        [STAThread]
        static int Main(string[] args)
        {
            bool debug = Array.IndexOf(args, "--debug") >= 0;
            if (debug) args = Array.FindAll(args, a => a != "--debug");
            AppLog.Debugging = debug;

            L.LoadFolder(Path.Combine(AppContext.BaseDirectory, "lang"));
            L.Use(AppSettings.Language);

            if (IntPtr.Size != 4)
            {
                Forms.MessageBox.Show(L.T("app.needs_32bit"), "OpenAE5");
                return 1;
            }
            string first = args.Length > 0 ? args[0] : "";
            if (first == "--version" || first == "-v")
            {
                Forms.MessageBox.Show("OpenAE5 " + Forms.Application.ProductVersion, "OpenAE5");
                return 0;
            }
            if (first == "--help" || first == "-h" || first == "/?")
            {
                Forms.MessageBox.Show(L.T("app.help"), "OpenAE5");
                return 0;
            }
            // Used by build.cmd; needs no card. Exit code 0 if Windows granted Mica, 2 if not.
            if (first == "--verify-mica")
            {
                verifyMica = true;
                return Run();
            }
            // The elevated half of "Reset card" in the tray menu. Runs beside the tray app, so before the single-instance check.
            if (first == "--reset-card")
            {
                try { return (int)CardReset.Run(new WindowsResetSystem()); }
                catch (Exception) { return (int)ResetResult.DeviceFailed; }
            }
            if (first.StartsWith("--", StringComparison.Ordinal) && first != "--dump" && first != "--watch")
            {
                Forms.MessageBox.Show(L.F("app.unknown_option", first), "OpenAE5");
                return 1;
            }
            if (first == "--dump")
            {
                bool redact = false; string target = null;
                for (int i = 1; i < args.Length; i++)
                {
                    if (args[i] == "--redact") redact = true;
                    else if (target == null) target = args[i];
                }
                return Diagnostics.Run(target, redact);
            }
            if (first == "--watch")
                return Diagnostics.Watch(args.Length > 1 ? args[1] : null);

            // Single instance. A second start only shows the settings of the first.
            using EventWaitHandle showSettings = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\OpenAE5.ShowSettings");
            using EventWaitHandle startDebug = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\OpenAE5.Debug");
            using Mutex mutex = new Mutex(false, @"Local\OpenAE5.SingleInstance");
            bool only;
            try { only = mutex.WaitOne(0, false); }
            catch (AbandonedMutexException) { only = true; }
            if (!only)
            {
                if (debug) startDebug.Set();
                showSettings.Set();
                return 0;
            }

            RegisteredWaitHandle wait = ThreadPool.RegisterWaitForSingleObject(showSettings,
                delegate { if (tray != null) tray.RequestSettings(); else pendingSettings = true; }, null, Timeout.Infinite, false);
            RegisteredWaitHandle debugWait = ThreadPool.RegisterWaitForSingleObject(startDebug,
                delegate { AppLog.Debugging = true; AppLog.Debug("detailed logging switched on by a second start with --debug"); }, null, Timeout.Infinite, false);
            try
            {
                string endpoint;
                Card.CardStatus status = Card.CardStatus.NotFound;
                try { endpoint = args.Length > 0 ? args[0] : Card.FindEndpoint(out status); }
                catch (Exception) { endpoint = null; }
                if (endpoint == null)
                {
                    Forms.MessageBox.Show(status == Card.CardStatus.SpeakersDisabled ? L.T("app.speakers_disabled")
                                          : L.F("app.no_card", "{0.0.0.00000000}.{GUID}"), "OpenAE5");
                    return 2;
                }
                Card.DigitalOnly = status == Card.CardStatus.DigitalOnly;
                Card.Init(endpoint);
                // An endpoint given on the command line is kept; otherwise the card's outputs are followed.
                outputs = args.Length > 0 ? null : new EndpointState(endpoint, status);
                AppLog.Debug("starting: Windows " + Environment.OSVersion.Version + ", arguments \"" + string.Join(" ", args) + "\", endpoint " + endpoint);

                // Errors in either UI stack are logged and the app keeps running.
                Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.CatchException);
                Forms.Application.ThreadException += (s, e) => ReportCrash(e.Exception);
                // Session hands results back through a WinForms control; Avalonia's message loop delivers them.
                Forms.WindowsFormsSynchronizationContext.AutoInstall = false;
                return Run();
            }
            finally
            {
                wait.Unregister(null);
                debugWait.Unregister(null);
                Card.Close();
                mutex.ReleaseMutex();
            }
        }

        static int Run() => AppBuilder.Configure<App>().UsePlatformDetect()
            .StartWithClassicDesktopLifetime(Array.Empty<string>(), ShutdownMode.OnExplicitShutdown);

        // Called once Avalonia is up, on the UI thread.
        public static void Started(IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (verifyMica) { VerifyMica(desktop); return; }
            Dispatcher.UIThread.UnhandledException += (s, e) => { e.Handled = true; ReportCrash(e.Exception); };
            tray = new TrayController(desktop, outputs);
            desktop.Exit += delegate { tray.Dispose(); tray = null; };
            if (pendingSettings) tray.RequestSettings();
        }

        static void VerifyMica(IClassicDesktopStyleApplicationLifetime desktop)
        {
            Window window = new Window { Title = "OpenAE5", Width = 320, Height = 200 };
            Backdrop.Prepare(window);
            window.Opened += delegate
            {
                Dispatcher.UIThread.Post(() => desktop.Shutdown(window.ActualTransparencyLevel == WindowTransparencyLevel.Mica ? 0 : 2),
                    DispatcherPriority.Background);
            };
            window.Show();
        }

        // Appends the exception to %APPDATA%\OpenAE5\crash.log (best effort) and tells the user.
        static void ReportCrash(Exception ex)
        {
            try
            {
                string path = AppPaths.FileInRoot("crash.log");
                Directory.CreateDirectory(AppPaths.Root());
                FileInfo fi = new FileInfo(path);
                if (fi.Exists && fi.Length > 256 * 1024) File.Delete(path);
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + ex + Environment.NewLine + Environment.NewLine);
            }
            catch (Exception) { }
            AppLog.Add("Unexpected error: " + ex.Message);
            Forms.MessageBox.Show(L.F("app.crash", ex.Message), "OpenAE5");
        }
    }
}
