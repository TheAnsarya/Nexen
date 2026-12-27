// Usage: PansyTests <path to NexenCore.dll> <path to an NES ROM>
// Verifies the lightweight recorder + Pansy writer end to end, and measures emulation speed with the recorder off/on.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Nexen.Config;
using Nexen.Config.Shortcuts;
using Nexen.Debugger.Labels;
using Nexen.Debugger.Integration;
using Nexen.Interop;

static void Require(bool condition, string message)
{
	if(!condition) {
		throw new Exception("FAILED: " + message);
	}
}

static uint Frames() => EmuApi.GetTimingInfo(CpuType.Nes).FrameCount;

static double MeasureFps(int ms)
{
	uint start = Frames();
	Stopwatch sw = Stopwatch.StartNew();
	Thread.Sleep(ms);
	uint end = Frames();
	return (end - start) / sw.Elapsed.TotalSeconds;
}

if(args.Length != 2) {
	Console.Error.WriteLine("Usage: PansyTests <NexenCore.dll> <nes rom>");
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
		Require(EmuApi.LoadRom(args[1]), "Load ROM");
		new EmulationConfig { EmulationSpeed = 0 }.ApplyConfig();
		Thread.Sleep(500);

		Require(!DebugApi.IsLightweightCdlActive(), "Recorder is off by default");
		double off1 = MeasureFps(4000);

		Require(DebugApi.StartLightweightCdl(), "Start recorder");
		Require(DebugApi.IsLightweightCdlActive(), "Recorder is active");
		double on = MeasureFps(4000);

		PansyData? data = PansyExporter.Capture(ConsoleType.Nes, "test");
		Require(data != null, "Capture returned data");
		int code = data!.CodeDataMap.Count(b => (b & 1) != 0);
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

		Require(code > 100 && opcodes > 50, "Code recorded");
		Require(opcodes <= code, "Opcode bytes are a subset of code bytes");
		Require(subEntries > 0 && jsr > 0, "JSR targets recorded");
		Require(jumpTargets > 0 && branch > 0, "Branch targets recorded");
		Require(data.CrossRefs.Count(x => x.Type == 1 && (data.CodeDataMap[x.To] & 8) == 0) == 0, "Every JSR target flagged as sub entry");

		foreach(bool compress in new[] { false, true }) {
			string path = Path.Combine(root, compress ? "c.pansy" : "u.pansy");
			PansyExporter.WriteFile(path, data, compress);
			byte[] file = File.ReadAllBytes(path);
			Require(System.Text.Encoding.ASCII.GetString(file, 0, 5) == "PANSY", "Magic");
			Require(BitConverter.ToUInt16(file, 8) == 0x0100, "Version");
			Require((BitConverter.ToUInt16(file, 10) & 1) == (compress ? 1 : 0), "Compressed flag");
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
			Console.WriteLine($"{(compress ? "compressed" : "raw")} pansy: {file.Length} bytes");
		}

		//Recorder keeps working with the debugger attached
		DebugApi.InitializeDebugger();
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
		BackgroundPansyExporter.ExportNow();
		Require(File.ReadAllBytes(autoPath).AsSpan(0, 5).SequenceEqual("PANSY"u8), "Scheduled export callback writes a Pansy file");
		File.Delete(autoPath);
		BackgroundPansyExporter.ProcessNotification(new NotificationEventArgs { NotificationType = ConsoleNotificationType.BeforeGameUnload });
		Require(File.ReadAllBytes(autoPath).AsSpan(0, 5).SequenceEqual("PANSY"u8), "Unload export writes a Pansy file");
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

		DebugApi.StopLightweightCdl();
		Require(!DebugApi.IsLightweightCdlActive(), "Recorder stopped");
		double off2 = MeasureFps(4000);
		double offAvg = (off1 + off2) / 2;
		Console.WriteLine($"fps off={off1:F0}/{off2:F0} on={on:F0} => recorder overhead {(1 - on / offAvg) * 100:F1}%");

		//Unloading a game while recording must not crash
		Require(DebugApi.StartLightweightCdl(), "Restart recorder");
		EmuApi.Stop();
		Require(!DebugApi.IsLightweightCdlActive(), "Recorder released with the game");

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
		byte[] mapperCode = { 0xEE, 0x00, 0xC1, 0x4C, 0x00, 0xC0 };
		mapperCode.CopyTo(mapperFixture, 16 + 0xC000);
		mapperFixture[16 + 0xFFFC] = 0x00;
		mapperFixture[16 + 0xFFFD] = 0xC0;
		string mapperPath = Path.Combine(root, "typed-xrefs.nes");
		File.WriteAllBytes(mapperPath, mapperFixture);
		Require(EmuApi.LoadRom(mapperPath), "Load typed-xref fixture");
		Require(DebugApi.StartLightweightCdl(), "Start typed-xref recorder");
		Thread.Sleep(500);
		PansyData mapperData = PansyExporter.Capture(ConsoleType.Nes, "mapper")!;
		Require(mapperData.CrossRefs.Contains((0xC000u, 0xC100u, (byte)4)), "Record read cross-reference");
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
