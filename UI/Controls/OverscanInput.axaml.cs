using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using Nexen.Config;
using Nexen.Localization;
using Avalonia.Interactivity;
using Avalonia.Data;

namespace Nexen.Controls
{
	public class OverscanInput : UserControl
	{
		public static readonly StyledProperty<OverscanConfig> OverscanProperty = AvaloniaProperty.Register<OverscanInput, OverscanConfig>(nameof(Overscan), new OverscanConfig(), defaultBindingMode: BindingMode.TwoWay);

		public OverscanConfig Overscan
		{
			get { return GetValue(OverscanProperty); }
			set { SetValue(OverscanProperty, value); }
		}

		public OverscanInput()
		{
			InitializeComponent();
		}

		private void InitializeComponent()
		{
			AvaloniaXamlLoader.Load(this);
		}
	}
}
