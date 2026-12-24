// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Main.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : GUI.
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General Public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General Public License for more details.
//
//     You should have received a copy of the GNU General Public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Sentry;

namespace Aaru.Gui;

public static class Main
{
    public static int Start(string[] args)
    {
        // Nothing that goes wrong may be swallowed silently: it is reported and also written to the error output
        AppDomain.CurrentDomain.UnhandledException += static (_, e) =>
            WriteError("Unhandled exception", e.ExceptionObject as Exception, e.ExceptionObject);

        TaskScheduler.UnobservedTaskException += static (_, e) =>
            WriteError("Unobserved exception of a task", e.Exception, null);

        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch(Exception ex)
        {
            SentrySdk.CaptureException(ex);
            WriteError("The GUI stopped", ex, null);
        }

        return -1;
    }

    /// <summary>
    ///     Starts crash reporting if the user allowed it. It cannot start before the stored settings have been read,
    ///     because until then it is not known if reporting is allowed; what fails earlier goes unreported.
    /// </summary>
    public static void StartCrashReporting()
    {
        if(Settings.Settings.Current?.ShareCrashReports != true || SentrySdk.IsEnabled) return;

        SentrySdk.Init(static options =>
        {
            // A Sentry Data Source Name (DSN) is required.
            // See https://docs.sentry.io/product/sentry-basics/dsn-explainer/
            // You can set it in the SENTRY_DSN environment variable, or you can set it in code here.
            if(string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SENTRY_DSN")))
                options.Dsn = "https://153a04fb97b78bb57a8013b8b30db04f@sentry.claunia.com/8";

            // This option is recommended. It enables Sentry's "Release Health" feature.
            options.AutoSessionTracking = true;

            // Set TracesSampleRate to 1.0 to capture 100%
            // of transactions for tracing.
            // We recommend adjusting this value in production.
            options.TracesSampleRate = 1.0;

            options.IsGlobalModeEnabled = true;
        });

        SentrySdk.ConfigureScope(static scope => scope.SetExtra("Args", Environment.GetCommandLineArgs()));
    }

    /// <summary>Writes an exception to the standard error, as the runtime would have when nothing handles it</summary>
    /// <param name="what">What happened</param>
    /// <param name="exception">The exception, if there is one</param>
    /// <param name="other">What was thrown when it is not an exception</param>
    static void WriteError(string what, Exception exception, object other)
    {
        try
        {
            Console.Error.WriteLine($"{what}: {exception?.ToString() ?? other?.ToString()}");
            Console.Error.Flush();
        }
        catch(Exception)
        {
            // Nowhere to write to
        }
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();
}