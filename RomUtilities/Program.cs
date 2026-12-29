using Avalonia;

namespace RomUtilities;

public static class Program
{
	[STAThread]
	public static int Main(string[] args)
	{
		if(args.Length == 0) {
			BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
			return 0;
		}
		if(args.Length == 1 && (args[0] == "--help" || args[0] == "-h")) {
			PrintUsage(Console.Out);
			return 0;
		}
		if(args.Length is not (2 or 4)) {
			PrintUsage(Console.Error);
			return 2;
		}

		byte firstValue = 0x29, secondValue = 0x28;
		if(args.Length == 4 && (!BinaryComparer.TryParseByte(args[2], out firstValue) || !BinaryComparer.TryParseByte(args[3], out secondValue))) {
			Console.Error.WriteLine("Values must be hexadecimal bytes, such as 29, $29, or 0x29.");
			return 2;
		}

		try {
			using FileStream first = File.OpenRead(args[0]);
			using FileStream second = File.OpenRead(args[1]);
			ComparisonResult result = BinaryComparer.Compare(first, second, firstValue, secondValue,
				offset => Console.WriteLine($"0x{offset:X8}\t{firstValue:X2}\t{secondValue:X2}"));
			Console.Error.WriteLine($"{result.Matches} matches in {result.ComparedBytes} compared bytes." +
				(result.DifferentLengths ? " Files have different lengths; unmatched trailing bytes were not compared." : ""));
			return 0;
		} catch(IOException ex) {
			Console.Error.WriteLine($"Comparison failed: {ex.Message}");
			return 1;
		} catch(UnauthorizedAccessException ex) {
			Console.Error.WriteLine($"Comparison failed: {ex.Message}");
			return 1;
		} catch(ArgumentException ex) {
			Console.Error.WriteLine($"Comparison failed: {ex.Message}");
			return 1;
		}
	}

	private static void PrintUsage(TextWriter output)
	{
		output.WriteLine("Usage: RomUtilities <first-file> <second-file> [<first-hex-byte> <second-hex-byte>]");
		output.WriteLine("Without arguments, opens the GUI. Default bytes: 29 and 28.");
		output.WriteLine("Matches are printed as hexadecimal offset, first byte, second byte.");
	}

	public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();
}
