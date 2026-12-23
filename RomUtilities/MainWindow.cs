using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace RomUtilities;

public sealed class MainWindow : Window
{
	private const int MaxDisplayedMatches = 10000;
	private readonly TextBox _firstFile = new() { Watermark = "Select the first binary file" };
	private readonly TextBox _secondFile = new() { Watermark = "Select the second binary file" };
	private readonly TextBox _firstValue = new() { Text = "29", Width = 90 };
	private readonly TextBox _secondValue = new() { Text = "28", Width = 90 };
	private readonly TextBlock _status = new() { Text = "Choose two files and compare values at the same offsets.", TextWrapping = TextWrapping.Wrap };
	private readonly ListBox _results = new() { FontFamily = FontFamily.Parse("Consolas, Menlo, monospace") };
	private readonly Button _compare = new() { Content = "Compare", HorizontalAlignment = HorizontalAlignment.Left };

	public MainWindow()
	{
		Title = "Nexen ROM Utilities - Binary Compare";
		Width = 850;
		Height = 620;
		MinWidth = 560;
		MinHeight = 400;

		var firstBrowse = new Button { Content = "Browse..." };
		var secondBrowse = new Button { Content = "Browse..." };
		firstBrowse.Click += async (_, _) => await Browse(_firstFile);
		secondBrowse.Click += async (_, _) => await Browse(_secondFile);
		_compare.Click += async (_, _) => await Compare();

		var grid = new Grid {
			Margin = new Thickness(16),
			RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto,Auto,*"),
			ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
			RowSpacing = 10,
			ColumnSpacing = 10
		};
		Add(grid, new TextBlock { Text = "First file", VerticalAlignment = VerticalAlignment.Center }, 0, 0);
		Add(grid, _firstFile, 0, 1);
		Add(grid, firstBrowse, 0, 2);
		Add(grid, new TextBlock { Text = "Second file", VerticalAlignment = VerticalAlignment.Center }, 1, 0);
		Add(grid, _secondFile, 1, 1);
		Add(grid, secondBrowse, 1, 2);
		var values = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = {
			new TextBlock { Text = "First hex byte", VerticalAlignment = VerticalAlignment.Center }, _firstValue,
			new TextBlock { Text = "Second hex byte", VerticalAlignment = VerticalAlignment.Center }, _secondValue
		} };
		Add(grid, values, 2, 0, 3);
		Add(grid, _compare, 3, 0, 3);
		Add(grid, _status, 4, 0, 3);
		Add(grid, new TextBlock { Text = "Offset (hex)              First    Second" }, 5, 0, 3);
		Add(grid, _results, 6, 0, 3);
		Content = grid;
	}

	private static void Add(Grid grid, Control control, int row, int column, int columnSpan = 1)
	{
		Grid.SetRow(control, row);
		Grid.SetColumn(control, column);
		Grid.SetColumnSpan(control, columnSpan);
		grid.Children.Add(control);
	}

	private async Task Browse(TextBox target)
	{
		var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions {
			Title = "Select a binary file",
			AllowMultiple = false
		});
		if(files.Count > 0) {
			string? path = files[0].TryGetLocalPath();
			if(path == null) {
				_status.Text = "Please select a local file.";
			} else {
				target.Text = path;
			}
		}
	}

	private async Task Compare()
	{
		if(string.IsNullOrWhiteSpace(_firstFile.Text) || string.IsNullOrWhiteSpace(_secondFile.Text)) {
			_status.Text = "Select both files.";
			return;
		}
		if(!BinaryComparer.TryParseByte(_firstValue.Text, out byte firstValue) || !BinaryComparer.TryParseByte(_secondValue.Text, out byte secondValue)) {
			_status.Text = "Enter hexadecimal bytes from 00 to FF (for example 29, $29, or 0x29).";
			return;
		}
		string firstPath = _firstFile.Text;
		string secondPath = _secondFile.Text;
		_compare.IsEnabled = false;
		_results.ItemsSource = null;
		_status.Text = "Comparing...";
		try {
			var output = await Task.Run(() => {
				using FileStream first = File.OpenRead(firstPath);
				using FileStream second = File.OpenRead(secondPath);
				var rows = new List<string>();
				ComparisonResult result = BinaryComparer.Compare(first, second, firstValue, secondValue, offset => {
					if(rows.Count < MaxDisplayedMatches) {
						rows.Add($"0x{offset:X8}          {firstValue:X2}       {secondValue:X2}");
					}
				});
				return (result, rows);
			});
			_results.ItemsSource = output.rows;
			_status.Text = $"{output.result.Matches:N0} matches in {output.result.ComparedBytes:N0} compared bytes."
				+ (output.result.Matches > MaxDisplayedMatches ? $" Showing first {MaxDisplayedMatches:N0}; use the command line for all matches." : "")
				+ (output.result.DifferentLengths ? " Files have different lengths; unmatched trailing bytes were not compared." : "");
		} catch(IOException ex) {
			_status.Text = $"Comparison failed: {ex.Message}";
		} catch(UnauthorizedAccessException ex) {
			_status.Text = $"Comparison failed: {ex.Message}";
		} catch(ArgumentException ex) {
			_status.Text = $"Comparison failed: {ex.Message}";
		} finally {
			_compare.IsEnabled = true;
		}
	}
}
