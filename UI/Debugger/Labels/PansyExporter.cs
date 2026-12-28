using Nexen.Interop;
using Nexen.Debugger.Integration;
using Nexen.Debugger.Utilities;
using Nexen.Config;
using Nexen.Utilities;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Nexen.Debugger.Labels
{
	/// <summary>
	/// Snapshot of everything exported to a .pansy file.
	/// ROM addresses use PRG ROM offsets except CPU-state entries, which use CPU addresses.
	/// </summary>
	public class PansyData
	{
		public byte Platform;
		public uint RomSize;
		public uint RomCrc32;
		public string Name = "";
		public string Version = "";
		public byte[] CodeDataMap = Array.Empty<byte>();
		public List<PansySymbol> Symbols = new();
		public List<PansyComment> Comments = new();
		public List<PansyRegion> Regions = new();
		public List<(uint From, uint To, byte Type)> CrossRefs = new();
		public List<string> SourceFiles = new();
		public List<PansySourceLocation> SourceMap = new();
		public List<PansyCpuState> CpuStates = new();
		internal byte[]? ExistingMetadata;
		internal ushort AdditionalFlags;
	}

	public record PansySymbol(uint Address, byte Type, byte Flags, string Name);
	public record PansyComment(uint Address, byte Type, string Text);
	public record PansyRegion(uint Start, uint End, byte Type, byte Bank, string Name);
	public record PansySourceLocation(uint Address, ushort FileIndex, ushort Line, ushort Column);
	public readonly record struct PansyCpuState(uint Address, byte Flags, byte DataBank, ushort DirectPage, byte Mode);

	public static class PansyExporter
	{
		private const ushort FormatVersion = 0x0100;
		private const ushort FlagCompressed = 1 << 0;
		private const ushort FlagSourceMap = 1 << 1;
		private const ushort FlagCrossRefs = 1 << 2;
		private const ushort FlagCpuState = 1 << 4;

		private const uint SectionCodeDataMap = 1;
		private const uint SectionSymbols = 2;
		private const uint SectionComments = 3;
		private const uint SectionRegions = 4;
		private const uint SectionCrossRefs = 6;
		private const uint SectionSourceMap = 7;
		private const uint SectionMetadata = 8;
		private const uint SectionCpuState = 9;

		//Symbol flag: address is in the label's own memory space (RAM, registers, ...) rather than a PRG ROM offset
		public const byte SymbolFlagNotRom = 1;

		public static byte GetPlatformId(ConsoleType type)
		{
			return type switch {
				ConsoleType.Nes => 1,
				ConsoleType.Snes => 2,
				ConsoleType.Gameboy => 3,
				ConsoleType.Gba => 4,
				ConsoleType.Sms => 6,
				ConsoleType.PcEngine => 7,
				ConsoleType.Ws => 0x0A,
				_ => 0
			};
		}

		/// <summary>
		/// Builds a snapshot from the native recorder, the label manager and static console information.
		/// Returns null if the recorder is not running.
		/// </summary>
		public static PansyData? Capture(ConsoleType consoleType, string romName)
		{
			if(!DebugApi.IsLightweightCdlActive()) {
				return null;
			}

			CpuType cpuType = consoleType.GetMainCpuType();
			MemoryType prgType = cpuType.GetPrgRomMemoryType();

			PansyData data = new() {
				Platform = GetPlatformId(consoleType),
				RomSize = DebugApi.GetPrgRomSize(prgType),
				RomCrc32 = DebugApi.GetPrgRomCrc32(prgType),
				Name = romName,
				Version = typeof(PansyExporter).Assembly.GetName().Version?.ToString() ?? "",
				CodeDataMap = DebugApi.GetLightweightCdl(prgType)
			};

			foreach(var xref in DebugApi.GetLightweightXrefs()) {
				data.CrossRefs.Add(xref);
			}
			if(consoleType == ConsoleType.Snes) {
				foreach(var state in DebugApi.GetLightweightSnesStates()) {
					data.CpuStates.Add(new PansyCpuState(state.Address, (byte)((state.State >> 25) & 3),
						(byte)(state.State >> 16), (ushort)state.State, (byte)((state.State >> 24) & 1)));
				}
			}

			RomInfo rom = EmuApi.GetRomInfo();
			bool workspaceLoaded = DebugWorkspaceManager.IsLoadedFor(rom);
			IEnumerable<CodeLabel> labels;
			if(workspaceLoaded) {
				labels = LabelManager.GetAllLabels();
			} else {
				string path = Path.Combine(ConfigManager.DebuggerFolder, rom.GetRomName() + ".json");
				if(File.Exists(path)) {
					DebugWorkspace workspace = (DebugWorkspace?)JsonSerializer.Deserialize(File.ReadAllText(path), typeof(DebugWorkspace), NexenSerializerContext.Default)
						?? throw new InvalidDataException("The debugger workspace is empty.");
					labels = workspace.WorkspaceByCpu.Where(w => rom.CpuTypes.Contains(w.Key)).SelectMany(w => w.Value.Labels);
				} else {
					labels = Array.Empty<CodeLabel>();
				}
			}
			foreach(CodeLabel label in labels) {
				bool isRom = label.MemoryType == prgType;
				if(label.Label.Length > 0) {
					data.Symbols.Add(new PansySymbol(label.Address, 1, isRom ? (byte)0 : SymbolFlagNotRom, label.Label));
				}
				if(label.Comment.Length > 0) {
					data.Comments.Add(new PansyComment(label.Address, 1, label.Comment.Replace("\r", "")));
				}
			}

			data.Regions.AddRange(GetRegions(consoleType, data.RomSize));
			if(workspaceLoaded && DebugWorkspaceManager.SymbolProvider is ISymbolProvider provider) {
				CaptureSourceMap(data, provider, prgType);
			}
			return data;
		}

		public static void CaptureSourceMap(PansyData data, ISymbolProvider provider, MemoryType prgType)
		{
			foreach(SourceFileInfo file in provider.SourceFiles) {
				ushort? fileIndex = null;
				for(int line = 0; line < file.Data.Length; line++) {
					AddressInfo? address = provider.GetLineAddress(file, line);
					if(address == null || address.Value.Type != prgType || address.Value.Address < 0 || (uint)address.Value.Address >= data.RomSize) {
						continue;
					}
					if(line >= ushort.MaxValue) {
						throw new InvalidDataException("A Pansy source line exceeds the format limit.");
					}
					if(fileIndex == null) {
						if(data.SourceFiles.Count >= ushort.MaxValue) {
							throw new InvalidDataException("Too many Pansy source files.");
						}
						fileIndex = (ushort)data.SourceFiles.Count;
						data.SourceFiles.Add(file.Name);
					}
					data.SourceMap.Add(new PansySourceLocation((uint)address.Value.Address, fileIndex.Value, (ushort)(line + 1), 1));
				}
			}
		}

		private static IEnumerable<PansyRegion> GetRegions(ConsoleType type, uint romSize)
		{
			yield return new PansyRegion(0, Math.Max(romSize, 1) - 1, 1, 0, "PRG ROM");

			//CPU address space layout of the main CPU
			switch(type) {
				case ConsoleType.Nes:
					yield return new PansyRegion(0x0000, 0x07FF, 6, 0, "Internal RAM");
					yield return new PansyRegion(0x2000, 0x3FFF, 4, 0, "PPU registers");
					yield return new PansyRegion(0x4000, 0x401F, 4, 0, "APU/IO registers");
					yield return new PansyRegion(0x6000, 0x7FFF, 5, 0, "Save/Work RAM");
					break;

				case ConsoleType.Gameboy:
					yield return new PansyRegion(0x8000, 0x9FFF, 3, 0, "Video RAM");
					yield return new PansyRegion(0xA000, 0xBFFF, 5, 0, "Cartridge RAM");
					yield return new PansyRegion(0xC000, 0xDFFF, 6, 0, "Work RAM");
					yield return new PansyRegion(0xFF00, 0xFF7F, 4, 0, "I/O registers");
					yield return new PansyRegion(0xFF80, 0xFFFE, 2, 0, "High RAM");
					break;
			}
		}

		public static byte[] Write(PansyData data, bool compress)
		{
			var sections = new List<(uint Type, byte[] Data)> {
				(SectionCodeDataMap, data.CodeDataMap),
				(SectionSymbols, BuildSymbols(data)),
				(SectionComments, BuildComments(data)),
				(SectionRegions, BuildRegions(data)),
				(SectionMetadata, data.ExistingMetadata ?? BuildMetadata(data))
			};

			if(data.CrossRefs.Count > 0) {
				sections.Add((SectionCrossRefs, BuildCrossRefs(data)));
			}
			if(data.SourceMap.Count > 0) {
				sections.Add((SectionSourceMap, BuildSourceMap(data)));
			}
			if(data.CpuStates.Count > 0) {
				sections.Add((SectionCpuState, BuildCpuStates(data)));
			}

			ushort flags = data.AdditionalFlags;
			if(compress) {
				flags |= FlagCompressed;
			}
			if(data.CrossRefs.Count > 0) {
				flags |= FlagCrossRefs;
			}
			if(data.SourceMap.Count > 0) {
				flags |= FlagSourceMap;
			}
			if(data.CpuStates.Count > 0) {
				flags |= FlagCpuState;
			}

			var stored = sections.Select(s => {
				if(compress && s.Data.Length > 0) {
					byte[] packed = Deflate(s.Data);
					if(packed.Length < s.Data.Length) {
						return (s.Type, Data: packed, Size: (uint)s.Data.Length);
					}
				}
				return (s.Type, Data: s.Data, Size: (uint)s.Data.Length);
			}).ToList();

			using MemoryStream ms = new();
			using BinaryWriter w = new(ms, Encoding.UTF8, true);

			w.Write(Encoding.ASCII.GetBytes("PANSY\0\0\0"));
			w.Write(FormatVersion);
			w.Write(flags);
			w.Write(data.Platform);
			w.Write((byte)0);
			w.Write((ushort)0);
			w.Write(data.RomSize);
			w.Write(data.RomCrc32);
			w.Write((uint)stored.Count);
			w.Write((uint)0);

			uint offset = 32 + (uint)stored.Count * 16;
			foreach(var s in stored) {
				w.Write(s.Type);
				w.Write(offset);
				w.Write((uint)s.Data.Length);
				w.Write(s.Size);
				offset += (uint)s.Data.Length;
			}

			foreach(var s in stored) {
				w.Write(s.Data);
			}

			w.Flush();
			return ms.ToArray();
		}

		/// <summary>Writes atomically so a crash or a concurrent reader never sees a partial file.</summary>
		public static void WriteFile(string path, PansyData data, bool compress, bool mergeExisting = false)
		{
			if(mergeExisting && File.Exists(path)) {
				PansySnapshotMerger.Merge(File.ReadAllBytes(path), data);
			}
			byte[] bytes = Write(data, compress);
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			string tmp = path + ".tmp";
			File.WriteAllBytes(tmp, bytes);
			File.Move(tmp, path, true);
		}

		private static byte[] Deflate(byte[] input)
		{
			using MemoryStream output = new();
			using(DeflateStream ds = new(output, CompressionLevel.Optimal, true)) {
				ds.Write(input, 0, input.Length);
			}
			return output.ToArray();
		}

		private static void WriteString(BinaryWriter w, string s)
		{
			byte[] bytes = Encoding.UTF8.GetBytes(s);
			if(bytes.Length > ushort.MaxValue) {
				throw new InvalidDataException("A Pansy string exceeds the format limit.");
			}
			w.Write((ushort)bytes.Length);
			w.Write(bytes);
		}

		private static byte[] BuildSymbols(PansyData data)
		{
			using MemoryStream ms = new();
			using BinaryWriter w = new(ms);
			foreach(PansySymbol s in data.Symbols.OrderBy(s => s.Address)) {
				w.Write(s.Address);
				w.Write(s.Type);
				w.Write(s.Flags);
				WriteString(w, s.Name);
				w.Write((ushort)0);
			}
			w.Flush();
			return ms.ToArray();
		}

		private static byte[] BuildComments(PansyData data)
		{
			using MemoryStream ms = new();
			using BinaryWriter w = new(ms);
			foreach(PansyComment c in data.Comments.OrderBy(c => c.Address)) {
				w.Write(c.Address);
				w.Write(c.Type);
				WriteString(w, c.Text);
			}
			w.Flush();
			return ms.ToArray();
		}

		private static byte[] BuildRegions(PansyData data)
		{
			using MemoryStream ms = new();
			using BinaryWriter w = new(ms);
			foreach(PansyRegion r in data.Regions) {
				w.Write(r.Start);
				w.Write(r.End);
				w.Write(r.Type);
				w.Write(r.Bank);
				w.Write((ushort)0);
				WriteString(w, r.Name);
			}
			w.Flush();
			return ms.ToArray();
		}

		private static byte[] BuildCrossRefs(PansyData data)
		{
			using MemoryStream ms = new();
			using BinaryWriter w = new(ms);
			foreach(var x in data.CrossRefs.Distinct().OrderBy(x => x.From).ThenBy(x => x.To).ThenBy(x => x.Type)) {
				w.Write(x.From);
				w.Write(x.To);
				w.Write(x.Type);
			}
			w.Flush();
			return ms.ToArray();
		}

		private static byte[] BuildSourceMap(PansyData data)
		{
			if(data.SourceFiles.Count > ushort.MaxValue) {
				throw new InvalidDataException("Too many Pansy source files.");
			}
			using MemoryStream ms = new();
			using BinaryWriter w = new(ms);
			w.Write((ushort)data.SourceFiles.Count);
			foreach(string file in data.SourceFiles) {
				WriteString(w, file);
			}
			foreach(PansySourceLocation source in data.SourceMap.OrderBy(s => s.Address).ThenBy(s => s.FileIndex).ThenBy(s => s.Line)) {
				if(source.FileIndex >= data.SourceFiles.Count || source.Line == 0 || source.Column == 0 || source.Address >= data.RomSize) {
					throw new InvalidDataException("Invalid Pansy source map entry.");
				}
				w.Write(source.Address);
				w.Write(source.FileIndex);
				w.Write(source.Line);
				w.Write(source.Column);
			}
			return ms.ToArray();
		}

		private static byte[] BuildCpuStates(PansyData data)
		{
			using MemoryStream ms = new();
			using BinaryWriter w = new(ms);
			foreach(PansyCpuState state in data.CpuStates.OrderBy(s => s.Address)) {
				w.Write(state.Address);
				w.Write(state.Flags);
				w.Write(state.DataBank);
				w.Write(state.DirectPage);
				w.Write(state.Mode);
			}
			w.Flush();
			return ms.ToArray();
		}

		private static byte[] BuildMetadata(PansyData data)
		{
			using MemoryStream ms = new();
			using BinaryWriter w = new(ms);
			WriteString(w, data.Name);
			WriteString(w, "Nexen");
			WriteString(w, data.Version);
			long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
			w.Write(now);
			w.Write(now);
			w.Flush();
			return ms.ToArray();
		}
	}
}
