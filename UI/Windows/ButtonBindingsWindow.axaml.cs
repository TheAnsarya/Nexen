using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Nexen.Localization;
using Nexen.Utilities;
using System;

namespace Nexen.Windows
{
	public class ButtonBindingsWindow : NexenWindow
	{
		[Obsolete("For designer only")]
		public ButtonBindingsWindow() : this("")
		{
		}

		public ButtonBindingsWindow(string buttonName)
		{
			InitializeComponent();
			Title = ResourceHelper.GetMessage("ButtonBindingsTitle", buttonName);
		}

		private void InitializeComponent()
		{
			AvaloniaXamlLoader.Load(this);
		}

		protected override void OnKeyDown(KeyEventArgs e)
		{
			base.OnKeyDown(e);
			if(e.Key == Key.Escape) {
				Close();
			}
		}

		private void btnClose_OnClick(object? sender, RoutedEventArgs e)
		{
			Close();
		}
	}
}
