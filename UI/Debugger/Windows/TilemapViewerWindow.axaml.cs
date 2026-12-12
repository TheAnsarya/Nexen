using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using System;
using Nexen.Debugger.Controls;
using Nexen.Debugger.ViewModels;
using Nexen.Interop;
using System.ComponentModel;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nexen.Debugger.Utilities;
using Nexen.Config;

namespace Nexen.Debugger.Windows
{
	public class TilemapViewerWindow : NexenWindow, INotificationHandler
	{
		private TilemapViewerViewModel _model;
		private PictureViewer _picViewer;

		[Obsolete("For designer only")]
		public TilemapViewerWindow() : this(CpuType.Snes) { }

		public TilemapViewerWindow(CpuType cpuType)
		{
			InitializeComponent();
#if DEBUG
			this.AttachDevTools();
#endif

			ScrollPictureViewer scrollViewer = this.GetControl<ScrollPictureViewer>("picViewer");
			_picViewer = scrollViewer.InnerViewer;
			_model = new TilemapViewerViewModel(cpuType, _picViewer, scrollViewer, this);
			DataContext = _model;

			_model.Config.LoadWindowSettings(this);

			if(Design.IsDesignMode) {
				return;
			}

			MouseViewerModelEvents.InitEvents(_model, this, _picViewer);
			_picViewer.Source = _model.ViewerBitmap;
		}

		private void InitializeComponent()
		{
			AvaloniaXamlLoader.Load(this);
		}

		protected override void OnOpened(EventArgs e)
		{
			base.OnOpened(e);

			if(Design.IsDesignMode) {
				return;
			}

			_model.RefreshData();
		}

		protected override void OnClosing(WindowClosingEventArgs e)
		{
			base.OnClosing(e);
			_model.Config.SaveWindowSettings(this);
			ConfigManager.Config.Debug.TilemapViewer = _model.Config;
		}

		private void OnSettingsClick(object sender, RoutedEventArgs e)
		{
			_model.Config.ShowSettingsPanel = !_model.Config.ShowSettingsPanel;
		}

		public void ProcessNotification(NotificationEventArgs e)
		{
			ToolRefreshHelper.ProcessNotification(this, e, _model.RefreshTiming, _model, _model.RefreshData);
		}
	}
}
