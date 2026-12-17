using Nexen.Config;
using Nexen.Interop;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Nexen.Debugger.Labels
{
	/// <summary>
	/// Schedules Pansy exports. Everything runs on thread-pool threads (never the UI or emulation thread);
	/// the only emulation-thread cost is the native recorder, which is only active while Pansy is enabled.
	/// </summary>
	public static class BackgroundPansyExporter
	{
		//Protects recorder lifetime: the native recorder is released when the game unloads
		private static readonly object _gate = new();
		private static readonly object _fileLock = new();
		private static Timer? _timer;
		private static bool _gameActive;
		private static ConsoleType _consoleType;
		private static string _romName = "";
		private static int _timerMinutes = -1;

		public static void ProcessNotification(NotificationEventArgs e)
		{
			switch(e.NotificationType) {
				case ConsoleNotificationType.GameLoaded:
					RomInfo info = EmuApi.GetRomInfo();
					lock(_gate) {
						_gameActive = true;
						_consoleType = info.ConsoleType;
						_romName = info.GetRomName();
					}
					ApplyConfig();
					break;

				case ConsoleNotificationType.BeforeGameUnload:
					OnBeforeGameUnload();
					break;
			}
		}

		/// <summary>Starts/stops recording and reschedules the timer to match the current configuration.</summary>
		public static void ApplyConfig()
		{
			Task.Run(() => {
				try {
					lock(_gate) {
						IntegrationConfig cfg = ConfigManager.Config.Debug.Integration;
						bool enabled = _gameActive && cfg.PansyEnabled;
						if(!enabled) {
							StopTimer();
							if(DebugApi.IsLightweightCdlActive()) {
								DebugApi.StopLightweightCdl();
							}
							return;
						}

						if(!DebugApi.IsLightweightCdlActive() && !DebugApi.StartLightweightCdl()) {
							return;
						}

						int minutes = Math.Max(0, cfg.PansyAutoSaveMinutes);
						if(minutes != _timerMinutes) {
							StopTimer();
							if(minutes > 0) {
								TimeSpan period = TimeSpan.FromMinutes(minutes);
								_timer = new Timer(_ => ExportNow(), null, period, period);
							}
							_timerMinutes = minutes;
						}
					}
				} catch(Exception ex) {
					Console.Error.WriteLine("Pansy config apply failed: " + ex.Message);
				}
			});
		}

		private static void StopTimer()
		{
			_timer?.Dispose();
			_timer = null;
			_timerMinutes = -1;
		}

		private static void OnBeforeGameUnload()
		{
			PansyData? data = null;
			string romName;
			bool compress;
			lock(_gate) {
				romName = _romName;
				compress = ConfigManager.Config.Debug.Integration.PansyCompress;
				if(_gameActive && ConfigManager.Config.Debug.Integration.PansyEnabled && ConfigManager.Config.Debug.Integration.PansySaveOnUnload) {
					data = Capture();
				}
				_gameActive = false;
				StopTimer();
			}

			if(data != null) {
				Save(romName, data, compress);
			}
		}

		/// <summary>Exports immediately (used by the timer and available for a manual export).</summary>
		public static void ExportNow()
		{
			PansyData? data;
			string romName;
			bool compress;
			lock(_gate) {
				if(!_gameActive) {
					return;
				}
				romName = _romName;
				compress = ConfigManager.Config.Debug.Integration.PansyCompress;
				data = Capture();
			}

			if(data != null) {
				Save(romName, data, compress);
			}
		}

		private static PansyData? Capture()
		{
			try {
				return PansyExporter.Capture(_consoleType, _romName);
			} catch(Exception ex) {
				Console.Error.WriteLine("Pansy capture failed: " + ex.Message);
				return null;
			}
		}

		private static void Save(string romName, PansyData data, bool compress)
		{
			try {
				string path = Path.Combine(ConfigManager.DebuggerFolder, romName + ".pansy");
				lock(_fileLock) {
					PansyExporter.WriteFile(path, data, compress);
				}
			} catch(Exception ex) {
				Console.Error.WriteLine("Pansy export failed: " + ex.Message);
			}
		}
	}
}
