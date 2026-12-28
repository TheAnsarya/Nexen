using Nexen.Config;
using Nexen.Interop;
using Nexen.Utilities;
using Avalonia.Threading;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Nexen.Debugger.Labels
{
	/// <summary>
	/// Schedules periodic exports and captures a final snapshot before the game is unloaded.
	/// </summary>
	public static class BackgroundPansyExporter
	{
		//Protects recorder lifetime: the native recorder is released when the game unloads
		private static readonly object _gate = new();
		private static readonly object _fileLock = new();
		private static readonly SemaphoreSlim _configGate = new(1, 1);
		private static Timer? _timer;
		private static bool _gameActive;
		private static ConsoleType _consoleType;
		private static string _romName = "";
		private static int _timerMinutes = -1;
		private static long _gameGeneration;
		private static long _captureSequence;
		private static readonly Dictionary<string, long> _savedSequences = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
		private static Task _pendingWrites = Task.CompletedTask;

		public static long GameGeneration
		{
			get { lock(_gate) { return _gameGeneration; } }
		}

		public static void ProcessNotification(NotificationEventArgs e)
		{
			switch(e.NotificationType) {
				case ConsoleNotificationType.GameLoaded:
					RomInfo info = EmuApi.GetRomInfo();
					lock(_gate) {
						_gameGeneration++;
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
			_ = Task.Run(async () => {
				await _configGate.WaitAsync();
				try {
					while(true) {
						bool active, enabled;
						long generation;
						lock(_gate) {
							active = _gameActive;
							enabled = active && ConfigManager.Config.Debug.Integration.PansyEnabled;
							generation = _gameGeneration;
						}

						bool started = true;
						if(active && enabled) {
							started = DebugApi.IsLightweightCdlActive() || DebugApi.StartLightweightCdl();
						} else if(active && DebugApi.IsLightweightCdlActive()) {
							DebugApi.StopLightweightCdl();
						}

						lock(_gate) {
							IntegrationConfig cfg = ConfigManager.Config.Debug.Integration;
							if(generation != _gameGeneration || enabled != (_gameActive && cfg.PansyEnabled)) {
								continue;
							}
							if(!enabled) {
								StopTimer();
								return;
							}
							if(!started) {
								throw new InvalidOperationException("The Pansy recorder could not be started for this game.");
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
							return;
						}
					}
				} catch(Exception ex) {
					ReportFailure("configuration", ex);
				} finally {
					_configGate.Release();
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
			lock(_gate) {
				if(_gameActive && ConfigManager.Config.Debug.Integration.PansyEnabled && ConfigManager.Config.Debug.Integration.PansySaveOnUnload) {
					PansyData? data = Capture();
					if(data != null) {
						QueueSave(_romName, data, ConfigManager.Config.Debug.Integration.PansyCompress, ++_captureSequence);
					}
				}
				_gameActive = false;
				_gameGeneration++;
				StopTimer();
			}
		}

		/// <summary>Exports immediately (used by the timer and available for a manual export).</summary>
		public static void ExportNow()
		{
			lock(_gate) {
				if(!_gameActive) {
					return;
				}
				PansyData? data = Capture();
				if(data != null) {
					QueueSave(_romName, data, ConfigManager.Config.Debug.Integration.PansyCompress, ++_captureSequence);
				}
			}
		}

		/// <summary>Waits for automatic exports after the emulator has stopped.</summary>
		public static void WaitForPendingExports()
		{
			Task pending;
			lock(_gate) {
				pending = _pendingWrites;
			}
			pending.GetAwaiter().GetResult();
		}

		/// <summary>Exports a snapshot to a user-selected path, reporting failures to the caller.</summary>
		public static void ExportTo(string path, long gameGeneration)
		{
			PansyData data;
			bool compress;
			long sequence;
			Task pending;
			lock(_gate) {
				if(!_gameActive || _gameGeneration != gameGeneration || !DebugApi.IsLightweightCdlActive()) {
					throw new InvalidOperationException("Pansy recording is not active for the selected game.");
				}
				compress = ConfigManager.Config.Debug.Integration.PansyCompress;
				data = PansyExporter.Capture(_consoleType, _romName)
					?? throw new InvalidOperationException("Pansy recording is not active.");
				sequence = ++_captureSequence;
				pending = _pendingWrites;
			}

			pending.GetAwaiter().GetResult();
			if(!WriteIfNewest(path, data, compress, sequence)) {
				throw new InvalidOperationException("A newer Pansy snapshot has already been saved to this file.");
			}
		}

		private static PansyData? Capture()
		{
			try {
				return PansyExporter.Capture(_consoleType, _romName)
					?? throw new InvalidOperationException("Pansy recording is not active.");
			} catch(Exception ex) {
				ReportFailure("capture", ex);
				return null;
			}
		}

		//Called under _gate so the queue follows capture order, even during game switches.
		private static void QueueSave(string romName, PansyData data, bool compress, long sequence)
		{
			string path = Path.Combine(ConfigManager.DebuggerFolder, romName + ".pansy");
			_pendingWrites = _pendingWrites.ContinueWith(_ => Save(path, data, compress, sequence),
				CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
		}

		private static void Save(string path, PansyData data, bool compress, long sequence)
		{
			try {
				WriteIfNewest(path, data, compress, sequence);
			} catch(Exception ex) {
				ReportFailure("export", ex);
			}
		}

		private static bool WriteIfNewest(string path, PansyData data, bool compress, long sequence)
		{
			path = Path.GetFullPath(path);
			lock(_fileLock) {
				if(_savedSequences.TryGetValue(path, out long saved) && saved > sequence) {
					return false;
				}
				PansyExporter.WriteFile(path, data, compress, true);
				_savedSequences[path] = sequence;
				return true;
			}
		}

		private static void ReportFailure(string operation, Exception ex)
		{
			Console.Error.WriteLine($"Pansy {operation} failed: {ex}");
			Log.Error($"Pansy {operation} failed: {ex}");
			Dispatcher.UIThread.Post(() => _ = NexenMsgBox.ShowException(new InvalidOperationException($"Pansy {operation} failed: {ex.Message}", ex)));
		}
	}
}
