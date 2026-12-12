using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Nexen.Utilities;
using Nexen.Config;
using Nexen.Controls;
using Avalonia.Themes.Fluent;
using Avalonia.Styling;
using System.Collections.Generic;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Interactivity;
using Nexen.Windows;
using Nexen.Interop;
using Avalonia.VisualTree;

namespace Nexen.Views
{
	public class PreferencesConfigView : UserControl
	{
		public PreferencesConfigView()
		{
			InitializeComponent();
		}

		private void InitializeComponent()
		{
			AvaloniaXamlLoader.Load(this);
		}
		
		private void btnResetLagCounter_OnClick(object sender, RoutedEventArgs e)
		{
			InputApi.ResetLagCounter();
		}

		private void btnChangeStorageFolder_OnClick(object sender, RoutedEventArgs e)
		{
			ShowSelectFolderWindow();
		}

		private async void ShowSelectFolderWindow()
		{
			SelectStorageFolderWindow wnd = new();
			if(await wnd.ShowCenteredDialog<bool>(this.GetVisualRoot() as Visual)) {
				(this.GetVisualRoot() as Window)?.Close();
				ApplicationHelper.GetMainWindow()?.Close();
				ConfigManager.RestartNexen();
			}
		}
	}
}
