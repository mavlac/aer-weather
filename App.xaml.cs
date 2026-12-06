using Aer.Data;
using Aer.Utils;
using Microsoft.UI.Xaml;
using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace Aer
{
	/// <summary>
	/// Provides application-specific behavior to supplement the default Application class.
	/// </summary>
	public partial class App : Application
	{
		internal static MainWindow MainWindow { get; private set; } = null!;

		/// <summary>
		/// Remember the system theme at startup, so when user changes the app theme, we can compare it with the system theme.
		/// </summary>
		internal static ApplicationTheme SystemStartTheme { get; private set; }
		/// <summary>
		/// Remember the state of application start, so when accent color setting is changed, restart button can appear.
		/// </summary>
		internal static bool StartedUsingSystemAccentColor { get; private set; }

		private static readonly CancellationTokenSource s_shutdownCts = new();
		public static CancellationToken ShutdownToken => s_shutdownCts.Token;

		public static bool IsShuttingDown => ShutdownToken.IsCancellationRequested;

		/// <summary>
		/// Initializes the singleton application object.  This is the first line of authored code executed,
		/// and as such is the logical equivalent of main() or WinMain().
		/// </summary>
		public App()
		{
			Preferences.Load();

			// Remember the system theme at startup, so when user changes the app theme, we can compare it with the system theme.
			SystemStartTheme = RequestedTheme;

			// If the theme is "System Settings", let the system handle it.
			// Otherwise, set the requested theme to the user preference.
			// Needs to be done before InitializeComponent() to avoid a brief flash of the default theme.
			if (Preferences.AppTheme != ElementTheme.Default)
			{
				RequestedTheme = Preferences.AppTheme switch
				{
					ElementTheme.Light => ApplicationTheme.Light,
					ElementTheme.Dark => ApplicationTheme.Dark,
					_ => throw new NotImplementedException()
				};
			}

			InitializeComponent();
		}

		/// <summary>
		/// Invoked when the application is launched.
		/// </summary>
		/// <param name="args">Details about the launch request and process.</param>
		protected override void OnLaunched(LaunchActivatedEventArgs args)
		{
			Debug.WriteLine("App OnLaunched");

			LocationManager.Load();

			HandleLaunchArguments();

			WeatherDataCache.Initialize();
			WeatherDataCache.CleanupRecords();

			WindowUtils.ApplyAccentColor(); // Before the Window is created
			StartedUsingSystemAccentColor = Preferences.UseSystemAccentColor;

			MainWindow = new MainWindow();

			WindowUtils.SetAppIcon(MainWindow);
			WindowUtils.InitializeTitleBar(MainWindow);
			WindowUtils.ApplyAppTheme(MainWindow);

			// Activate the startup window.
			MainWindow.Activate();

			MainWindow.Closed += (s, e) =>
			{
				Debug.WriteLine("App MainWindow Closed - Shutdown Signal");
				SignalShutdown();
			};
		}

		private static void HandleLaunchArguments()
		{
			string arguments =
				Environment.GetCommandLineArgs().Length > 1
					? Environment.GetCommandLineArgs()[1] // 0 is the app executable path, 1 is the first argument
					: string.Empty;

			if (string.IsNullOrEmpty(arguments))
				return;

			Debug.WriteLine($"Launch arguments: [{arguments}]");

			// Parsing recent location arguments from JumpList
			if (arguments.StartsWith(JumpListManager.RecentLocationArgumentsPrefix))
			{
				if (int.TryParse(arguments.AsSpan(JumpListManager.RecentLocationArgumentsPrefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int index))
				{
					Debug.WriteLine($"Using JumpList recent location (index {index})");
					LocationManager.SetFromRecent(index);
				}
			}
		}

		internal static async Task Restart()
		{
			try
			{
				string exePath = Environment.ProcessPath!;
				Process.Start(new ProcessStartInfo(exePath)
				{
					UseShellExecute = true,
					Arguments = "restart"
				});

				await Task.Delay(200); // Let the new instance spin up
				Application.Current.Exit();
			}
			catch (Exception ex)
			{
				Debug.WriteLine($"Manual restart failed: {ex}");
			}
		}

		internal static void SignalShutdown()
		{
			try { s_shutdownCts.Cancel(); }
			catch { }
		}
	}
}
