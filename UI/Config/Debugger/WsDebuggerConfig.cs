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
	public class WsDebuggerConfig : ViewModelBase
	{
		[Reactive] public bool BreakOnUndefinedOpCode { get; set; } = false;
	}
}
