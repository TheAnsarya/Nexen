// Usage: PansyTests <path to NexenCore.dll> <path to an NES ROM>
// Verifies the lightweight recorder + Pansy writer end to end, and measures emulation speed with the recorder off/on.
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Nexen.Config;
using Nexen.Debugger.Labels;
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

		DebugApi.StopLightweightCdl();
		Require(!DebugApi.IsLightweightCdlActive(), "Recorder stopped");
		double off2 = MeasureFps(4000);
		double offAvg = (off1 + off2) / 2;
		Console.WriteLine($"fps off={off1:F0}/{off2:F0} on={on:F0} => recorder overhead {(1 - on / offAvg) * 100:F1}%");

		//Unloading a game while recording must not crash
		Require(DebugApi.StartLightweightCdl(), "Restart recorder");
		EmuApi.Stop();
		Require(!DebugApi.IsLightweightCdlActive(), "Recorder released with the game");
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
