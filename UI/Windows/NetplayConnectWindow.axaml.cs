using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Nexen.Config;
using Nexen.Interop;
using Nexen.ViewModels;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nexen.Windows
{
	public class NetplayConnectWindow : NexenWindow
	{
		public NetplayConnectWindow()
		{
			InitializeComponent();
#if DEBUG
			this.AttachDevTools();
#endif
		}

		private void InitializeComponent()
		{
			AvaloniaXamlLoader.Load(this);
		}

		private void Ok_OnClick(object sender, RoutedEventArgs e)
		{
			NetplayConfig cfg = (NetplayConfig)DataContext!;
			ConfigManager.Config.Netplay = cfg.Clone();

			Close(true);

			Task.Run(() => {
				NetplayApi.Connect(cfg.Host, cfg.Port, cfg.Password, false);
			});
		}

		private void Cancel_OnClick(object sender, RoutedEventArgs e)
		{
			Close(false);
		}
	}
}