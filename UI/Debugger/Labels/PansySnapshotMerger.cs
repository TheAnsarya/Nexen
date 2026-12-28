using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Nexen.Debugger.Labels
{
	//Reject sections and fields we cannot round-trip rather than discard external metadata.
	internal static class PansySnapshotMerger
	{
		private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
		private const int MaxSectionSize = 256 * 1024 * 1024;

		public static void Merge(byte[] file, PansyData current)
		{
			using MemoryStream stream = new(file, false);
			using BinaryReader reader = new(stream);
			if(!reader.ReadBytes(8).SequenceEqual("PANSY\0\0\0"u8.ToArray()) || reader.ReadUInt16() != 0x0100) {
				throw new InvalidDataException("Unsupported Pansy file header.");
			}
			ushort flags = reader.ReadUInt16();
			byte platform = reader.ReadByte();
			if((flags & ~0x1F) != 0 || reader.ReadByte() != 0 || reader.ReadUInt16() != 0) {
				throw new InvalidDataException("Unsupported Pansy header flags or reserved fields.");
			}
			uint size = reader.ReadUInt32();
			uint crc = reader.ReadUInt32();
			uint count = reader.ReadUInt32();
			if(reader.ReadUInt32() != 0 || platform != current.Platform || size != current.RomSize || crc != current.RomCrc32) {
				throw new InvalidDataException("The existing Pansy file does not match this ROM or has an unsupported header.");
			}
			if(count > (stream.Length - 32) / 16) {
				throw new InvalidDataException("Invalid Pansy section directory.");
			}
			List<(uint Type, uint Offset, uint Stored, uint Size)> sections = new();
			HashSet<uint> seen = new();
			for(uint i = 0; i < count; i++) {
				uint type = reader.ReadUInt32();
				uint offset = reader.ReadUInt32();
				uint stored = reader.ReadUInt32();
				uint rawSize = reader.ReadUInt32();
				if(!seen.Add(type) || type is not (1 or 2 or 3 or 4 or 6 or 7 or 8 or 9) ||
					rawSize > MaxSectionSize || stored > rawSize || (stored != rawSize && (flags & 1) == 0)) {
					throw new InvalidDataException($"Unsupported or invalid Pansy section {type}.");
				}
				sections.Add((type, offset, stored, rawSize));
			}
			long end = 32 + (long)count * 16;
			foreach(var section in sections.OrderBy(s => s.Offset)) {
				if(section.Offset != end || section.Stored > stream.Length - end) {
					throw new InvalidDataException("Invalid or unrecognized Pansy section layout.");
				}
				end += section.Stored;
			}
			if(end != stream.Length) {
				throw new InvalidDataException("Unrecognized trailing data in Pansy file.");
			}

			PansyData previous = new() { Platform = platform, RomSize = size, RomCrc32 = crc, AdditionalFlags = (ushort)(flags & 8) };
			foreach(var section in sections) {
				stream.Position = section.Offset;
				byte[] stored = ReadExactly(reader, checked((int)section.Stored));
				byte[] bytes;
				if(section.Stored != section.Size) {
					using DeflateStream decompressor = new(new MemoryStream(stored), CompressionMode.Decompress);
					bytes = new byte[section.Size];
					decompressor.ReadExactly(bytes);
					if(decompressor.ReadByte() != -1) {
						throw new InvalidDataException("Invalid Pansy decompressed section length.");
					}
				} else {
					bytes = stored;
				}
				ParseSection(previous, section.Type, bytes);
			}
			if(!seen.Contains(1) || previous.CodeDataMap.Length != current.CodeDataMap.Length) {
				throw new InvalidDataException("The existing Pansy code/data map has an invalid size.");
			}
			for(int i = 0; i < current.CodeDataMap.Length; i++) {
				current.CodeDataMap[i] |= previous.CodeDataMap[i];
			}
			current.Symbols = previous.Symbols.Concat(current.Symbols).Distinct().ToList();
			current.Comments = previous.Comments.Concat(current.Comments).Distinct().ToList();
			current.Regions = previous.Regions.Concat(current.Regions).Distinct().ToList();
			current.CrossRefs = previous.CrossRefs.Concat(current.CrossRefs).Distinct().ToList();
			current.CpuStates = previous.CpuStates.Concat(current.CpuStates).Distinct().ToList();
			MergeSourceMap(previous, current);
			current.ExistingMetadata = previous.ExistingMetadata;
			current.AdditionalFlags = previous.AdditionalFlags;
		}

		private static void ParseSection(PansyData data, uint type, byte[] bytes)
		{
			using MemoryStream stream = new(bytes, false);
			using BinaryReader reader = new(stream);
			if(type == 1) {
				data.CodeDataMap = bytes;
				return;
			}
			if(type == 8) {
				ReadString(reader);
				ReadString(reader);
				ReadString(reader);
				reader.ReadInt64();
				reader.ReadInt64();
				if(stream.Position != stream.Length) {
					throw new InvalidDataException("Unsupported Pansy metadata.");
				}
				data.ExistingMetadata = bytes;
				return;
			}
			if(type == 7) {
				int count = reader.ReadUInt16();
				for(int i = 0; i < count; i++) {
					data.SourceFiles.Add(ReadString(reader));
				}
			}
			while(stream.Position < stream.Length) {
				switch(type) {
					case 2: {
						uint address = reader.ReadUInt32();
						byte symbolType = reader.ReadByte();
						byte symbolFlags = reader.ReadByte();
						string name = ReadString(reader);
						if(reader.ReadUInt16() != 0) {
							throw new InvalidDataException("Pansy symbols with values cannot be merged.");
						}
						data.Symbols.Add(new PansySymbol(address, symbolType, symbolFlags, name));
						break;
					}
					case 3:
						data.Comments.Add(new PansyComment(reader.ReadUInt32(), reader.ReadByte(), ReadString(reader)));
						break;
					case 4: {
						uint start = reader.ReadUInt32();
						uint end = reader.ReadUInt32();
						byte regionType = reader.ReadByte();
						byte bank = reader.ReadByte();
						if(reader.ReadUInt16() != 0) {
							throw new InvalidDataException("Pansy region flags cannot be merged.");
						}
						data.Regions.Add(new PansyRegion(start, end, regionType, bank, ReadString(reader)));
						break;
					}
					case 6:
						data.CrossRefs.Add((reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadByte()));
						break;
					case 7: {
						PansySourceLocation source = new(reader.ReadUInt32(), reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadUInt16());
						if(source.FileIndex >= data.SourceFiles.Count || source.Address >= data.RomSize || source.Line == 0 || source.Column == 0) {
							throw new InvalidDataException("Invalid Pansy source mapping.");
						}
						data.SourceMap.Add(source);
						break;
					}
					case 9:
						data.CpuStates.Add(new PansyCpuState(reader.ReadUInt32(), reader.ReadByte(), reader.ReadByte(), reader.ReadUInt16(), reader.ReadByte()));
						break;
				}
			}
			if(type == 7 && data.SourceFiles.Count > 0 && data.SourceMap.Count == 0) {
				throw new InvalidDataException("A Pansy source file table without mappings cannot be merged.");
			}
		}

		private static void MergeSourceMap(PansyData previous, PansyData current)
		{
			List<string> files = new();
			Dictionary<string, ushort> indexes = new(StringComparer.Ordinal);
			ushort[] MapFiles(List<string> sourceFiles)
			{
				ushort[] map = new ushort[sourceFiles.Count];
				for(int i = 0; i < sourceFiles.Count; i++) {
					if(!indexes.TryGetValue(sourceFiles[i], out ushort index)) {
						if(files.Count >= ushort.MaxValue) {
							throw new InvalidDataException("Too many Pansy source files.");
						}
						index = (ushort)files.Count;
						indexes.Add(sourceFiles[i], index);
						files.Add(sourceFiles[i]);
					}
					map[i] = index;
				}
				return map;
			}
			ushort[] oldMap = MapFiles(previous.SourceFiles);
			ushort[] newMap = MapFiles(current.SourceFiles);
			current.SourceMap = previous.SourceMap.Select(s => s with { FileIndex = oldMap[s.FileIndex] })
				.Concat(current.SourceMap.Select(s => s with { FileIndex = newMap[s.FileIndex] })).Distinct().ToList();
			current.SourceFiles = files;
		}

		private static string ReadString(BinaryReader reader)
		{
			return Utf8.GetString(ReadExactly(reader, reader.ReadUInt16()));
		}

		private static byte[] ReadExactly(BinaryReader reader, int count)
		{
			byte[] bytes = reader.ReadBytes(count);
			if(bytes.Length != count) {
				throw new EndOfStreamException("Truncated Pansy data.");
			}
			return bytes;
		}
	}
}
