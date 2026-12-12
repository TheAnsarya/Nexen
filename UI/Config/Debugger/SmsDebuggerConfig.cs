using Avalonia;
using Avalonia.Media;
using Nexen.Debugger;
using Nexen.Interop;
using ReactiveUI.Fody.Helpers;
using System.Reactive.Linq;
using System.Reactive;
using Nexen.ViewModels;

namespace Nexen.Config
{
	public class SmsDebuggerConfig : ViewModelBase
	{
		[Reactive] public bool BreakOnNopLoad { get; set; } = false;
	}
}
