using ReactiveUI.Fody.Helpers;
using System;

namespace Nexen.Config
{
	public class HistoryViewerConfig : BaseWindowConfig<HistoryViewerConfig>
	{
		[Reactive] public int Volume { get; set; } = 100;
	}
}
