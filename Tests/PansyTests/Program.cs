// Usage: PansyTests <NexenCore.dll> <nes rom> [snes rom]
//        PansyTests <NexenCore.dll> <nes rom> <snes rom> --benchmark
// Verifies the lightweight recorder + Pansy writer end to end, and measures emulation speed with the recorder off/on.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nexen.Config;
using Nexen.Config.Shortcuts;
using Nexen.Debugger.Labels;
using Nexen.Debugger.Integration;
using Nexen.Debugger.Utilities;
using Nexen.Interop;
using Nexen.Utilities;
using Nexen.ViewModels;

static void Require(bool condition, string message)
{
	if(!condition) {
		throw new Exception("FAILED: " + message);
	}
}

static double MeasureFps(int ms, CpuType cpuType = CpuType.Nes)
{
	uint start = EmuApi.GetTimingInfo(cpuType).FrameCount;
	Stopwatch sw = Stopwatch.StartNew();
	Thread.Sleep(ms);
	uint end = EmuApi.GetTimingInfo(cpuType).FrameCount;
	return (end - start) / sw.Elapsed.TotalSeconds;
}

static byte[] ReadSection(byte[] file, uint type)
{
	int entry = Enumerable.Range(0, (int)BitConverter.ToUInt32(file, 24))
		.Select(i => 32 + i * 16).Single(i => BitConverter.ToUInt32(file, i) == type);
	int offset = (int)BitConverter.ToUInt32(file, entry + 4);
	int stored = (int)BitConverter.ToUInt32(file, entry + 8);
	int size = (int)BitConverter.ToUInt32(file, entry + 12);
	using MemoryStream input = new(file, offset, stored);
	if(stored == size) {
		return input.ToArray();
	}
	using DeflateStream deflate = new(input, CompressionMode.Decompress);
	using MemoryStream output = new();
	deflate.CopyTo(output);
	Require(output.Length == size, "Decompressed section size");
	return output.ToArray();
}

bool benchmark = args.Length == 4 && args[3] == "--benchmark";
if(args.Length < 2 || args.Length > 4 || (args.Length == 4 && !benchmark) || (args.Length == 3 && args[2] == "--benchmark")) {
	Console.Error.WriteLine("Usage: PansyTests <NexenCore.dll> <nes rom> [snes rom] | <NexenCore.dll> <nes rom> <snes rom> --benchmark");
	return 2;
}

NativeLibrary.SetDllImportResolver(typeof(EmuApi).Assembly, (name, _, _) =>
	name == EmuApi.DllName ? NativeLibrary.Load(Path.GetFullPath(args[0])) : IntPtr.Zero);

string root = Path.Combine(Path.GetTempPath(), "nexen-pansy-test-" + Guid.NewGuid());
Directory.CreateDirectory(root);
typeof(ConfigManager).GetField("_homeFolder", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, root);
try {
	EmuApi.InitializeEmu(root, IntPtr.Zero, IntPtr.Zero, true, true, true, true);
	EmuApi.InitDll();
	try {
		if(benchmark) {
			byte[] benchmarkRom = new byte[16 + 32768 + 8192];
			"NES\x1a"u8.CopyTo(benchmarkRom);
			benchmarkRom[4] = 2;
			benchmarkRom[5] = 1;
			byte[] benchmarkCode = {
				0xA9, 0x55, 0x85, 0x10, 0xA2, 0x00,
				0xE8, 0x86, 0x00, 0xA5, 0x00, 0x8D, 0x08, 0x08,
				0xAD, 0x08, 0x08, 0x49, 0x01, 0x85, 0x01,
				0xAD, 0x00, 0x80, 0x4C, 0x06, 0x80
			};
			benchmarkCode.CopyTo(benchmarkRom, 16);
			benchmarkRom[16 + 0x7FFC] = 0;
			benchmarkRom[16 + 0x7FFD] = 0x80;
			string benchmarkPath = Path.Combine(root, "benchmark.nes");
			File.WriteAllBytes(benchmarkPath, benchmarkRom);
			foreach(var (name, path, cpu) in new[] {
				("NES game", args[1], CpuType.Nes),
				("SNES game", args[2], CpuType.Snes),
				("NES RAM loop", benchmarkPath, CpuType.Nes)
			}) {
				Require(EmuApi.LoadRom(path), $"Load {cpu} benchmark ROM");
				new EmulationConfig { EmulationSpeed = 0 }.ApplyConfig();
				Thread.Sleep(1000);
				List<double> offSamples = new(), onSamples = new();
				for(int round = 0; round < 3; round++) {
					foreach(bool record in round % 2 == 0 ? new[] { false, true } : new[] { true, false }) {
						if(record) {
							Require(DebugApi.StartLightweightCdl(), $"Start {cpu} benchmark recorder");
						}
						double fps = MeasureFps(1500, cpu);
						(record ? onSamples : offSamples).Add(fps);
						if(record) {
							DebugApi.StopLightweightCdl();
						}
					}
				}
				Console.WriteLine($"{name} off: {string.Join(", ", offSamples.Select(x => x.ToString("F1")))}; on: {string.Join(", ", onSamples.Select(x => x.ToString("F1")))}");
				Console.WriteLine($"{name} median fps off={offSamples.OrderBy(x => x).ElementAt(1):F1} on={onSamples.OrderBy(x => x).ElementAt(1):F1}");
				EmuApi.Stop();
			}
			return 0;
		}
		typeof(MainMenuViewModel).Assembly.GetType("Nexen.Localization.ResourceHelper")!
			.GetMethod("LoadResources", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);
		MainMenuViewModel menu = new MainWindowViewModel().MainMenu;
		typeof(MainMenuViewModel).GetMethod("InitOptionsMenu", BindingFlags.NonPublic | BindingFlags.Instance)!
			.Invoke(menu, new object?[] { null });
		var folderMenu = menu.OptionsMenuItems.OfType<MainMenuAction>().Single(a => a.Name == "Folders (open in file manager)");
		string[] folderNames = folderMenu.SubActions!.OfType<MainMenuAction>().Select(a => a.Name).ToArray();
		Require(folderNames.Contains("Pansy exports") && folderNames.Contains("Save states") && folderNames.Contains("Games")
			&& folderNames.Contains("Firmware") && folderNames.Contains("Nexen data"), "Folder menu contains the data folders");
		ConfigManager.Config.Preferences.OverrideGameFolder = true;
		ConfigManager.Config.Preferences.GameFolder = root;
		Require((string?)typeof(MainMenuViewModel).GetMethod("GetGameFolder", BindingFlags.NonPublic | BindingFlags.Static)!
			.Invoke(null, null) == root, "Folder menu respects the configured games folder");
		ConfigManager.Config.Preferences.OverrideGameFolder = false;

		Require(EmuApi.LoadRom(args[1]), "Load ROM");
		new EmulationConfig { EmulationSpeed = 0 }.ApplyConfig();
		Thread.Sleep(500);

		Require(!DebugApi.IsLightweightCdlActive(), "Recorder is off by default");
		double off1 = MeasureFps(4000);

		Require(DebugApi.StartLightweightCdl(), "Start recorder");
		Require(DebugApi.IsLightweightCdlActive(), "Recorder is active");
		double on = MeasureFps(4000);

		DebugWorkspace savedWorkspace = new() {
			WorkspaceByCpu = new() {
				[CpuType.Nes] = new CpuDebugWorkspace {
					Labels = new() { new CodeLabel { Address = 10, MemoryType = MemoryType.NesPrgRom, Label = "PersistedLabel", Comment = "Saved comment" } }
				}
			}
		};
		string workspacePath = Path.Combine(ConfigManager.DebuggerFolder, EmuApi.GetRomInfo().GetRomName() + ".json");
		File.WriteAllText(workspacePath, JsonSerializer.Serialize(savedWorkspace, typeof(DebugWorkspace), NexenSerializerContext.Default));
		Stopwatch captureTime = Stopwatch.StartNew();
		PansyData? data = PansyExporter.Capture(ConsoleType.Nes, "test");
		captureTime.Stop();
		Require(data != null, "Capture returned data");
		Require(data!.Symbols.Any(s => s.Address == 10 && s.Name == "PersistedLabel") &&
			data.Comments.Any(c => c.Address == 10 && c.Text == "Saved comment"),
			"Capture saved labels and comments without opening the debugger");
		int code = data.CodeDataMap.Count(b => (b & 1) != 0);
		int opcodes = data.CodeDataMap.Count(b => (b & 0x10) != 0);
		int dataBytes = data.CodeDataMap.Count(b => (b & 2) != 0);
		int subEntries = data.CodeDataMap.Count(b => (b & 8) != 0);
		int jumpTargets = data.CodeDataMap.Count(b => (b & 4) != 0);
		int jsr = data.CrossRefs.Count(x => x.Type == 1);
		int jmp = data.CrossRefs.Count(x => x.Type == 2);
		int branch = data.CrossRefs.Count(x => x.Type == 3);
		int reads = data.CrossRefs.Count(x => x.Type == 4);
		int writes = data.CrossRefs.Count(x => x.Type == 5);
		Console.WriteLine($"ROM size={data.RomSize} crc={data.RomCrc32:X8} code={code} opcodes={opcodes} data={dataBytes} subEntry={subEntries} jumpTarget={jumpTargets}");
		Console.WriteLine($"xrefs jsr={jsr} jmp={jmp} branch={branch} read={reads} write={writes}");
		Console.WriteLine($"NES snapshot: {captureTime.Elapsed.TotalMilliseconds:F1} ms");

		Require(code > 100 && opcodes > 50, "Code recorded");
		Require(opcodes <= code, "Opcode bytes are a subset of code bytes");
		Require(subEntries > 0 && jsr > 0, "JSR targets recorded");
		Require(jumpTargets > 0 && branch > 0, "Branch targets recorded");
		Require(data.CrossRefs.Count(x => x.Type == 1 && (data.CodeDataMap[x.To] & 8) == 0) == 0, "Every JSR target flagged as sub entry");

		var snapshotTimer = Stopwatch.StartNew();
		(UInt32 From, UInt32 To, byte Type)[] snapshotXrefs = Array.Empty<(UInt32, UInt32, byte)>();
		for(int i = 0; i < 64; i++) {
			snapshotXrefs = DebugApi.GetLightweightXrefs();
		}
		snapshotTimer.Stop();
		Require(data.CrossRefs.All(snapshotXrefs.Contains), "Repeated snapshots preserve recorded cross-references");
		Console.WriteLine($"64 cross-reference snapshots: {snapshotTimer.Elapsed.TotalMilliseconds:F1} ms");

		foreach(bool compress in new[] { false, true }) {
			string path = Path.Combine(root, compress ? "c.pansy" : "u.pansy");
			Stopwatch writeTime = Stopwatch.StartNew();
			PansyExporter.WriteFile(path, data, compress);
			writeTime.Stop();
			byte[] file = File.ReadAllBytes(path);
			Require(System.Text.Encoding.ASCII.GetString(file, 0, 5) == "PANSY", "Magic");
			Require(BitConverter.ToUInt16(file, 8) == 0x0100, "Version");
			Require((BitConverter.ToUInt16(file, 10) & 1) == (compress ? 1 : 0), "Compressed flag");
			Require((BitConverter.ToUInt16(file, 10) & 0x10) == 0, "NES has no CPU-state flag");
			Require(file[12] == 1, "NES platform id");
			Require(BitConverter.ToUInt32(file, 16) == data.RomSize, "Rom size");
			Require(BitConverter.ToUInt32(file, 20) == data.RomCrc32, "Rom crc");
			uint sectionCount = BitConverter.ToUInt32(file, 24);
			Require(sectionCount == 6, "Section count (cdm, symbols, comments, regions, metadata, xrefs)");

			bool sawCdm = false, sawXrefs = false;
			for(int i = 0; i < sectionCount; i++) {
				int e = 32 + i * 16;
				uint type = BitConverter.ToUInt32(file, e);
				uint off = BitConverter.ToUInt32(file, e + 4);
				uint comp = BitConverter.ToUInt32(file, e + 8);
				uint size = BitConverter.ToUInt32(file, e + 12);
				byte[] raw = file.AsSpan((int)off, (int)comp).ToArray();
				if(comp != size) {
					using var ds = new DeflateStream(new MemoryStream(raw), CompressionMode.Decompress);
					using var outMs = new MemoryStream();
					ds.CopyTo(outMs);
					raw = outMs.ToArray();
				}
				Require(raw.Length == size, "Section size matches");
				if(type == 1) {
					sawCdm = true;
					Require(raw.SequenceEqual(data.CodeDataMap), "CDM round-trips");
				}
				if(type == 6) {
					sawXrefs = true;
					Require(raw.Length == data.CrossRefs.Count * 9, "Xref section size");
				}
			}
			Require(sawCdm && sawXrefs, "CDM and cross-ref sections present");
			Console.WriteLine($"{(compress ? "compressed" : "raw")} pansy: {file.Length} bytes, write {writeTime.Elapsed.TotalMilliseconds:F1} ms");
		}

		//Recorder keeps working with the debugger attached
		DebugApi.InitializeDebugger();
		DebugWorkspaceManager.Load();
		LabelManager.SetLabel(11, MemoryType.NesPrgRom, "LiveLabel", "Live comment");
		PansyData liveData = PansyExporter.Capture(ConsoleType.Nes, "test")!;
		Require(liveData.Symbols.Any(s => s.Address == 11 && s.Name == "LiveLabel"), "Capture unsaved live labels");
		DebugWorkspaceManager.Save(true);
		Thread.Sleep(500);
		Require(DebugApi.IsLightweightCdlActive(), "Recorder survives debugger start");
		DebugApi.ReleaseDebugger();

		var integration = ConfigManager.Config.Debug.Integration;
		integration.PansyEnabled = true;
		integration.PansyAutoSaveMinutes = 0;
		integration.PansySaveOnUnload = true;
		BackgroundPansyExporter.ProcessNotification(new NotificationEventArgs { NotificationType = ConsoleNotificationType.GameLoaded });
		integration.PansyEnabled = false;
		BackgroundPansyExporter.ApplyConfig();
		Require(SpinWait.SpinUntil(() => !DebugApi.IsLightweightCdlActive(), 5000), "Disabling Pansy stops recording");
		integration.PansyEnabled = true;
		BackgroundPansyExporter.ApplyConfig();
		Require(SpinWait.SpinUntil(DebugApi.IsLightweightCdlActive, 5000), "Enabling Pansy starts recording");
		long gameGeneration = BackgroundPansyExporter.GameGeneration;
		string manualPath = Path.Combine(root, "manual.pansy");
		BackgroundPansyExporter.ExportTo(manualPath, gameGeneration);
		Require(File.ReadAllBytes(manualPath).AsSpan(0, 5).SequenceEqual("PANSY"u8), "Manual export writes a Pansy file");
		string autoPath = Path.Combine(ConfigManager.DebuggerFolder, EmuApi.GetRomInfo().GetRomName() + ".pansy");
		PansyData previous = new() {
			Platform = data.Platform, RomSize = data.RomSize, RomCrc32 = data.RomCrc32,
			CodeDataMap = new byte[data.CodeDataMap.Length],
			Symbols = new() { new PansySymbol(123, 1, 0, "PreviousSessionLabel") }
		};
		previous.CodeDataMap[^1] = 0x80;
		PansyExporter.WriteFile(autoPath, previous, true);
		BackgroundPansyExporter.ExportNow();
		BackgroundPansyExporter.WaitForPendingExports();
		byte[] merged = File.ReadAllBytes(autoPath);
		Require(merged.AsSpan(0, 5).SequenceEqual("PANSY"u8), "Scheduled export callback writes a Pansy file");
		Require((ReadSection(merged, 1)[^1] & 0x80) != 0 &&
			System.Text.Encoding.UTF8.GetString(ReadSection(merged, 2)).Contains("PreviousSessionLabel"),
			"Automatic exports retain earlier session code flags and labels");
		File.Delete(autoPath);
		object fileLock = typeof(BackgroundPansyExporter).GetField("_fileLock", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
		Task unload;
		bool returnedWithoutWriter;
		lock(fileLock) {
			unload = Task.Run(() => BackgroundPansyExporter.ProcessNotification(new NotificationEventArgs { NotificationType = ConsoleNotificationType.BeforeGameUnload }));
			returnedWithoutWriter = unload.Wait(5000);
			if(returnedWithoutWriter) {
				savedWorkspace.WorkspaceByCpu[CpuType.Nes].Labels.Add(new CodeLabel {
					Address = 12, MemoryType = MemoryType.NesPrgRom, Label = "NextSessionLabel"
				});
				File.WriteAllText(workspacePath, JsonSerializer.Serialize(savedWorkspace, typeof(DebugWorkspace), NexenSerializerContext.Default));
				BackgroundPansyExporter.ProcessNotification(new NotificationEventArgs { NotificationType = ConsoleNotificationType.GameLoaded });
				BackgroundPansyExporter.ProcessNotification(new NotificationEventArgs { NotificationType = ConsoleNotificationType.BeforeGameUnload });
			}
		}
		unload.GetAwaiter().GetResult();
		Require(returnedWithoutWriter, "Unload does not wait for the Pansy writer");
		BackgroundPansyExporter.WaitForPendingExports();
		byte[] afterSwitch = File.ReadAllBytes(autoPath);
		string switchedSymbols = System.Text.Encoding.UTF8.GetString(ReadSection(afterSwitch, 2));
		Require(switchedSymbols.Contains("LiveLabel") && switchedSymbols.Contains("NextSessionLabel"),
			"Queued game-switch snapshots are saved and merged in order");
		bool rejectedStaleGame = false;
		try {
			BackgroundPansyExporter.ExportTo(manualPath, gameGeneration);
		} catch(InvalidOperationException) {
			rejectedStaleGame = true;
		}
		Require(rejectedStaleGame, "Manual export rejects an unloaded game");
		File.Delete(autoPath);
		integration.PansySaveOnUnload = false;
		BackgroundPansyExporter.ProcessNotification(new NotificationEventArgs { NotificationType = ConsoleNotificationType.GameLoaded });
		BackgroundPansyExporter.ProcessNotification(new NotificationEventArgs { NotificationType = ConsoleNotificationType.BeforeGameUnload });
		Require(!File.Exists(autoPath), "Unload export respects the disabled setting");

		byte[] mismatched = (byte[])merged.Clone();
		mismatched[20] ^= 1;
		File.WriteAllBytes(autoPath, mismatched);
		TextWriter originalError = Console.Error;
		using(StringWriter errors = new()) {
			try {
				Console.SetError(errors);
				BackgroundPansyExporter.ProcessNotification(new NotificationEventArgs { NotificationType = ConsoleNotificationType.GameLoaded });
				BackgroundPansyExporter.ExportNow();
				BackgroundPansyExporter.WaitForPendingExports();
			} finally {
				Console.SetError(originalError);
			}
			Require(errors.ToString().Contains("Pansy export failed") && File.ReadAllBytes(autoPath).SequenceEqual(mismatched),
				"Background export reports a mismatched file without overwriting it");
		}
		BackgroundPansyExporter.ProcessNotification(new NotificationEventArgs { NotificationType = ConsoleNotificationType.BeforeGameUnload });
		File.Delete(autoPath);

		DebugApi.StopLightweightCdl();
		Require(!DebugApi.IsLightweightCdlActive(), "Recorder stopped");
		double off2 = MeasureFps(4000);
		double offAvg = (off1 + off2) / 2;
		Console.WriteLine($"fps off={off1:F0}/{off2:F0} on={on:F0} => recorder overhead {(1 - on / offAvg) * 100:F1}%");

		//Unloading a game while recording must not crash
		Require(DebugApi.StartLightweightCdl(), "Restart recorder");
		integration.PansySaveOnUnload = true;
		BackgroundPansyExporter.ProcessNotification(new NotificationEventArgs { NotificationType = ConsoleNotificationType.GameLoaded });
		Task drain;
		using ManualResetEventSlim drainStarted = new();
		lock(fileLock) {
			BackgroundPansyExporter.ProcessNotification(new NotificationEventArgs { NotificationType = ConsoleNotificationType.BeforeGameUnload });
			EmuApi.Stop();
			drain = Task.Run(() => {
				drainStarted.Set();
				BackgroundPansyExporter.WaitForPendingExports();
			});
			Require(drainStarted.Wait(5000) && !drain.Wait(250), "Shutdown waits for the blocked pending export");
		}
		drain.GetAwaiter().GetResult();
		Require(File.Exists(autoPath), "Queued snapshot survives native teardown and shutdown drain");
		Require(!DebugApi.IsLightweightCdlActive(), "Recorder released with the game");

		Console.WriteLine("Testing NES fixtures");
		byte[] fixture = new byte[16 + 32768 + 8192];
		"NES\x1a"u8.CopyTo(fixture);
		fixture[4] = 2;
		fixture[5] = 1;
		byte[] codeFixture = { 0xA9, 0x01, 0xD0, 0x01, 0xEA, 0xAD, 0x00, 0x80, 0x4C, 0x00, 0x80 };
		codeFixture.CopyTo(fixture, 16);
		fixture[16 + 0x7FFC] = 0x00;
		fixture[16 + 0x7FFD] = 0x80;
		string fixturePath = Path.Combine(root, "close-branch.nes");
		File.WriteAllBytes(fixturePath, fixture);
		Require(EmuApi.LoadRom(fixturePath), "Load close-branch fixture");
		Require(DebugApi.StartLightweightCdl(), "Start fixture recorder");
		Thread.Sleep(500);
		PansyData fixtureData = PansyExporter.Capture(ConsoleType.Nes, "fixture")!;
		Require(!fixtureData.Symbols.Any(s => s.Name == "LiveLabel" || s.Name == "PersistedLabel"),
			"Do not export another game's labels");
		Require(fixtureData.CrossRefs.Contains((2u, 5u, (byte)3)), "Record a short forward branch");
		Require((fixtureData.CodeDataMap[0] & 0x40) != 0, "Record ROM data reads in Pansy map");
		Parallel.For(0, 8, _ => {
			PansyData snapshot = PansyExporter.Capture(ConsoleType.Nes, "fixture")!;
			Require(snapshot.CrossRefs.Contains((2u, 5u, (byte)3)), "Concurrent snapshot preserves recorded branch");
		});
		using(var powerCycle = new ManualResetEventSlim()) {
			using var listener = new NotificationListener();
			listener.OnNotification += e => {
				if(e.NotificationType == ConsoleNotificationType.GameLoaded && e.Parameter != IntPtr.Zero
					&& Marshal.PtrToStructure<GameLoadedEventParams>(e.Parameter).IsPowerCycle) {
					powerCycle.Set();
				}
			};
			EmuApi.ExecuteShortcut(new ExecuteShortcutParams { Shortcut = EmulatorShortcut.ExecPowerCycle });
			Require(powerCycle.Wait(5000), "Power cycle completes");
		}
		Thread.Sleep(250);
		Require(DebugApi.IsLightweightCdlActive(), "Recorder survives power cycle");
		Require(PansyExporter.Capture(ConsoleType.Nes, "fixture")!.CrossRefs.Contains((2u, 5u, (byte)3)),
			"Recorder preserves data after power cycle");
		DebugApi.StopLightweightCdl();
		EmuApi.Stop();

		byte[] mapperFixture = new byte[16 + 65536 + 8192];
		"NES\x1a"u8.CopyTo(mapperFixture);
		mapperFixture[4] = 4;
		mapperFixture[5] = 1;
		mapperFixture[6] = 0x20;
		mapperFixture[16] = 0xFF;
		mapperFixture[16 + 0x4000] = 0xFF;
		byte[] mapperCode = {
			0xEE, 0x00, 0xC1,
			0xA9, 0x00, 0x8D, 0x00, 0x80, 0xAD, 0x00, 0x80,
			0xA9, 0x01, 0x8D, 0x00, 0x80, 0xAD, 0x00, 0x80,
			0x4C, 0x00, 0xC0
		};
		mapperCode.CopyTo(mapperFixture, 16 + 0xC000);
		mapperFixture[16 + 0xFFFC] = 0x00;
		mapperFixture[16 + 0xFFFD] = 0xC0;
		string mapperPath = Path.Combine(root, "typed-xrefs.nes");
		File.WriteAllBytes(mapperPath, mapperFixture);
		Require(EmuApi.LoadRom(mapperPath), "Load typed-xref fixture");
		Require(DebugApi.StartLightweightCdl(), "Start typed-xref recorder");
		PansyData? mapperData = null;
		Require(SpinWait.SpinUntil(() => {
			mapperData = PansyExporter.Capture(ConsoleType.Nes, "mapper");
			return mapperData != null && (mapperData.CodeDataMap[0] & 0x40) != 0 && (mapperData.CodeDataMap[0x4000] & 0x40) != 0;
		}, 5000), "Record reads from both mappings after NES bank switches");
		Require(mapperData!.CrossRefs.Contains((0xC000u, 0xC100u, (byte)4)), "Record read cross-reference");
		Require(mapperData.CrossRefs.Contains((0xC000u, 0xC100u, (byte)5)), "Retain write cross-reference with same endpoints");
		DebugApi.StopLightweightCdl();
		EmuApi.Stop();

		PansyData sourceData = new() { RomSize = 32 };
		PansyExporter.CaptureSourceMap(sourceData, new TestSourceProvider(), MemoryType.NesPrgRom);
		Require(sourceData.SourceMap.Count == 1, "Only ROM source mappings are collected");
		byte[] sourceFile = PansyExporter.Write(sourceData, false);
		Require((BitConverter.ToUInt16(sourceFile, 10) & 2) != 0, "Source-map header flag");
		int sectionCountOffset = 24;
		int sourceSection = Enumerable.Range(0, (int)BitConverter.ToUInt32(sourceFile, sectionCountOffset))
			.Select(i => 32 + i * 16).Single(i => BitConverter.ToUInt32(sourceFile, i) == 7);
		int sourceOffset = (int)BitConverter.ToUInt32(sourceFile, sourceSection + 4);
		using(var reader = new BinaryReader(new MemoryStream(sourceFile, sourceOffset, sourceFile.Length - sourceOffset))) {
			Require(reader.ReadUInt16() == 1, "Source-map file count");
			Require(System.Text.Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadUInt16())) == "main.asm", "Source-map filename");
			Require(reader.ReadUInt32() == 5 && reader.ReadUInt16() == 0 && reader.ReadUInt16() == 2 && reader.ReadUInt16() == 1,
				"Source-map address and location");
		}

		Console.WriteLine("Testing safe Pansy session merging");
		string mergePath = Path.Combine(root, "merge.pansy");
		PansyData oldSession = new() {
			Platform = 2, RomSize = 32, RomCrc32 = 123, CodeDataMap = new byte[32],
			SourceFiles = new() { "old.asm" }, SourceMap = new() { new PansySourceLocation(5, 0, 2, 1) },
			CpuStates = new() { new PansyCpuState(0x8000, 3, 0, 0, 1) },
			CrossRefs = new() { (1, 2, 1) }
		};
		PansyData newSession = new() {
			Platform = 2, RomSize = 32, RomCrc32 = 123, CodeDataMap = new byte[32],
			SourceFiles = new() { "new.asm" }, SourceMap = new() { new PansySourceLocation(6, 0, 3, 1) },
			CpuStates = new() { new PansyCpuState(0x8000, 0, 1, 2, 0) },
			CrossRefs = new() { (3, 4, 2) }
		};
		PansyExporter.WriteFile(mergePath, oldSession, true);
		PansyExporter.WriteFile(mergePath, newSession, false, true);
		byte[] mergedSessions = File.ReadAllBytes(mergePath);
		Require(ReadSection(mergedSessions, 9).Length == 18 && ReadSection(mergedSessions, 6).Length == 18,
			"Merging preserves CPU states and cross-references from both sessions");
		using(var reader = new BinaryReader(new MemoryStream(ReadSection(mergedSessions, 7)))) {
			Require(reader.ReadUInt16() == 2, "Merged source map has both files");
			Require(System.Text.Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadUInt16())) == "old.asm" &&
				System.Text.Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadUInt16())) == "new.asm", "Merged source filenames");
			Require(reader.ReadUInt32() == 5 && reader.ReadUInt16() == 0 && reader.ReadUInt16() == 2 && reader.ReadUInt16() == 1 &&
				reader.ReadUInt32() == 6 && reader.ReadUInt16() == 1 && reader.ReadUInt16() == 3 && reader.ReadUInt16() == 1,
				"Merged source entries reference the correct files");
		}
		foreach(string problem in new[] { "mismatch", "unknown", "truncated" }) {
			byte[] invalid = (byte[])mergedSessions.Clone();
			if(problem == "mismatch") {
				invalid[20] ^= 1;
			} else if(problem == "unknown") {
				BitConverter.GetBytes(0xFEu).CopyTo(invalid, 32);
			} else {
				Array.Resize(ref invalid, invalid.Length - 1);
			}
			File.WriteAllBytes(mergePath, invalid);
			bool refused = false;
			try {
				PansyExporter.WriteFile(mergePath, oldSession, false, true);
			} catch(InvalidDataException) {
				refused = true;
			}
			Require(refused && File.ReadAllBytes(mergePath).SequenceEqual(invalid),
				$"Refuse {problem} existing Pansy files without changing them");
		}

		Console.WriteLine("Testing SNES CPU-state capture");
		byte[] snesRom = new byte[32768];
		byte[] snesCode = {
			0x38, 0xFB, 0x18, 0xFB, 0xC2, 0x30, 0xA9, 0x34, 0x12, 0x5B,
			0xE2, 0x30, 0xA9, 0x5A, 0x48, 0xAB,
			0xAF, 0x00, 0x90, 0x00, 0xAF, 0x00, 0x21, 0x00,
			0xAF, 0x00, 0x21, 0x7E, 0x4C, 0x00, 0x81
		};
		snesCode.CopyTo(snesRom, 0);
		Array.Fill(snesRom, (byte)0xEA, 0x100, 0x500);
		snesRom[0x600] = 0x4C;
		snesRom[0x601] = 0x00;
		snesRom[0x602] = 0x80;
		System.Text.Encoding.ASCII.GetBytes("NEXEN TEST ROM       ").CopyTo(snesRom, 0x7FC0);
		snesRom[0x7FD5] = 0x20;
		snesRom[0x7FD7] = 5;
		snesRom[0x7FDC] = 0xFF;
		snesRom[0x7FDD] = 0xFF;
		snesRom[0x7FFC] = 0;
		snesRom[0x7FFD] = 0x80;
		string snesPath = Path.Combine(root, "cpu-state.sfc");
		File.WriteAllBytes(snesPath, snesRom);
		Require(EmuApi.LoadRom(snesPath), "Load synthetic SNES ROM");
		Require(DebugApi.StartLightweightCdl(), "Start SNES recorder");
		PansyData? snesData = null;
		Require(SpinWait.SpinUntil(() => {
			snesData = PansyExporter.Capture(ConsoleType.Snes, "snes");
			return snesData != null && snesData.CpuStates.Count > 1024 && snesData.CpuStates.Any(s => s.Address == 0x8002 && s.Mode == 1 && s.Flags == 3)
				&& snesData.CpuStates.Any(s => s.Address == 0x8006 && s.Mode == 0 && s.Flags == 0)
				&& snesData.CpuStates.Any(s => s.Address == 0x8010 && s.DataBank == 0x5A && s.DirectPage == 0x1234)
				&& (snesData.CodeDataMap[0x1000] & 0x40) != 0
				&& snesData.CpuStates.Any(s => s.Address == 0x8000 && s.Mode == 0)
				&& snesData.CpuStates.Any(s => s.Address == 0x8000 && s.Mode == 1);
		}, 5000), "Record SNES emulation/native modes, register widths, data bank and direct page");
		Require(snesData!.CpuStates.Any(s => s.Address == 0x8000 && s.Mode == 0) &&
			snesData.CpuStates.Any(s => s.Address == 0x8000 && s.Mode == 1),
			"Preserve distinct SNES states observed at the same address");
		Require((snesData.CodeDataMap[0x2100] & 0x40) == 0, "SNES register and RAM reads are not recorded as ROM");
		foreach(bool compress in new[] { false, true }) {
			byte[] snesFile = PansyExporter.Write(snesData!, compress);
			Require((BitConverter.ToUInt16(snesFile, 10) & 0x10) != 0, "SNES CPU-state header flag");
			int cpuSection = Enumerable.Range(0, (int)BitConverter.ToUInt32(snesFile, 24))
				.Select(i => 32 + i * 16).Single(i => BitConverter.ToUInt32(snesFile, i) == 9);
			int cpuOffset = (int)BitConverter.ToUInt32(snesFile, cpuSection + 4);
			int storedSize = (int)BitConverter.ToUInt32(snesFile, cpuSection + 8);
			int cpuSize = (int)BitConverter.ToUInt32(snesFile, cpuSection + 12);
			Require(cpuSize == snesData!.CpuStates.Count * 9, "CPU-state section contains complete entries");
			using var stored = new MemoryStream(snesFile, cpuOffset, storedSize);
			using var raw = new MemoryStream();
			if(storedSize != cpuSize) {
				using var deflate = new DeflateStream(stored, CompressionMode.Decompress);
				deflate.CopyTo(raw);
			} else {
				stored.CopyTo(raw);
			}
			raw.Position = 0;
			using var reader = new BinaryReader(raw);
			var decoded = new List<PansyCpuState>();
			while(raw.Position < raw.Length) {
				decoded.Add(new PansyCpuState(reader.ReadUInt32(), reader.ReadByte(), reader.ReadByte(), reader.ReadUInt16(), reader.ReadByte()));
			}
			Require(decoded.SequenceEqual(snesData.CpuStates.OrderBy(s => s.Address)), "SNES CPU-state section round-trips");
		}
		Parallel.For(0, 8, _ => {
			Require(DebugApi.GetLightweightSnesStates().Any(s => s.Address == 0x8010),
				"Concurrent SNES snapshot preserves recorded CPU state");
		});
		using(var powerCycle = new ManualResetEventSlim()) {
			using var listener = new NotificationListener();
			listener.OnNotification += e => {
				if(e.NotificationType == ConsoleNotificationType.GameLoaded && e.Parameter != IntPtr.Zero
					&& Marshal.PtrToStructure<GameLoadedEventParams>(e.Parameter).IsPowerCycle) {
					powerCycle.Set();
				}
			};
			EmuApi.ExecuteShortcut(new ExecuteShortcutParams { Shortcut = EmulatorShortcut.ExecPowerCycle });
			Require(powerCycle.Wait(5000), "SNES power cycle completes");
		}
		Require(DebugApi.IsLightweightCdlActive() && DebugApi.GetLightweightSnesStates().Any(s => s.Address == 0x8010),
			"SNES recorder preserves CPU states after power cycle");
		DebugApi.StopLightweightCdl();
		EmuApi.Stop();

		if(args.Length == 3) {
			Require(EmuApi.LoadRom(args[2]), "Load SNES benchmark ROM");
			Thread.Sleep(500);
			double snesOff1 = MeasureFps(4000, CpuType.Snes);
			Require(DebugApi.StartLightweightCdl(), "Start SNES benchmark recorder");
			double snesOn = MeasureFps(4000, CpuType.Snes);
			DebugApi.StopLightweightCdl();
			double snesOff2 = MeasureFps(4000, CpuType.Snes);
			Console.WriteLine($"SNES fps off={snesOff1:F0}/{snesOff2:F0} on={snesOn:F0} => recorder overhead {(1 - snesOn / ((snesOff1 + snesOff2) / 2)) * 100:F1}%");
			EmuApi.Stop();
		}

		Console.WriteLine("PASS");
	} finally {
		EmuApi.Release();
	}
	return 0;
} catch(Exception ex) {
	Console.Error.WriteLine(ex.Message);
	return 1;
} finally {
	try { Directory.Delete(root, true); } catch { }
}

sealed class TestSourceProvider : ISymbolProvider, IFileDataProvider
{
	public DateTime SymbolFileStamp => DateTime.MinValue;
	public string SymbolPath => "";
	public string[] Data { get; } = { "ram", "code" };
	public List<SourceFileInfo> SourceFiles => new() { new SourceFileInfo("main.asm", true, this) };
	public AddressInfo? GetLineAddress(SourceFileInfo file, int lineIndex) => lineIndex == 1
		? new AddressInfo { Address = 5, Type = MemoryType.NesPrgRom }
		: new AddressInfo { Address = 0, Type = MemoryType.NesInternalRam };
	public AddressInfo? GetLineEndAddress(SourceFileInfo file, int lineIndex) => null;
	public string? GetSourceCodeLine(int prgRomAddress) => null;
	public SourceCodeLocation? GetSourceCodeLineInfo(AddressInfo address) => null;
	public AddressInfo? GetSymbolAddressInfo(SourceSymbol symbol) => null;
	public SourceCodeLocation? GetSymbolDefinition(SourceSymbol symbol) => null;
	public SourceSymbol? GetSymbol(string word, int scopeStart, int scopeEnd) => null;
	public List<SourceSymbol> GetSymbols() => new();
	public int GetSymbolSize(SourceSymbol srcSymbol) => 0;
}
