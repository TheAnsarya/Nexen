using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Platform;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using Nexen.Config;
using Nexen.Interop;
using Nexen.Localization;
using Nexen.Utilities;
using Nexen.ViewModels;
using Nexen.Windows;
using System;
using System.IO;
using System.Reflection;

namespace Nexen
{
	public class App : Application
	{
		public static bool ShowConfigWindow { get; set; }

		public override void Initialize()
		{
			if(Design.IsDesignMode || ShowConfigWindow) {
				RequestedThemeVariant = ThemeVariant.Light;
			} else {
				RequestedThemeVariant = ConfigManager.Config.Preferences.Theme == NexenTheme.Dark ? ThemeVariant.Dark : ThemeVariant.Light;
			}
			
			Dispatcher.UIThread.UnhandledException += (s, e) => {
				NexenMsgBox.ShowException(e.Exception);
				e.Handled = true;
			};

			AvaloniaXamlLoader.Load(this);
			ResourceHelper.LoadResources();
		}

		public override void OnFrameworkInitializationCompleted()
		{
			if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) {
				if(ShowConfigWindow) {
					new PreferencesConfig().InitializeFontDefaults();
					desktop.MainWindow = new SetupWizardWindow();
				} else {
					//Test if the core can be loaded, and display an error message popup if not
					try {
						EmuApi.TestDll();
					} catch(Exception ex) {
						bool sdlMissing = ex.Message.Contains("SDL2", StringComparison.InvariantCultureIgnoreCase);

						string errorMessage;
						if(sdlMissing) {
							errorMessage = ResourceHelper.GetMessage("UnableToStartMissingSdl", ex.Message);
						} else {
							errorMessage = ResourceHelper.GetMessage("UnableToStartMissingDependencies", ex.Message + Environment.NewLine + ex.StackTrace);
						}
						MessageBox.Show(null, errorMessage, "Nexen", MessageBoxButtons.OK, MessageBoxIcon.Error, out MessageBox msgbox);
						desktop.MainWindow = msgbox;
						base.OnFrameworkInitializationCompleted();
						return;
					}

					SplashWindow splash = new SplashWindow();
					splash.Show();
					Dispatcher.UIThread.Post(() => InitializeMainWindow(desktop, splash), DispatcherPriority.Background);
				}
			}
			base.OnFrameworkInitializationCompleted();
		}

		private static void InitializeMainWindow(IClassicDesktopStyleApplicationLifetime desktop, SplashWindow splash)
		{
			splash.SetStatus("Initializing...");
			MainWindow mainWindow;
			try {
				try {
					mainWindow = new MainWindow();
				} catch {
					//Something broke when trying to load the main window, the settings file might be invalid/broken, try to reset them
					Configuration.BackupSettings(ConfigManager.ConfigFile);
					ConfigManager.ResetSettings(false);
					mainWindow = new MainWindow();
				}
			} catch(Exception ex) {
				splash.Close();
				string errorMessage = ResourceHelper.GetMessage("UnexpectedError", ex.Message + Environment.NewLine + ex.StackTrace);
				MessageBox.Show(null, errorMessage, "Nexen", MessageBoxButtons.OK, MessageBoxIcon.Error, out MessageBox msgbox);
				desktop.MainWindow = msgbox;
				msgbox.Show();
				return;
			}

			mainWindow.Opened += (_, _) => {
				if(splash.IsVisible) {
					splash.Close();
				}
			};
			mainWindow.Closed += (_, _) => {
				if(splash.IsVisible) {
					splash.Close();
				}
			};

			desktop.MainWindow = mainWindow;
			try {
				mainWindow.Show();
			} catch {
				if(splash.IsVisible) {
					splash.Close();
				}
				throw;
			}
		}
	}
}
