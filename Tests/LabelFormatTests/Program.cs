using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using Avalonia;
using Avalonia.Media;
using Nexen.Config;
using Nexen.Debugger;
using Nexen.Debugger.Labels;
using Nexen.Debugger.ViewModels;
using Nexen.Interop;
using Nexen.Utilities;

static void Require(bool condition, string message)
{
	if(!condition) {
		throw new Exception(message);
	}
}

static uint Crc32(byte[] data)
{
	uint crc = uint.MaxValue;
	foreach(byte b in data) {
		crc ^= b;
		for(int i = 0; i < 8; i++) {
			crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xEDB88320u : 0u);
		}
	}
	return ~crc;
}

static void WriteString(BinaryWriter writer, string value)
{
	byte[] bytes = Encoding.UTF8.GetBytes(value);
	writer.Write((ushort)bytes.Length);
	writer.Write(bytes);
}

static void WriteFixture(string path, bool compressed, bool legacy)
{
	using var records = new MemoryStream();
	using(var writer = new BinaryWriter(records, Encoding.UTF8, true)) {
		writer.Write(0x20u);
		writer.Write(2u);
		if(legacy) {
			writer.Write((ushort)MemoryType.NesInternalRam);
		} else {
			WriteString(writer, nameof(MemoryType.NesInternalRam));
		}
		writer.Write((ushort)CodeLabelFlags.AutoJumpLabel);
		WriteString(writer, "Legacy");
		WriteString(writer, "old\ncomment");
		if(!legacy) {
			writer.Write((byte)0);
		}
	}
	byte[] data = records.ToArray();
	using var payload = new MemoryStream();
	if(compressed) {
		using(var gzip = new GZipStream(payload, CompressionLevel.Optimal, true)) {
			gzip.Write(data);
		}
	} else {
		payload.Write(data);
	}
	using var content = new MemoryStream();
	using(var writer = new BinaryWriter(content, Encoding.UTF8, true)) {
		writer.Write(Encoding.ASCII.GetBytes("NXLABEL\0"));
		writer.Write(legacy ? (ushort)0x0100 : (ushort)0x0200);
		writer.Write((byte)0);
		writer.Write(compressed ? (byte)1 : (byte)0);
		writer.Write(0u);
		writer.Write(1u);
		writer.Write(36u);
		writer.Write((uint)data.Length);
		writer.Write(0u);
		WriteString(writer, "");
		WriteString(writer, "");
		writer.Write(payload.ToArray());
	}
	using var output = new BinaryWriter(File.Create(path));
	byte[] contentBytes = content.ToArray();
	output.Write(contentBytes);
	output.Write(Crc32(contentBytes));
	output.Write(Encoding.ASCII.GetBytes("NXLE"));
}

string root = Path.Combine(Path.GetTempPath(), "nexen-label-test-" + Guid.NewGuid());
Directory.CreateDirectory(root);
typeof(ConfigManager).GetField("_homeFolder", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, root);
try {
	var labels = new[] {
		new CodeLabel { Address = 0x12, Length = 3, MemoryType = MemoryType.NesInternalRam, Label = "First", Comment = "one\né", Flags = CodeLabelFlags.AutoJumpLabel, Color = 0xFF0070C0 },
		new CodeLabel { Address = 0x15, Length = 1, MemoryType = MemoryType.NesInternalRam, Label = "Second", Color = null },
		new CodeLabel { Address = 0x16, Length = 1, MemoryType = MemoryType.NesInternalRam, Label = "Third", Color = 0 }
	};
	string path = Path.Combine(root, "roundtrip.nexen-labels");
	NexenLabelFormat.Write(path, labels, new RomInfo { RomPath = "test.nes" });
	var actual = NexenLabelFormat.Read(path);
	Require(actual.Count == labels.Length, "Round-trip label count");
	for(int i = 0; i < labels.Length; i++) {
		Require(actual[i].Address == labels[i].Address && actual[i].Length == labels[i].Length &&
			actual[i].MemoryType == labels[i].MemoryType && actual[i].Flags == labels[i].Flags &&
			actual[i].Label == labels[i].Label && actual[i].Comment == labels[i].Comment &&
			actual[i].Color == labels[i].Color, "Round-trip label fields");
	}
	Require(JsonHelper.Clone(labels[0]).Color == labels[0].Color, "Workspace clone preserves color");
	var editable = new LabelEditViewModel.ReactiveCodeLabel(labels[0]);
	editable.HighlightColor = 0xFF00B050;
	editable.Commit();
	Require(labels[0].Color == 0xFF00B050, "Editing a color persists");
	editable.UseCustomColor = false;
	editable.Commit();
	Require(labels[0].Color == null, "Default label color can be restored");
	foreach(bool compressed in new[] { false, true }) {
		string legacyPath = Path.Combine(root, compressed ? "legacy-gzip.nexen-labels" : "legacy.nexen-labels");
		WriteFixture(legacyPath, compressed, true);
		try {
			NexenLabelFormat.Read(legacyPath);
			throw new Exception("Ambiguous v1 file was accepted");
		} catch(InvalidDataException ex) {
			Require(ex.Message.Contains("memory type numbering"), "V1 rejection explains ambiguity");
		}
	}
	string compressedPath = Path.Combine(root, "compressed.nexen-labels");
	WriteFixture(compressedPath, true, false);
	CodeLabel compressedLabel = NexenLabelFormat.Read(compressedPath).Single();
	Require(compressedLabel.Label == "Legacy" && compressedLabel.Length == 2 && compressedLabel.Comment == "old\ncomment" &&
		compressedLabel.Flags == CodeLabelFlags.AutoJumpLabel && compressedLabel.Color == null, "Compressed v2 import");
	byte[] corrupt = File.ReadAllBytes(path);
	corrupt[15] ^= 1;
	File.WriteAllBytes(path, corrupt);
	try {
		NexenLabelFormat.Read(path);
		throw new Exception("Corrupted file was accepted");
	} catch(InvalidDataException) {
	}

	if(args.Length != 1) {
		throw new ArgumentException("Pass the absolute path to the Debug NexenCore.dll");
	}
	NativeLibrary.SetDllImportResolver(typeof(EmuApi).Assembly, (name, _, _) =>
		name == EmuApi.DllName ? NativeLibrary.Load(Path.GetFullPath(args[0])) : IntPtr.Zero);
	string rom = Path.Combine(root, "test.nes");
	byte[] romData = new byte[16 + 16384];
	romData[0] = (byte)'N'; romData[1] = (byte)'E'; romData[2] = (byte)'S'; romData[3] = 0x1a;
	romData[4] = 1;
	Array.Fill(romData, (byte)0xEA, 16, 16384);
	romData[16] = 0x4C; romData[17] = 0; romData[18] = 0x80;
	for(int i = romData.Length - 6; i < romData.Length; i += 2) {
		romData[i] = 0; romData[i + 1] = 0x80;
	}
	File.WriteAllBytes(rom, romData);
	EmuApi.InitializeEmu(root, IntPtr.Zero, IntPtr.Zero, true, true, true, true);
	EmuApi.InitDll();
	try {
		Require(EmuApi.LoadRom(rom), "Load test ROM");
		Thread.Sleep(200);
		EmuApi.Pause();
		DebugApi.InitializeDebugger();
		var first = new CodeLabel { Address = 0, Length = 3, MemoryType = MemoryType.NesInternalRam, Label = "First", Color = 0xFFFF0000 };
		var second = new CodeLabel { Address = 3, Length = 2, MemoryType = MemoryType.NesInternalRam, Label = "Second", Color = first.Color };
		var third = new CodeLabel { Address = 5, Length = 1, MemoryType = MemoryType.NesInternalRam, Label = "Third", Color = 0xFF123456 };
		var uncolored = new CodeLabel { Address = 6, Length = 1, MemoryType = MemoryType.NesInternalRam, Label = "Uncolored" };
		var darkRow = new LabelViewModel(third, CpuType.Nes);
		var lightRow = new LabelViewModel(new CodeLabel { MemoryType = MemoryType.NesMemory, Color = 0xFFFFFF00 }, CpuType.Nes);
		var plainRow = new LabelViewModel(uncolored, CpuType.Nes);
		Require(((ISolidColorBrush)darkRow.RowBackground).Color == Color.FromUInt32(third.Color!.Value) &&
			((ISolidColorBrush)darkRow.RowBrush).Color == Colors.White, "Dark label background has readable text");
		Require(((ISolidColorBrush)lightRow.RowBackground).Color == Colors.Yellow &&
			((ISolidColorBrush)lightRow.RowBrush).Color == Colors.Black, "Light label background has readable text");
		Require(plainRow.RowBackground == AvaloniaProperty.UnsetValue, "Uncolored labels use the normal background");
		LabelManager.SetLabel(first, false);
		LabelManager.SetLabel(second, false);
		LabelManager.SetLabel(third, false);
		LabelManager.SetLabel(uncolored, false);
		ConfigManager.Config.Debug.HexEditor.RecentLabelColors = Enumerable.Range(0, 20).Select(i => 0xFF000000u + (uint)i).ToList();
		using(var editor = new LabelEditViewModel(CpuType.Nes, first.Clone(), first)) {
			Require(editor.UsedColors.Select(swatch => swatch.Color).SequenceEqual(new[] { third.Color!.Value, first.Color!.Value }),
				"Label colors include each custom color once and exclude uncolored labels");
			Require(editor.RecentColors.Count == 16, "Recent swatches are bounded");
			editor.Label.HighlightColor = 0xFF000005;
			editor.Label.UseCustomColor = true;
			Require(editor.RecentColors[0].Color == 0xFF000005 &&
				ConfigManager.Config.Debug.HexEditor.RecentLabelColors[0] == 0xFF000000,
				"Color choices update the open editor without saving before confirmation");
			editor.Commit();
		}
		var recents = ConfigManager.Config.Debug.HexEditor.RecentLabelColors;
		Require(recents.Count == 16 && recents[0] == 0xFF000005 && recents.Distinct().Count() == 16 &&
			recents[1] == 0xFF000000 && recents[15] == 0xFF00000F, "Committed color is moved to the front of recent colors");
		using(var settings = JsonDocument.Parse(File.ReadAllText(ConfigManager.ConfigFile))) {
			var saved = settings.RootElement.GetProperty("Debug").GetProperty("HexEditor").GetProperty("RecentLabelColors");
			Require(saved.GetArrayLength() == 16 && saved[0].GetUInt32() == 0xFF000005, "Recent colors persist in settings");
		}
		using(var editor = new LabelEditViewModel(CpuType.Nes, first.Clone(), first)) {
			Require(editor.RecentColors[0].Color == 0xFF000005, "Reopened editor shows the most recent color");
			editor.Label.HighlightColor = 0xFFFFFFFF;
		}
		Require(recents[0] == 0xFF000005, "Canceling an edit does not add a recent color");
		using(var editor = new LabelEditViewModel(CpuType.Nes, first.Clone(), first)) {
			editor.Label.HighlightColor = 0xFFFFFFFF;
			editor.Label.UseCustomColor = false;
			editor.Commit();
		}
		Require(recents[0] == 0xFF000005, "Saving without a custom color does not add a recent color");
		try {
			NexenLabelFile.Import(Path.Combine(root, "legacy.nexen-labels"), false, LabelManager.ResetLabels);
			throw new Exception("Ambiguous v1 import was accepted");
		} catch(InvalidDataException) {
			Require(LabelManager.GetLabel(0, MemoryType.NesInternalRam) == first, "Rejected v1 import preserves existing labels");
		}
		ConfigManager.Config.Debug.Integration.ImportWorkRamLabels = true;
		string invalidPath = Path.Combine(root, "out-of-range.nexen-labels");
		NexenLabelFormat.Write(invalidPath, new[] {
			new CodeLabel { Address = (uint)DebugApi.GetMemorySize(MemoryType.NesInternalRam), Length = 1, MemoryType = MemoryType.NesInternalRam, Label = "OutOfRange" }
		}, new RomInfo { RomPath = "test.nes" });
		try {
			NexenLabelFile.Import(invalidPath, false, LabelManager.ResetLabels);
			throw new Exception("Out-of-range label was accepted");
		} catch(InvalidDataException) {
			Require(LabelManager.GetLabel(0, MemoryType.NesInternalRam) == first, "Invalid range preserves existing labels");
		}
		var cfg = new HexEditorConfig();
		cfg.LabelHighlight.Highlight = true;
		var provider = new HexEditorDataProvider(MemoryType.NesInternalRam, cfg, null);
		provider.Prepare(0, 7);
		Require(provider.GetByte(0).BackColor == Color.FromUInt32(first.Color!.Value), "Custom label color");
		Require(!provider.GetByte(1).SeparateLabelBefore && !provider.GetByte(2).SeparateLabelBefore, "No gap inside label");
		Require(provider.GetByte(3).SeparateLabelBefore && !provider.GetByte(4).SeparateLabelBefore, "Gap between adjacent same-color labels");
		string mlbPath = Path.Combine(root, "legacy.mlb");
		File.WriteAllText(mlbPath, "NesInternalRam:0010-0011:LegacyLabel:old comment");
		NexenLabelFile.Import(mlbPath, false, LabelManager.ResetLabels);
		CodeLabel? imported = LabelManager.GetLabel(0x10, MemoryType.NesInternalRam);
		Require(imported?.Label == "LegacyLabel" && imported.Length == 2 && imported.Comment == "old comment", "Legacy .mlb import");
		Console.WriteLine("PASS: label colors and history, label format, legacy import, and memory-label boundaries");
	} finally {
		DebugApi.ReleaseDebugger();
		EmuApi.Release();
	}
} finally {
	Directory.Delete(root, true);
}
