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
	public class PceDebuggerConfig : ViewModelBase
	{
		[Reactive] public bool BreakOnBrk { get; set; } = false;
		[Reactive] public bool BreakOnUnofficialOpCode { get; set; } = false;
		[Reactive] public bool BreakOnInvalidVramAddress { get; set; } = false;		
	}
}
