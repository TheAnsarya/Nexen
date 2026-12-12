using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Nexen.Windows
{
	public class SplashWindow : Window
	{
		public SplashWindow()
		{
			AvaloniaXamlLoader.Load(this);
		}

		public void SetStatus(string text)
		{
			this.FindControl<TextBlock>("StatusText")!.Text = text;
		}
	}
}
