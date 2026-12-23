using System.Globalization;

namespace RomUtilities;

public readonly record struct ComparisonResult(long ComparedBytes, long Matches, bool DifferentLengths);

public static class BinaryComparer
{
	public static bool TryParseByte(string? text, out byte value)
	{
		string input = text?.Trim() ?? "";
		if(input.StartsWith('$')) {
			input = input[1..];
		} else if(input.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) {
			input = input[2..];
		}
		value = 0;
		return input.Length is >= 1 and <= 2 && byte.TryParse(input, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
	}

	public static ComparisonResult Compare(Stream first, Stream second, byte firstValue, byte secondValue, Action<long> match, CancellationToken cancellationToken = default)
	{
		byte[] firstBuffer = new byte[64 * 1024];
		byte[] secondBuffer = new byte[firstBuffer.Length];
		long offset = 0;
		long matches = 0;
		while(true) {
			cancellationToken.ThrowIfCancellationRequested();
			int firstRead = ReadBlock(first, firstBuffer, cancellationToken);
			int secondRead = ReadBlock(second, secondBuffer, cancellationToken);
			int count = Math.Min(firstRead, secondRead);
			for(int i = 0; i < count; i++) {
				if(firstBuffer[i] == firstValue && secondBuffer[i] == secondValue) {
					match(offset + i);
					matches++;
				}
			}
			offset += count;
			if(firstRead != secondRead || firstRead < firstBuffer.Length) {
				return new ComparisonResult(offset, matches, firstRead != secondRead);
			}
		}
	}

	private static int ReadBlock(Stream stream, byte[] buffer, CancellationToken cancellationToken)
	{
		int total = 0;
		while(total < buffer.Length) {
			cancellationToken.ThrowIfCancellationRequested();
			int read = stream.Read(buffer, total, buffer.Length - total);
			if(read == 0) {
				break;
			}
			total += read;
		}
		return total;
	}
}
