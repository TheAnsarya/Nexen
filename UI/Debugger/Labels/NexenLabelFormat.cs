using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Nexen.Interop;
using Nexen.Utilities;

namespace Nexen.Debugger.Labels
{
	/// <summary>Reads and writes native .nexen-labels files.</summary>
	public static class NexenLabelFormat
	{
		private const ushort CurrentVersion = 0x0200;
		private const byte CompressedFlag = 0x01;
		private const int HeaderSize = 32;
		private const int FooterSize = 8;
		private static readonly byte[] Magic = Encoding.ASCII.GetBytes("NXLABEL\0");
		private static readonly byte[] EndMarker = Encoding.ASCII.GetBytes("NXLE");
		private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

		public static List<CodeLabel> Read(string path)
		{
			byte[] file = File.ReadAllBytes(path);
			if(file.Length < HeaderSize + 4 + FooterSize) {
				throw new InvalidDataException("Label file is too short.");
			}

			int footerOffset = file.Length - FooterSize;
			using var fileStream = new MemoryStream(file, false);
			using var reader = new BinaryReader(fileStream, Utf8, true);
			fileStream.Position = footerOffset;
			uint storedCrc = reader.ReadUInt32();
			if(!reader.ReadBytes(4).AsSpan().SequenceEqual(EndMarker) ||
				storedCrc != ComputeCrc32(file.AsSpan(0, footerOffset))) {
				throw new InvalidDataException("Invalid label file footer or CRC32.");
			}

			fileStream.Position = 0;
			if(!reader.ReadBytes(8).AsSpan().SequenceEqual(Magic)) {
				throw new InvalidDataException("Invalid label file magic.");
			}
			ushort version = reader.ReadUInt16();
			if(version == 0x0100) {
				throw new InvalidDataException("Older version 1 label files cannot be imported safely because their memory type numbering varied between branches. Import an .mlb file instead.");
			}
			if(version != CurrentVersion) {
				throw new InvalidDataException($"Unsupported label file version 0x{version:X4}.");
			}
			_ = reader.ReadByte(); // platform
			byte flags = reader.ReadByte();
			if((flags & ~CompressedFlag) != 0) {
				throw new InvalidDataException("Unsupported label file flags.");
			}
			_ = reader.ReadUInt32(); // ROM CRC32
			uint labelCount = reader.ReadUInt32();
			uint dataOffset = reader.ReadUInt32();
			uint uncompressedSize = reader.ReadUInt32();
			_ = reader.ReadUInt32(); // reserved
			if(dataOffset < HeaderSize + 4 || dataOffset > footerOffset || uncompressedSize > int.MaxValue) {
				throw new InvalidDataException("Invalid label data offset or size.");
			}
			if(labelCount > uncompressedSize / 17) {
				throw new InvalidDataException("Label count exceeds data size.");
			}

			// Limit metadata reads to the declared data offset.
			using(var metadataStream = new MemoryStream(file, HeaderSize, (int)dataOffset - HeaderSize, false)) {
				using var metadataReader = new BinaryReader(metadataStream, Utf8);
				ReadString(metadataReader);
				ReadString(metadataReader);
			}

			int storedSize = footerOffset - (int)dataOffset;
			byte[] labelData;
			if((flags & CompressedFlag) != 0) {
				labelData = Decompress(file, (int)dataOffset, storedSize, (int)uncompressedSize);
			} else {
				if(storedSize != uncompressedSize) {
					throw new InvalidDataException("Incorrect label data size.");
				}
				labelData = new byte[storedSize];
				Buffer.BlockCopy(file, (int)dataOffset, labelData, 0, storedSize);
			}

			using var dataStream = new MemoryStream(labelData, false);
			using var dataReader = new BinaryReader(dataStream, Utf8);
			var labels = new List<CodeLabel>();
			try {
				for(uint i = 0; i < labelCount; i++) {
					uint address = dataReader.ReadUInt32();
					uint length = dataReader.ReadUInt32();
					string memoryName = ReadString(dataReader);
					if(!Enum.TryParse(memoryName, out MemoryType memoryType) || !Enum.IsDefined(memoryType) || memoryType.ToString() != memoryName) {
						throw new InvalidDataException($"Unsupported label memory type: {memoryName}");
					}
					var label = new CodeLabel {
						Address = address,
						Length = length,
						MemoryType = memoryType,
						Flags = (CodeLabelFlags)dataReader.ReadUInt16(),
						Label = ReadString(dataReader),
						Comment = ReadString(dataReader)
					};
					byte hasColor = dataReader.ReadByte();
					if(hasColor > 1) {
						throw new InvalidDataException("Invalid label color marker.");
					}
					if(hasColor == 1) {
						label.Color = dataReader.ReadUInt32();
					}
					if(label.Length == 0 || (ulong)label.Address + label.Length > uint.MaxValue ||
						!Enum.IsDefined(label.MemoryType) ||
						(label.Label.Length > 0 && !LabelManager.LabelRegex.IsMatch(label.Label))) {
						throw new InvalidDataException("Invalid label address, length, memory type, or name.");
					}
					labels.Add(label);
				}
			} catch(EndOfStreamException ex) {
				throw new InvalidDataException("Truncated label data.", ex);
			}
			if(dataStream.Position != dataStream.Length) {
				throw new InvalidDataException("Unexpected trailing label data.");
			}
			return labels;
		}

		public static void Write(string path, IReadOnlyList<CodeLabel> labels, RomInfo romInfo)
		{
			ArgumentNullException.ThrowIfNull(labels);
			ArgumentNullException.ThrowIfNull(romInfo);
			using var dataStream = new MemoryStream();
			using(var dataWriter = new BinaryWriter(dataStream, Utf8, true)) {
				foreach(CodeLabel label in labels) {
					ArgumentNullException.ThrowIfNull(label);
					dataWriter.Write(label.Address);
					dataWriter.Write(label.Length);
					if(!Enum.IsDefined(label.MemoryType)) {
						throw new ArgumentException("Cannot export an unknown label memory type.");
					}
					WriteString(dataWriter, label.MemoryType.ToString());
					dataWriter.Write(checked((ushort)label.Flags));
					WriteString(dataWriter, label.Label);
					WriteString(dataWriter, label.Comment);
					dataWriter.Write(label.Color.HasValue ? (byte)1 : (byte)0);
					if(label.Color.HasValue) {
						dataWriter.Write(label.Color.Value);
					}
				}
			}

			using var content = new MemoryStream();
			using(var writer = new BinaryWriter(content, Utf8, true)) {
				byte[] romName = EncodeString(romInfo.GetRomName());
				byte[] romFilename = EncodeString(Path.GetFileName(romInfo.RomPath));
				writer.Write(Magic);
				writer.Write(CurrentVersion);
				writer.Write(checked((byte)romInfo.ConsoleType));
				writer.Write((byte)0);
				writer.Write(0u); // ROM CRC is unknown without a matching loaded ROM.
				writer.Write(checked((uint)labels.Count));
				writer.Write(checked((uint)(HeaderSize + 4 + romName.Length + romFilename.Length)));
				writer.Write(checked((uint)dataStream.Length));
				writer.Write(0u);
				WriteBytes(writer, romName);
				WriteBytes(writer, romFilename);
				dataStream.Position = 0;
				dataStream.CopyTo(content);
			}

			byte[] bytes = content.ToArray();
			string? directory = Path.GetDirectoryName(path);
			if(!string.IsNullOrEmpty(directory)) {
				Directory.CreateDirectory(directory);
			}
			using var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
			using var footerWriter = new BinaryWriter(output, Utf8);
			footerWriter.Write(bytes);
			footerWriter.Write(ComputeCrc32(bytes));
			footerWriter.Write(EndMarker);
		}

		private static byte[] Decompress(byte[] file, int offset, int size, int expectedSize)
		{
			if(size < 20 || file[offset] != 0x1f || file[offset + 1] != 0x8b) {
				throw new InvalidDataException("Invalid gzip label data.");
			}
			using var input = new MemoryStream(file, offset, size, false);
			using var gzip = new GZipStream(input, CompressionMode.Decompress);
			using var output = new MemoryStream();
			byte[] buffer = new byte[8192];
			int count;
			while((count = gzip.Read(buffer, 0, buffer.Length)) != 0) {
				if(output.Length + count > expectedSize) {
					throw new InvalidDataException("Decompressed label data exceeds declared size.");
				}
				output.Write(buffer, 0, count);
			}
			if(output.Length != expectedSize) {
				throw new InvalidDataException("Truncated compressed label data.");
			}
			byte[] result = output.ToArray();
			using var trailer = new BinaryReader(new MemoryStream(file, offset + size - 8, 8, false));
			if(trailer.ReadUInt32() != ComputeCrc32(result) || trailer.ReadUInt32() != (uint)result.Length) {
				throw new InvalidDataException("Invalid gzip label data trailer.");
			}
			return result;
		}

		private static string ReadString(BinaryReader reader)
		{
			try {
				int length = reader.ReadUInt16();
				byte[] bytes = reader.ReadBytes(length);
				if(bytes.Length != length) {
					throw new InvalidDataException("Truncated label string.");
				}
				return Utf8.GetString(bytes);
			} catch(EndOfStreamException ex) {
				throw new InvalidDataException("Truncated label string.", ex);
			} catch(DecoderFallbackException ex) {
				throw new InvalidDataException("Invalid UTF-8 in label file.", ex);
			}
		}

		private static byte[] EncodeString(string value)
		{
			byte[] bytes = Utf8.GetBytes(value);
			if(bytes.Length > ushort.MaxValue) {
				throw new ArgumentException("Label file strings cannot exceed 65535 UTF-8 bytes.");
			}
			return bytes;
		}

		private static void WriteString(BinaryWriter writer, string value)
		{
			WriteBytes(writer, EncodeString(value));
		}

		private static void WriteBytes(BinaryWriter writer, byte[] bytes)
		{
			writer.Write((ushort)bytes.Length);
			writer.Write(bytes);
		}

		private static uint ComputeCrc32(ReadOnlySpan<byte> bytes)
		{
			uint crc = uint.MaxValue;
			foreach(byte value in bytes) {
				crc ^= value;
				for(int bit = 0; bit < 8; bit++) {
					crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xEDB88320u : 0u);
				}
			}
			return ~crc;
		}
	}
}
