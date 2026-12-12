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
	public class GbDebuggerConfig : ViewModelBase
	{
		[Reactive] public bool GbBreakOnInvalidOamAccess { get; set; } = false;
		[Reactive] public bool GbBreakOnInvalidVramAccess { get; set; } = false;
		[Reactive] public bool GbBreakOnDisableLcdOutsideVblank { get; set; } = false;
		[Reactive] public bool GbBreakOnInvalidOpCode { get; set; } = false;
		[Reactive] public bool GbBreakOnNopLoad { get; set; } = false;
		[Reactive] public bool GbBreakOnOamCorruption { get; set; } = false;
	}
}
