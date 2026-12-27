using Avalonia.Controls;
using Nexen.Config;
using Nexen.Debugger.Labels;
using Nexen.Interop;
using Nexen.Localization;
using Nexen.ViewModels;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive.Linq;

namespace Nexen.Debugger.ViewModels
{
	public class LabelEditViewModel : DisposableViewModel
	{
		private const int MaxRecentColors = 16;
		private static readonly UInt32[][] ThemePalette = {
			new UInt32[] { 0xFF808080, 0xFF193179, 0xFF1465D0, 0xFF007E75, 0xFFEA7B00, 0xFFE5BE00, 0xFF79513F, 0xFF16843A, 0xFF009DC4, 0xFF7739AF, 0xFFE62E28 },
			new UInt32[] { 0xFFFFFFFF, 0xFFAABBEE, 0xFFA2C6F6, 0xFFA0DED4, 0xFFFFCF99, 0xFFF8E58A, 0xFFD2B2A3, 0xFFB0E0A7, 0xFFA1DBF2, 0xFFCDB2E6, 0xFFF4A6A4 },
			new UInt32[] { 0xFFBDBDBD, 0xFF7893E3, 0xFF6AA4F1, 0xFF36BEAE, 0xFFFFA847, 0xFFB89800, 0xFFAE7D68, 0xFF69CF73, 0xFF20C8F0, 0xFFB084D7, 0xFFEE716D },
			new UInt32[] { 0xFF969696, 0xFF4D71DA, 0xFF3282EB, 0xFF00988D, 0xFFB95F00, 0xFF8F7600, 0xFF94604A, 0xFF26A441, 0xFF007B99, 0xFF975DCA, 0xFFAE1914 },
			new UInt32[] { 0xFF626262, 0xFF284FC2, 0xFF104988, 0xFF005C55, 0xFF703B00, 0xFF665500, 0xFF533025, 0xFF11622C, 0xFF005A70, 0xFF442164, 0xFF6E100D },
			new UInt32[] { 0xFF000000, 0xFF0A1533, 0xFF09294C, 0xFF003D39, 0xFF3D2000, 0xFF3D3300, 0xFF2E1814, 0xFF093417, 0xFF00313D, 0xFF1F0F2E, 0xFF370806 }
		};
		private static readonly IReadOnlyList<LabelColorSwatch> ThemeColors = ThemePalette[0].Select(color => new LabelColorSwatch(color)).ToArray();
		private static readonly IReadOnlyList<LabelColorSwatch> ThemeShades = ThemePalette.Skip(1).SelectMany(row => row).Select(color => new LabelColorSwatch(color)).ToArray();

		[Reactive] public ReactiveCodeLabel Label { get; set; }

		[ObservableAsProperty] public bool OkEnabled { get; }
		[ObservableAsProperty] public string MaxAddress { get; } = "";
		[Reactive] public string ErrorMessage { get; private set; } = "";
		
		public bool AllowDelete { get; } = false;
		
		public Enum[] AvailableMemoryTypes { get; private set; } = Array.Empty<Enum>();
		public CpuType CpuType { get; }
		public IReadOnlyList<LabelColorSwatch> ThemeBaseColors => ThemeColors;
		public IReadOnlyList<LabelColorSwatch> ThemeShadeColors => ThemeShades;
		public ObservableCollection<LabelColorSwatch> RecentColors { get; } = new();
		public IReadOnlyList<LabelColorSwatch> UsedColors { get; private set; } = Array.Empty<LabelColorSwatch>();

		private CodeLabel? _originalLabel;

		[Obsolete("For designer only")]
		public LabelEditViewModel() : this(CpuType.Snes, new CodeLabel()) { }

		public LabelEditViewModel(CpuType cpuType, CodeLabel label, CodeLabel? originalLabel = null)
		{
			_originalLabel = originalLabel;

			Label = new ReactiveCodeLabel(label);
			AllowDelete = originalLabel != null;

			if(Design.IsDesignMode) {
				return;
			}

			foreach(UInt32 color in ConfigManager.Config.Debug.HexEditor.RecentLabelColors.Distinct().Take(MaxRecentColors)) {
				RecentColors.Add(new LabelColorSwatch(color));
			}
			UsedColors = LabelManager.GetAllLabels()
				.Where(item => item.Color.HasValue).Select(item => item.Color!.Value)
				.Distinct().OrderBy(color => color).Select(color => new LabelColorSwatch(color)).ToArray();

			AddDisposable(this.WhenAnyValue(x => x.Label.HighlightColor).Skip(1).Subscribe(RememberColor));

			CpuType = cpuType;
			AvailableMemoryTypes = Enum.GetValues<MemoryType>().Where(t => cpuType.CanAccessMemoryType(t) && t.SupportsLabels() && DebugApi.GetMemorySize(t) > 0).Cast<Enum>().ToArray();
			if(!AvailableMemoryTypes.Contains(Label.MemoryType)) {
				Label.MemoryType = (MemoryType)AvailableMemoryTypes[0];
			}

			AddDisposable(this.WhenAnyValue(x => x.Label.MemoryType, (memoryType) => {
				int maxAddress = DebugApi.GetMemorySize(memoryType) - 1;
				if(maxAddress <= 0) {
					return "(unavailable)";
				} else {
					return "(Max: $" + maxAddress.ToString("X4") + ")";
				}
			}).ToPropertyEx(this, x => x.MaxAddress));

			AddDisposable(this.WhenAnyValue(x => x.Label.Label, x => x.Label.Comment, x => x.Label.Length, x => x.Label.MemoryType, x => x.Label.Address, (label, comment, length, memoryType, address) => {
				CodeLabel? sameLabel = LabelManager.GetLabel(label);
				int maxAddress = DebugApi.GetMemorySize(memoryType) - 1;

				for(UInt32 i = 0; i < length; i++) {
					CodeLabel? sameAddress = LabelManager.GetLabel(address + i, memoryType);
					if(sameAddress != null) {
						if(originalLabel == null || (sameAddress.Label != originalLabel.Label && !sameAddress.Label.StartsWith(originalLabel.Label + "+"))) {
							//A label already exists, we're trying to edit an existing label, but the existing label
							//and the label we're editing aren't the same label.  Can't override an existing label with a different one.
							ErrorMessage = ResourceHelper.GetMessage("AddressHasOtherLabel", sameAddress.Label.Length > 0 ? sameAddress.Label : sameAddress.Comment);
							return false;
						}
					}
				}

				if(address + (length - 1) > maxAddress) {
					ErrorMessage = ResourceHelper.GetMessage("AddressOutOfRange");
					return false;
				}

				if(label.Length == 0 && comment.Length == 0) {
					ErrorMessage = ResourceHelper.GetMessage("LabelOrCommentRequired");
					return false;
				}

				if(label.Length > 0 && !LabelManager.LabelRegex.IsMatch(label)) {
					ErrorMessage = ResourceHelper.GetMessage("InvalidLabel");
					return false;
				}

				if(sameLabel != null && sameLabel != originalLabel) {
					ErrorMessage = ResourceHelper.GetMessage("LabelNameInUse");
					return false;
				}

				if(length >= 1 && length <= 65536 && !comment.Contains('\x1')) {
					ErrorMessage = "";
					return true;
				}

				return false;
			}).ToPropertyEx(this, x => x.OkEnabled));
		}

		public void DeleteLabel()
		{
			if(_originalLabel != null) {
				LabelManager.DeleteLabel(_originalLabel, true);
			}
		}

		public void Commit()
		{
			Label.Commit();
			if(Label.UseCustomColor) {
				HexEditorConfig config = ConfigManager.Config.Debug.HexEditor;
				RememberColor(Label.HighlightColor);
				config.RecentLabelColors = RecentColors.Select(swatch => swatch.Color).ToList();
				ConfigManager.Config.Save();
			}
		}

		private void RememberColor(UInt32 color)
		{
			LabelColorSwatch? existing = RecentColors.FirstOrDefault(swatch => swatch.Color == color);
			if(existing != null) {
				RecentColors.Remove(existing);
			}
			RecentColors.Insert(0, new LabelColorSwatch(color));
			while(RecentColors.Count > MaxRecentColors) {
				RecentColors.RemoveAt(RecentColors.Count - 1);
			}
		}

		public class ReactiveCodeLabel : ReactiveObject
		{
			private CodeLabel _originalLabel;

			public ReactiveCodeLabel(CodeLabel label)
			{
				_originalLabel = label;

				Address = label.Address;
				Label = label.Label;
				Comment = label.Comment;
				MemoryType = label.MemoryType;
				Flags = label.Flags;
				Length = label.Length;
				UseCustomColor = label.Color.HasValue;
				HighlightColor = label.Color ?? (Design.IsDesignMode ? 0xFFFFB6C1u : ConfigManager.Config.Debug.HexEditor.LabelHighlight.ColorCode);
			}

			public void Commit()
			{
				_originalLabel.Address = Address;
				_originalLabel.Label = Label;
				_originalLabel.Comment = Comment;
				_originalLabel.MemoryType = MemoryType;
				_originalLabel.Flags = Flags;
				_originalLabel.Length = Length;
				_originalLabel.Color = UseCustomColor ? HighlightColor : null;
			}

			[Reactive] public UInt32 Address { get; set; }
			[Reactive] public MemoryType MemoryType { get; set; }
			[Reactive] public string Label { get; set; } = "";
			[Reactive] public string Comment { get; set; } = "";
			[Reactive] public CodeLabelFlags Flags { get; set; }
			[Reactive] public UInt32 Length { get; set; } = 1;
			[Reactive] public bool UseCustomColor { get; set; }
			[Reactive] public UInt32 HighlightColor { get; set; }
		}
	}

	public sealed class LabelColorSwatch
	{
		public UInt32 Color { get; }
		public string Description => $"#{Color:X8}";

		public LabelColorSwatch(UInt32 color)
		{
			Color = color;
		}
	}
}
