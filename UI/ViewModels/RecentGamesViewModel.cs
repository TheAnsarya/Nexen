using Avalonia.Threading;
using Nexen.Config;
using Nexen.Interop;
using Nexen.Localization;
using Nexen.Utilities;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Nexen.ViewModels
{
	public class RecentGamesViewModel : ViewModelBase
	{
		[Reactive] public bool Visible { get; set; }
		[Reactive] public bool NeedResume { get; private set; }
		[Reactive] public bool PauseLoadedGame { get; set; }
		[Reactive] public bool RestartGame { get; set; }
		[Reactive] public string Title { get; private set; } = "";
		[Reactive] public GameScreenMode Mode { get; private set; }
		[Reactive] public List<RecentGameInfo> GameEntries { get; private set; } = new List<RecentGameInfo>();
		private SaveStateOrigin? _saveFilter;
		private List<RecentGameInfo> _saveEntries = new();
		private FileSystemWatcher? _saveWatcher;
		private FileSystemWatcher? _saveParentWatcher;
		private bool _saveWatcherNeedsRestart;
		private string? _trackedSaveDirectory;
		private int _saveCacheVersion;
		private bool _saveCacheRefreshRunning;
		private readonly DispatcherTimer _saveRefreshTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
		private readonly DispatcherTimer _saveWatcherRetryTimer = new() { Interval = TimeSpan.FromSeconds(5) };
		
		public RecentGamesViewModel()
		{
			Visible = ConfigManager.Config.Preferences.GameSelectionScreenMode != GameSelectionMode.Disabled;
			_saveRefreshTimer.Tick += (_, _) => {
				_saveRefreshTimer.Stop();
				if(_saveWatcherNeedsRestart) {
					StartWatchingSaves();
				}
				RequestSaveCacheRefresh();
			};
			_saveWatcherRetryTimer.Tick += (_, _) => {
				if(_trackedSaveDirectory != null) {
					StartWatchingSaves();
					RequestSaveCacheRefresh();
				}
			};
		}

		public void Init(GameScreenMode mode)
		{
			if(mode == GameScreenMode.RecentGames && ConfigManager.Config.Preferences.GameSelectionScreenMode == GameSelectionMode.Disabled) {
				Visible = false;
				GameEntries = new List<RecentGameInfo>();
				return;
			} else if(mode != GameScreenMode.RecentGames && Mode == mode && Visible) {
				Visible = false;
				ResumeIfNeeded();
				return;
			}

			if(Mode == mode && Visible && GameEntries.Count > 0) {
				//Prevent flickering when closing the config window while no game is running
				//No need to update anything if the game selection screen is already visible
				return;
			}

			Mode = mode;

			if(mode == GameScreenMode.RecentGames) {
				NeedResume = false;
				RestartGame = false;
				Title = ResourceHelper.GetMessage("GameSelectTitle");
				ShowEntries(GetRecentGameEntries());
			} else {
				if(!Visible) {
					NeedResume = Pause();
				}

				_saveFilter = null;
				Title = ResourceHelper.GetMessage("SaveStatePickerTitle");
				if(_trackedSaveDirectory == null) {
					OnGameLoaded();
				}
				if(_trackedSaveDirectory == null) {
					ResumeIfNeeded();
					EmuApi.DisplayMessage("SaveStates", "NoSaveStates");
					return;
				}
				if(!RefreshSaveCacheNow()) {
					Visible = false;
					ResumeIfNeeded();
					return;
				}
				ShowEntries(_saveEntries);
				if(_saveEntries.Count == 0) {
					EmuApi.DisplayMessage("SaveStates", "NoSaveStates");
				}
			}
		}

		public void ShowGameSelect()
		{
			if(Visible && Mode == GameScreenMode.RecentGames) {
				if(EmuApi.IsRunning()) {
					Close();
				}
				return;
			}

			List<RecentGameInfo> entries = GetRecentGameEntries();
			if(entries.Count == 0) {
				EmuApi.DisplayMessage("SaveStates", "NoRecentGames");
				return;
			}

			if(!EmuApi.IsRunning()) {
				NeedResume = false;
			} else if(!Visible) {
				NeedResume = Pause();
			}

			Mode = GameScreenMode.RecentGames;
			RestartGame = false;
			Title = ResourceHelper.GetMessage("GameSelectTitle");
			ShowEntries(entries);
		}

		public void Close()
		{
			Visible = false;
			RestartGame = false;
			ResumeIfNeeded();
		}

		//Hides the screen but leaves emulation paused ("Pause Loaded Game")
		private void CloseKeepPaused()
		{
			Visible = false;
			RestartGame = false;
			NeedResume = false;
		}

		private void ShowEntries(List<RecentGameInfo> entries)
		{
			Visible = entries.Count > 0;
			if(!Visible) {
				ResumeIfNeeded();
			}
			GameEntries = entries;
		}

		private List<RecentGameInfo> GetRecentGameEntries()
		{
			List<RecentGameInfo> entries = new();
			List<string> files = Directory.GetFiles(ConfigManager.RecentGamesFolder, "*.rgd").OrderByDescending((file) => new FileInfo(file).LastWriteTime).ToList();
			for(int i = 0; i < files.Count && entries.Count < 72; i++) {
				entries.Add(new RecentGameInfo() {
					FileName = files[i],
					Name = Path.GetFileNameWithoutExtension(files[i]),
					ForceRestart = () => RestartGame,
					PauseAfterLoad = () => PauseLoadedGame,
					OnLoadedPaused = CloseKeepPaused
				});
			}
			return entries;
		}

		private List<RecentGameInfo> GetTimestampedEntries(SaveStateInfo[] states)
		{
			List<RecentGameInfo> entries = new();
			foreach(SaveStateInfo state in states) {
				(string label, string color) = state.Origin switch {
					SaveStateOrigin.Auto => (ResourceHelper.GetMessage("AutoSave"), "#2E9E5B"),
					SaveStateOrigin.RecentPlay => (ResourceHelper.GetMessage("RecentPlaySave"), "#D9822B"),
					SaveStateOrigin.Slot1 => (ResourceHelper.GetMessage("QuickSlot1"), "#7134A6"),
					SaveStateOrigin.Slot2 => (ResourceHelper.GetMessage("QuickSlot2"), "#7134A6"),
					_ => (ResourceHelper.GetMessage("ManualSave"), "#1E6FD9")
				};

				entries.Add(new RecentGameInfo() {
					FileName = state.FilePath,
					Name = state.Timestamp.ToString("g"),
					BadgeText = label,
					BadgeColor = color,
					Origin = state.Origin,
					Timestamp = state.Timestamp,
					OnDeleted = RefreshPicker,
					PauseAfterLoad = () => PauseLoadedGame,
					OnLoadedPaused = CloseKeepPaused
				});
			}
			return entries;
		}

		private void RefreshPicker()
		{
			if(!Visible || Mode != GameScreenMode.SaveStatePicker || _trackedSaveDirectory == null) {
				return;
			}

			if(RefreshSaveCacheNow()) {
				UpdateVisibleSaveEntries();
			}
		}

		private bool RefreshSaveCacheNow()
		{
			try {
				_saveCacheVersion++;
				_saveEntries = GetTimestampedEntries(EmuApi.GetSaveStateList(_trackedSaveDirectory));
				return true;
			} catch(IOException ex) {
				EmuApi.WriteLogEntry("[SaveStates] Cache refresh failed: " + ex.Message);
				EmuApi.DisplayMessage("SaveStates", "SaveStateListError");
				_saveWatcherRetryTimer.Start();
				return false;
			}
		}

		private void UpdateVisibleSaveEntries()
		{
			if(!Visible || Mode != GameScreenMode.SaveStatePicker) {
				return;
			}
			if(_saveEntries.Count == 0) {
				Close();
				EmuApi.DisplayMessage("SaveStates", "NoSaveStates");
			} else {
				ApplySaveFilter(_saveEntries);
			}
		}

		public void OnGameLoaded()
		{
			OnGameUnloaded();
			if(!EmuApi.IsRunning()) {
				return;
			}
			_trackedSaveDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(EmuApi.GetRomSaveStateDirectory()));
			StartWatchingSaves();
			RequestSaveCacheRefresh();
		}

		public void OnGameUnloaded()
		{
			StopWatchingSaves();
			_trackedSaveDirectory = null;
			_saveEntries = new();
			_saveCacheVersion++;
		}

		private void RequestSaveCacheRefresh()
		{
			_saveCacheVersion++;
			StartSaveCacheRefresh();
		}

		private void StartSaveCacheRefresh()
		{
			if(_saveCacheRefreshRunning || _trackedSaveDirectory == null) {
				return;
			}
			string directory = _trackedSaveDirectory;
			int version = _saveCacheVersion;
			_saveCacheRefreshRunning = true;
			Task.Run(() => EmuApi.GetSaveStateList(directory)).ContinueWith(task => Dispatcher.UIThread.Post(() => {
				_saveCacheRefreshRunning = false;
				if(task.IsFaulted) {
					EmuApi.WriteLogEntry("[SaveStates] Cache refresh failed: " + task.Exception);
					if(_trackedSaveDirectory != null) {
						_saveWatcherRetryTimer.Start();
					}
				} else if(version == _saveCacheVersion && directory == _trackedSaveDirectory) {
					_saveEntries = GetTimestampedEntries(task.Result);
					UpdateVisibleSaveEntries();
				}
				if(version != _saveCacheVersion && _trackedSaveDirectory != null) {
					StartSaveCacheRefresh();
				}
			}), TaskScheduler.Default);
		}

		private void StartWatchingSaves()
		{
			StopWatchingSaves();
			if(_trackedSaveDirectory == null) {
				return;
			}
			try {
				string gameDirectory = _trackedSaveDirectory;
				string parent = Path.GetDirectoryName(gameDirectory) ?? throw new IOException("Save-state directory has no parent.");
				StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
				bool IsGameDirectory(string path) => path.Equals(gameDirectory, comparison);

				FileSystemWatcher watcher = new(gameDirectory) {
					IncludeSubdirectories = true,
					NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
				};
				_saveWatcher = watcher;
				FileSystemWatcher parentWatcher = new(parent) { NotifyFilter = NotifyFilters.DirectoryName };
				_saveParentWatcher = parentWatcher;
				void QueueRefresh(bool restartWatcher = false)
				{
					Dispatcher.UIThread.Post(() => {
						if(ReferenceEquals(_saveWatcher, watcher) && _trackedSaveDirectory != null) {
							_saveWatcherNeedsRestart |= restartWatcher;
							_saveRefreshTimer.Stop();
							_saveRefreshTimer.Start();
						}
					});
				}
				void HandleError(Exception error)
				{
					Dispatcher.UIThread.Post(() => {
						if(ReferenceEquals(_saveWatcher, watcher)) {
							EmuApi.WriteLogEntry("[SaveStates] File watcher failed: " + error.Message);
							StopWatchingSaves();
							_saveWatcherRetryTimer.Start();
							RequestSaveCacheRefresh();
						}
					});
				}
				watcher.Created += (_, _) => QueueRefresh();
				watcher.Changed += (_, _) => QueueRefresh();
				watcher.Deleted += (_, _) => QueueRefresh();
				watcher.Renamed += (_, _) => QueueRefresh();
				watcher.Error += (_, e) => HandleError(e.GetException());
				parentWatcher.Created += (_, e) => { if(IsGameDirectory(e.FullPath)) QueueRefresh(true); };
				parentWatcher.Deleted += (_, e) => { if(IsGameDirectory(e.FullPath)) QueueRefresh(true); };
				parentWatcher.Renamed += (_, e) => { if(IsGameDirectory(e.FullPath) || IsGameDirectory(e.OldFullPath)) QueueRefresh(true); };
				parentWatcher.Error += (_, e) => HandleError(e.GetException());
				watcher.EnableRaisingEvents = true;
				parentWatcher.EnableRaisingEvents = true;
			} catch(IOException ex) {
				WatchSavesFailed(ex);
			} catch(UnauthorizedAccessException ex) {
				WatchSavesFailed(ex);
			}
		}

		private void WatchSavesFailed(Exception ex)
		{
			StopWatchingSaves();
			EmuApi.WriteLogEntry("[SaveStates] Cannot watch save-state changes: " + ex.Message);
			_saveWatcherRetryTimer.Start();
		}

		private void StopWatchingSaves()
		{
			_saveRefreshTimer.Stop();
			_saveWatcherRetryTimer.Stop();
			_saveWatcherNeedsRestart = false;
			_saveWatcher?.Dispose();
			_saveWatcher = null;
			_saveParentWatcher?.Dispose();
			_saveParentWatcher = null;
		}

		public void SetSaveFilter(SaveStateOrigin? filter)
		{
			_saveFilter = filter;
			ApplySaveFilter(_saveEntries);
		}

		private void ApplySaveFilter(List<RecentGameInfo> entries)
		{
			GameEntries = entries.Where(entry => !_saveFilter.HasValue || entry.Origin == _saveFilter ||
				(_saveFilter == SaveStateOrigin.Slot1 && entry.Origin == SaveStateOrigin.Slot2)).ToList();
		}

		private void ResumeIfNeeded()
		{
			if(NeedResume) {
				EmuApi.Resume();
				NeedResume = false;
			}
		}

		private bool Pause()
		{
			if(!EmuApi.IsPaused()) {
				EmuApi.Pause();
				return true;
			}
			return false;
		}
	}

	public enum GameScreenMode
	{
		RecentGames,
		SaveStatePicker
	}

	public class RecentGameInfo
	{
		public string FileName { get; set; } = "";
		public string Name { get; set; } = "";
		public string BadgeText { get; set; } = "";
		public string BadgeColor { get; set; } = "#1E6FD9";
		public SaveStateOrigin Origin { get; set; }

		//Set for timestamped saves (picker mode)
		public DateTime? Timestamp { get; set; }
		public Action? OnDeleted { get; set; }

		//Set for recent games: when true, the saved state is ignored and the game starts from the beginning
		public Func<bool>? ForceRestart { get; set; }

		//When PauseAfterLoad returns true, loading leaves emulation paused and OnLoadedPaused hides the screen
		public Func<bool>? PauseAfterLoad { get; set; }
		public Action? OnLoadedPaused { get; set; }

		public bool IsEnabled()
		{
			return File.Exists(FileName);
		}

		public void Delete()
		{
			if(Timestamp.HasValue && EmuApi.DeleteSaveState(FileName)) {
				OnDeleted?.Invoke();
			}
		}

		public void Load()
		{
			bool pause = PauseAfterLoad?.Invoke() == true;

			if(Timestamp.HasValue) {
				Task.Run(() => {
					//Run in another thread to prevent deadlocks etc. when emulator notifications are processed UI-side
					EmuApi.LoadStateFile(FileName);
					if(pause) {
						EmuApi.Pause();
						Dispatcher.UIThread.Post(() => OnLoadedPaused?.Invoke());
					} else {
						EmuApi.Resume();
					}
				});
			} else {
				LoadRomHelper.LoadRecentGame(FileName, false, ForceRestart?.Invoke() == true, pause);
				if(!pause) {
					EmuApi.Resume();
				}
			}
		}
	}
}
