using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Nexen.Utilities;
using Nexen.Config;

namespace Nexen.Views
{
	public class EmulationConfigView : UserControl
	{
		public EmulationConfigView()
		{
			InitializeComponent();
		}

		private void InitializeComponent()
		{
			AvaloniaXamlLoader.Load(this);
		}
	}
}
