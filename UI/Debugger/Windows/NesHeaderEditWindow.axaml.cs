using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Nexen.Controls;
using Nexen.Debugger.ViewModels;
using Nexen.Interop;
using Nexen.Utilities;
using Nexen.ViewModels;
using ReactiveUI.Fody.Helpers;
using System;

namespace Nexen.Debugger.Windows
{
	public class NesHeaderEditWindow : NexenWindow
	{
		NesHeaderEditViewModel _model;

		public NesHeaderEditWindow()
		{
			_model = new NesHeaderEditViewModel();
			DataContext = _model;

			InitializeComponent();

#if DEBUG
			this.AttachDevTools();
#endif
		}

		private void InitializeComponent()
		{
			AvaloniaXamlLoader.Load(this);
		}

		private async void Ok_OnClick(object sender, RoutedEventArgs e)
		{
			if(await _model.Save(this)) {
				Close();
			}
		}

		private void Cancel_OnClick(object sender, RoutedEventArgs e)
		{
			Close();
		}
	}
}
