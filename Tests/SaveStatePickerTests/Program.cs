using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Diagnostics;
using Avalonia;
using Avalonia.Threading;
using Nexen.Interop;
using Nexen.ViewModels;

static void Require(bool condition, string message)
{
	if(!condition) {
		throw new Exception(message);
	}
}

static void WaitFor(Func<bool> condition, string message)
{
	Stopwatch timeout = Stopwatch.StartNew();
	var frame = new DispatcherFrame();
	var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
	timer.Tick += (_, _) => {
		if(condition() || timeout.Elapsed >= TimeSpan.FromSeconds(8)) {
			frame.Continue = false;
		}
	};
	timer.Start();
	Dispatcher.UIThread.PushFrame(frame);
	timer.Stop();
	Require(condition(), message);
}

if(args.Length != 1) {
	Console.Error.WriteLine("Usage: SaveStatePickerTests <NexenCore.dll>");
	return 2;
}

NativeLibrary.SetDllImportResolver(typeof(EmuApi).Assembly, (name, _, _) =>
	name == EmuApi.DllName ? NativeLibrary.Load(Path.GetFullPath(args[0])) : IntPtr.Zero);
AppBuilder.Configure<Application>().UsePlatformDetect().SetupWithoutStarting();

string root = Path.Combine(Path.GetTempPath(), "nexen-picker-test-" + Guid.NewGuid());
Directory.CreateDirectory(root);
try {
	string rom = Path.Combine(root, "picker.nes");
	byte[] data = new byte[16 + 16384];
	data[0] = (byte)'N'; data[1] = (byte)'E'; data[2] = (byte)'S'; data[3] = 0x1A; data[4] = 1;
	Array.Fill(data, (byte)0xEA, 16, 16384);
	data[16] = 0x4C; data[17] = 0; data[18] = 0x80;
	data[^6] = 0; data[^5] = 0x80; data[^4] = 0; data[^3] = 0x80; data[^2] = 0; data[^1] = 0x80;
	File.WriteAllBytes(rom, data);

	string CreateState(string folder, string name)
	{
		string directory = Path.Combine(root, "SaveStates", "picker", folder);
		Directory.CreateDirectory(directory);
		string path = Path.Combine(directory, name + ".nexen-save");
		File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
		return path;
	}

	CreateState("Manual", "2026-01-01_00-00-01");
	CreateState("Auto", "auto_2026-01-01_00-00-02");
	CreateState("Slot1", "2026-01-01_00-00-03");
	CreateState("Slot2", "2026-01-01_00-00-04");

	EmuApi.InitializeEmu(root, IntPtr.Zero, IntPtr.Zero, true, true, true, true);
	EmuApi.InitDll();
	try {
		Require(EmuApi.LoadRom(rom), "Load ROM");
		var model = new RecentGamesViewModel();
		model.Visible = false;
		model.OnGameLoaded();
		string emulatorSave = EmuApi.SaveTimestampedState();
		Require(File.Exists(emulatorSave), "Emulator created a save");
		WaitFor(() => {
			model.SetSaveFilter(null);
			return model.GameEntries.Any(e => Path.GetFullPath(e.FileName) == Path.GetFullPath(emulatorSave));
		}, "Emulator save is cached while the picker is closed");
		File.Delete(emulatorSave);
		WaitFor(() => {
			model.SetSaveFilter(null);
			return model.GameEntries.All(e => Path.GetFullPath(e.FileName) != Path.GetFullPath(emulatorSave)) && model.GameEntries.Count == 4;
		}, "Deleted emulator save leaves the closed picker cache");
		string beforeOpen = CreateState("Manual", "2026-01-01_00-00-08");
		WaitFor(() => {
			model.SetSaveFilter(null);
			return model.GameEntries.Count == 5;
		}, "Save is cached before the picker is first opened");
		File.Delete(beforeOpen);
		WaitFor(() => {
			model.SetSaveFilter(null);
			return model.GameEntries.Count == 4;
		}, "Deleted save is removed from the closed picker cache");
		model.Init(GameScreenMode.SaveStatePicker);
		Require(model.Visible && model.GameEntries.Count == 4, "Open picker with all saves");
		Require(EmuApi.GetSaveStateList().All(s => s.FileSize == 3), "Managed snapshot metadata");

		model.SetSaveFilter(SaveStateOrigin.Slot1);
		Require(model.GameEntries.Count == 2 && model.GameEntries.All(e => e.Origin is SaveStateOrigin.Slot1 or SaveStateOrigin.Slot2), "Slot filter includes both slots");
		string extra = CreateState("Manual", "2026-01-01_00-00-05");
		model.SetSaveFilter(SaveStateOrigin.Manual);
		WaitFor(() => model.GameEntries.Count == 2, "New save appears in active filter");
		model.SetSaveFilter(null);
		Require(model.GameEntries.Count == 5, "All filter includes new save");

		string renamed = Path.Combine(Path.GetDirectoryName(extra)!, "2026-01-01_00-00-06.mss");
		File.Move(extra, renamed);
		WaitFor(() => model.GameEntries.Any(e => Path.GetFullPath(e.FileName) == renamed), "Renamed save appears");
		Require(model.GameEntries.All(e => Path.GetFullPath(e.FileName) != extra), "Renamed save's old path disappears");
		File.Delete(renamed);
		WaitFor(() => model.GameEntries.Count == 4, "Externally deleted save disappears");

		string oldest = model.GameEntries.Last().FileName;
		File.SetLastWriteTimeUtc(oldest, DateTime.UtcNow.AddMinutes(1));
		WaitFor(() => model.GameEntries.First().FileName == oldest, "Modified save is reordered");
		CreateState("RecentPlay", "recent_2026-01-01_00-00-07");
		WaitFor(() => model.GameEntries.Count == 5 && model.GameEntries.Any(e => e.Origin == SaveStateOrigin.RecentPlay), "New origin folder is observed");
		model.GameEntries.Single(e => e.Origin == SaveStateOrigin.RecentPlay).Delete();
		Require(model.GameEntries.Count == 4, "Delete refreshes new origin");

		extra = CreateState("Manual", "2026-01-01_00-00-05");
		WaitFor(() => model.GameEntries.Count == 5, "New save reappears");

		model.Close();
		model.Init(GameScreenMode.SaveStatePicker);
		Require(model.GameEntries.Count == 5 && model.GameEntries.Any(e => Path.GetFullPath(e.FileName) == extra), $"Reopening refreshes snapshot ({model.GameEntries.Count})");
		model.GameEntries.Single(e => Path.GetFullPath(e.FileName) == extra).Delete();
		Require(model.GameEntries.Count == 4 && model.GameEntries.All(e => Path.GetFullPath(e.FileName) != extra), "Deleting refreshes picker");

		string gameDirectory = Path.Combine(root, "SaveStates", "picker");
		Directory.Move(gameDirectory, Path.Combine(root, "previous-picker"));
		CreateState("Manual", "2026-01-02_00-00-01");
		WaitFor(() => model.GameEntries.Count == 1, "Replaced game directory is refreshed");
		CreateState("Manual", "2026-01-02_00-00-02");
		WaitFor(() => model.GameEntries.Count == 2, "Replacement game directory is watched");
		model.Visible = false;
		CreateState("Manual", "2026-01-02_00-00-03");
		WaitFor(() => {
			model.SetSaveFilter(null);
			return model.GameEntries.Count == 3;
		}, "Save is added to cache while picker is hidden");
		model.Init(GameScreenMode.SaveStatePicker);
		Require(model.GameEntries.Count == 3, "Reopening after external hide refreshes saves");
		model.Close();
		model.OnGameUnloaded();

		string secondRom = Path.Combine(root, "other.nes");
		File.WriteAllBytes(secondRom, data);
		Require(EmuApi.LoadRom(secondRom), "Load another ROM");
		model.OnGameLoaded();
		string secondDirectory = Path.Combine(root, "SaveStates", "other", "Manual");
		Directory.CreateDirectory(secondDirectory);
		File.WriteAllBytes(Path.Combine(secondDirectory, "2026-01-03_00-00-00.nexen-save"), new byte[] { 1 });
		WaitFor(() => {
			model.SetSaveFilter(null);
			return model.GameEntries.Count == 1 && model.GameEntries[0].FileName.Contains("other");
		}, "Game change replaces the cached saves");
		model.OnGameUnloaded();
		Console.WriteLine("PASS: closed and open cache updates, directory replacement, filters and game changes");
	} finally {
		EmuApi.Release();
	}
	return 0;
} finally {
	Directory.Delete(root, true);
}
