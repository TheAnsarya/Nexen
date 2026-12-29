using RomUtilities;

static void Require(bool condition, string message)
{
	if(!condition) {
		throw new Exception(message);
	}
}

foreach(string input in new[] { "29", "$29", "0x29", "  29  " }) {
	Require(BinaryComparer.TryParseByte(input, out byte value) && value == 0x29, $"Valid input: {input}");
}
foreach(string input in new[] { "", "$", "100", "-1", "GG", "0x 29" }) {
	Require(!BinaryComparer.TryParseByte(input, out _), $"Invalid input: {input}");
}

byte[] a = new byte[65538];
byte[] b = new byte[65537];
a[0] = a[65535] = a[65536] = a[65537] = 0x29;
b[0] = b[65535] = b[65536] = 0x28;
b[1] = 0x28;
var matches = new List<long>();
using(var first = new ShortReadStream(a))
using(var second = new ShortReadStream(b)) {
	ComparisonResult result = BinaryComparer.Compare(first, second, 0x29, 0x28, matches.Add);
	Require(matches.SequenceEqual(new long[] { 0, 65535, 65536 }), "Matches at the same offsets, across buffer boundaries");
	Require(result.ComparedBytes == 65537 && result.Matches == 3 && result.DifferentLengths, "Unequal file lengths");
}

using(var first = new MemoryStream(new byte[] { 0xFF, 0x29 }))
using(var second = new MemoryStream(new byte[] { 0x11, 0x28 })) {
	matches.Clear();
	ComparisonResult result = BinaryComparer.Compare(first, second, 0xFF, 0x11, matches.Add);
	Require(matches.SequenceEqual(new long[] { 0 }) && result.Matches == 1 && !result.DifferentLengths, "Custom values and equal lengths");
}

using(var first = new MemoryStream())
using(var second = new MemoryStream()) {
	ComparisonResult result = BinaryComparer.Compare(first, second, 0x29, 0x28, _ => throw new Exception("Unexpected match"));
	Require(result.ComparedBytes == 0 && result.Matches == 0 && !result.DifferentLengths, "Empty files");
}

Console.WriteLine("ROM utilities tests passed.");

sealed class ShortReadStream(byte[] data) : MemoryStream(data)
{
	public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, 7));
}
