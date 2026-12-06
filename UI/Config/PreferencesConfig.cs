using Mesen.Localization;
using Mesen.Config.Shortcuts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using ReactiveUI.Fody.Helpers;
using Avalonia.Styling;
using Avalonia;
using Avalonia.Markup.Xaml.Styling;
using Mesen.Interop;
using System.Reflection;
using Mesen.Utilities;
using Avalonia.Threading;
using Avalonia.Media;
using Mesen.ViewModels;

namespace Mesen.Config
{
	public class PreferencesConfig : BaseConfig<PreferencesConfig>
	{
		[Reactive] public MesenTheme Theme { get; set; } = MesenTheme.Light;
		[Reactive] public bool AutomaticallyCheckForUpdates { get; set; } = true;
		[Reactive] public bool SingleInstance { get; set; } = true;
		[Reactive] public bool AutoLoadPatches { get; set; } = true;

		[Reactive] public bool PauseWhenInBackground { get; set; } = false;
		[Reactive] public bool PauseWhenInMenusAndConfig { get; set; } = false;
		[Reactive] public bool AllowBackgroundInput { get; set; } = false;
		[Reactive] public bool PauseOnMovieEnd { get; set; } = true;
		[Reactive] public bool ShowMovieIcons { get; set; } = true;
		[Reactive] public bool ShowTurboRewindIcons { get; set; } = true;
		[Reactive] public bool ConfirmExitResetPower { get; set; } = false;

		[Reactive] public bool AssociateSnesRomFiles { get; set; } = false;
		[Reactive] public bool AssociateSnesMusicFiles { get; set; } = false;
		[Reactive] public bool AssociateNesRomFiles { get; set; } = false;
		[Reactive] public bool AssociateNesMusicFiles { get; set; } = false;
		[Reactive] public bool AssociateGbRomFiles { get; set; } = false;
		[Reactive] public bool AssociateGbMusicFiles { get; set; } = false;
		[Reactive] public bool AssociateGbaRomFiles { get; set; } = false;
		[Reactive] public bool AssociatePceRomFiles { get; set; } = false;
		[Reactive] public bool AssociatePceMusicFiles { get; set; } = false;
		[Reactive] public bool AssociateSmsRomFiles { get; set; } = false;
		[Reactive] public bool AssociateGameGearRomFiles { get; set; } = false;
		[Reactive] public bool AssociateSgRomFiles { get; set; } = false;
		[Reactive] public bool AssociateCvRomFiles { get; set; } = false;
		[Reactive] public bool AssociateWsRomFiles { get; set; } = false;

		[Reactive] public bool EnableAutoSaveState { get; set; } = true;
		[Reactive] public UInt32 AutoSaveStateDelay { get; set; } = 20;

		[Reactive] public bool EnableRewind { get; set; } = true;
		[Reactive] public UInt32 RewindBufferSize { get; set; } = 300;

		[Reactive] public bool AlwaysOnTop { get; set; } = false;

		[Reactive] public bool AutoHideMenu { get; set; } = false;

		[Reactive] public bool ShowFps { get; set; } = false;
		[Reactive] public bool ShowFrameCounter { get; set; } = false;
		[Reactive] public bool ShowGameTimer { get; set; } = false;
		[Reactive] public bool ShowLagCounter { get; set; } = false;
		[Reactive] public bool ShowTitleBarInfo { get; set; } = false;
		[Reactive] public bool ShowDebugInfo { get; set; } = false;
		[Reactive] public bool DisableOsd { get; set; } = false;
		[Reactive] public HudDisplaySize HudSize { get; set; } = HudDisplaySize.Fixed;
		[Reactive] public GameSelectionMode GameSelectionScreenMode { get; set; } = GameSelectionMode.ResumeState;

		[Reactive] public FontAntialiasing FontAntialiasing { get; set; } = FontAntialiasing.SubPixelAntialias;
		[Reactive] public FontConfig MesenFont { get; set; } = new FontConfig() { FontFamily = "Microsoft Sans Serif", FontSize = 11 };
		[Reactive] public FontConfig MesenMenuFont { get; set; } = new FontConfig() { FontFamily = "Segoe UI", FontSize = 12 };

		[Reactive] public List<ShortcutKeyInfo> ShortcutKeys { get; set; } = new List<ShortcutKeyInfo>();

		[Reactive] public bool OverrideGameFolder { get; set; } = false;
		[Reactive] public bool OverrideAviFolder { get; set; } = false;
		[Reactive] public bool OverrideMovieFolder { get; set; } = false;
		[Reactive] public bool OverrideSaveDataFolder { get; set; } = false;
		[Reactive] public bool OverrideSaveStateFolder { get; set; } = false;
		[Reactive] public bool OverrideScreenshotFolder { get; set; } = false;
		[Reactive] public bool OverrideWaveFolder { get; set; } = false;

		[Reactive] public string GameFolder { get; set; } = "";
		[Reactive] public string AviFolder { get; set; } = "";
		[Reactive] public string MovieFolder { get; set; } = "";
		[Reactive] public string SaveDataFolder { get; set; } = "";
		[Reactive] public string SaveStateFolder { get; set; } = "";
		[Reactive] public string ScreenshotFolder { get; set; } = "";
		[Reactive] public string WaveFolder { get; set; } = "";

		public PreferencesConfig()
		{
		}

		private void AddShortcut(ShortcutKeyInfo shortcut)
		{
			if(!ShortcutKeys.Exists(a => a.Shortcut == shortcut.Shortcut)) {
				ShortcutKeys.Add(shortcut);
			}
		}

		public void InitializeDefaultShortcuts()
		{
			UInt16 ctrl = InputApi.GetKeyCode("Left Ctrl");
			UInt16 alt = InputApi.GetKeyCode("Left Alt");
			UInt16 shift = InputApi.GetKeyCode("Left Shift");

			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.FastForward, KeyCombination = new KeyCombination() { Key1 = InputApi.GetKeyCode("Tab") }, KeyCombination2 = new KeyCombination() { Key1 = InputApi.GetKeyCode("Pad1 R2") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.Rewind, KeyCombination = new KeyCombination() { Key1 = InputApi.GetKeyCode("Backspace") }, KeyCombination2 = new KeyCombination() { Key1 = InputApi.GetKeyCode("Pad1 L2") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.IncreaseSpeed, KeyCombination = new KeyCombination() { Key1 = InputApi.GetKeyCode("=") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.DecreaseSpeed, KeyCombination = new KeyCombination() { Key1 = InputApi.GetKeyCode("-") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.MaxSpeed, KeyCombination = new KeyCombination() { Key1 = InputApi.GetKeyCode("F9") } });

			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.IncreaseVolume, KeyCombination = new KeyCombination() { Key1 = ctrl, Key2 = InputApi.GetKeyCode("=") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.DecreaseVolume, KeyCombination = new KeyCombination() { Key1 = ctrl, Key2 = InputApi.GetKeyCode("-") } });

			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.ToggleFps, KeyCombination = new KeyCombination() { Key1 = InputApi.GetKeyCode("F10") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.ToggleFullscreen, KeyCombination = new KeyCombination() { Key1 = InputApi.GetKeyCode("F11") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.TakeScreenshot, KeyCombination = new KeyCombination() { Key1 = InputApi.GetKeyCode("F12") } });

			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.Reset, KeyCombination = new KeyCombination() { Key1 = ctrl, Key2 = InputApi.GetKeyCode("R") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.PowerCycle, KeyCombination = new KeyCombination() { Key1 = ctrl, Key2 = InputApi.GetKeyCode("T") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.ReloadRom, KeyCombination = new KeyCombination() { Key1 = ctrl, Key2 = shift, Key3 = InputApi.GetKeyCode("R") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.Pause, KeyCombination = new KeyCombination() { Key1 = InputApi.GetKeyCode("Esc") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.RunSingleFrame, KeyCombination = new KeyCombination() { Key1 = InputApi.GetKeyCode("`") } });

			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.SetScale1x, KeyCombination = new KeyCombination() { Key1 = alt, Key2 = InputApi.GetKeyCode("1") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.SetScale2x, KeyCombination = new KeyCombination() { Key1 = alt, Key2 = InputApi.GetKeyCode("2") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.SetScale3x, KeyCombination = new KeyCombination() { Key1 = alt, Key2 = InputApi.GetKeyCode("3") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.SetScale4x, KeyCombination = new KeyCombination() { Key1 = alt, Key2 = InputApi.GetKeyCode("4") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.SetScale5x, KeyCombination = new KeyCombination() { Key1 = alt, Key2 = InputApi.GetKeyCode("5") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.SetScale6x, KeyCombination = new KeyCombination() { Key1 = alt, Key2 = InputApi.GetKeyCode("6") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.SetScale7x, KeyCombination = new KeyCombination() { Key1 = alt, Key2 = InputApi.GetKeyCode("7") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.SetScale8x, KeyCombination = new KeyCombination() { Key1 = alt, Key2 = InputApi.GetKeyCode("8") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.SetScale9x, KeyCombination = new KeyCombination() { Key1 = alt, Key2 = InputApi.GetKeyCode("9") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.SetScale10x, KeyCombination = new KeyCombination() { Key1 = alt, Key2 = InputApi.GetKeyCode("0") } });

			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.OpenFile, KeyCombination = new KeyCombination() { Key1 = ctrl, Key2 = InputApi.GetKeyCode("O") } });

			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.QuickSaveTimestamped, KeyCombination = new KeyCombination() { Key1 = InputApi.GetKeyCode("F1") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.OpenSaveStatePicker, KeyCombination = new KeyCombination() { Key1 = shift, Key2 = InputApi.GetKeyCode("F1") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.SaveStateToFile, KeyCombination = new KeyCombination() { Key1 = ctrl, Key2 = InputApi.GetKeyCode("S") } });

			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.LoadStateFromFile, KeyCombination = new KeyCombination() { Key1 = ctrl, Key2 = InputApi.GetKeyCode("L") } });

			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.SaveState, KeyCombination = new KeyCombination() { Key1 = InputApi.GetKeyCode("F2") } });
			AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.LoadState, KeyCombination = new KeyCombination() { Key1 = InputApi.GetKeyCode("F3") } });
			if(!ShortcutKeys.Exists(info => info.Shortcut == EmulatorShortcut.SaveStateSlot2)) {
				AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.SaveStateSlot2 });
				SetShortcutIfAvailable(EmulatorShortcut.SaveStateSlot2, "Left Shift", "F2");
			}
			if(!ShortcutKeys.Exists(info => info.Shortcut == EmulatorShortcut.LoadStateSlot2)) {
				AddShortcut(new ShortcutKeyInfo { Shortcut = EmulatorShortcut.LoadStateSlot2 });
				SetShortcutIfAvailable(EmulatorShortcut.LoadStateSlot2, "Left Shift", "F3");
			}

			foreach(EmulatorShortcut value in Enum.GetValues<EmulatorShortcut>()) {
				if(value < EmulatorShortcut.LastValidValue) {
					AddShortcut(new ShortcutKeyInfo { Shortcut = value });
				}
			}

			NormalizeSavestateShortcutBindings();
		}

		public void NormalizeSavestateShortcutBindings()
		{
			//Unused numbered slot bindings would otherwise collide with the quick shortcuts
			foreach(ShortcutKeyInfo info in ShortcutKeys) {
				if(!IsRetiredSlotShortcut(info.Shortcut)) {
					continue;
				}

				if(!info.KeyCombination.IsEmpty) {
					info.KeyCombination = new KeyCombination();
				}
				if(!info.KeyCombination2.IsEmpty) {
					info.KeyCombination2 = new KeyCombination();
				}
			}
		}

		public void InitializeQuickSaveShortcuts()
		{
			SetShortcutIfUnassigned(EmulatorShortcut.SaveState, "F2");
			SetShortcutIfUnassigned(EmulatorShortcut.LoadState, new[] { "Left Shift", "F2" });
		}

		public void MigrateQuickLoadShortcut()
		{
			ShortcutKeyInfo? saveInfo = ShortcutKeys.FirstOrDefault(item => item.Shortcut == EmulatorShortcut.SaveState);
			ShortcutKeyInfo? loadInfo = ShortcutKeys.FirstOrDefault(item => item.Shortcut == EmulatorShortcut.LoadState);
			if(saveInfo == null || loadInfo == null) {
				return;
			}

			if(saveInfo.KeyCombination2.IsEmpty &&
				loadInfo.KeyCombination2.IsEmpty &&
				IsSameKeyCombination(saveInfo.KeyCombination, new[] { "F2" }) &&
				IsSameKeyCombination(loadInfo.KeyCombination, new[] { "F3" })) {
				loadInfo.KeyCombination = CreateKeyCombination("Left Shift", "F2");
				loadInfo.KeyCombination2 = new KeyCombination();
			}
		}

		public void InitializeTwoQuickSlots()
		{
			ShortcutKeyInfo? load = ShortcutKeys.FirstOrDefault(item => item.Shortcut == EmulatorShortcut.LoadState);
			if(load != null && load.KeyCombination2.IsEmpty &&
				IsSameKeyCombination(load.KeyCombination, new[] { "Left Shift", "F2" }) &&
				IsBindingAvailable(EmulatorShortcut.LoadState, "F3")) {
				load.KeyCombination = CreateKeyCombination("F3");
			}

			SetShortcutIfAvailable(EmulatorShortcut.SaveStateSlot2, "Left Shift", "F2");
			SetShortcutIfAvailable(EmulatorShortcut.LoadStateSlot2, "Left Shift", "F3");
		}

		private void SetShortcutIfAvailable(EmulatorShortcut shortcut, params string[] keys)
		{
			if(IsBindingAvailable(shortcut, keys)) {
				SetShortcutIfUnassigned(shortcut, keys);
			}
		}

		private bool IsBindingAvailable(EmulatorShortcut shortcut, params string[] keys)
		{
			return !ShortcutKeys.Any(info => info.Shortcut != shortcut &&
				(IsSameKeyCombination(info.KeyCombination, keys) || IsSameKeyCombination(info.KeyCombination2, keys)));
		}

		private void SetShortcutIfUnassigned(EmulatorShortcut shortcut, string keyName)
		{
			SetShortcutIfUnassigned(shortcut, new[] { keyName });
		}

		private void SetShortcutIfUnassigned(EmulatorShortcut shortcut, string[] keyNames)
		{
			ShortcutKeyInfo? info = ShortcutKeys.FirstOrDefault(item => item.Shortcut == shortcut);
			if(info != null && info.KeyCombination.IsEmpty && info.KeyCombination2.IsEmpty) {
				info.KeyCombination = CreateKeyCombination(keyNames);
			}
		}

		private static KeyCombination CreateKeyCombination(params string[] keyNames)
		{
			UInt16[] keyCodes = keyNames.Select(InputApi.GetKeyCode).ToArray();
			return new KeyCombination() {
				Key1 = keyCodes.Length > 0 ? keyCodes[0] : (UInt16)0,
				Key2 = keyCodes.Length > 1 ? keyCodes[1] : (UInt16)0,
				Key3 = keyCodes.Length > 2 ? keyCodes[2] : (UInt16)0,
			};
		}

		private static bool IsSameKeyCombination(KeyCombination combination, string[] keyNames)
		{
			UInt16[] expectedKeys = keyNames.Select(InputApi.GetKeyCode).OrderBy(key => key).ToArray();
			UInt16[] actualKeys = new[] { combination.Key1, combination.Key2, combination.Key3 }
				.Where(key => key != 0)
				.OrderBy(key => key)
				.ToArray();
			return actualKeys.SequenceEqual(expectedKeys);
		}

		private static bool IsRetiredSlotShortcut(EmulatorShortcut shortcut)
		{
			if(shortcut == EmulatorShortcut.SaveStateSlot2 || shortcut == EmulatorShortcut.LoadStateSlot2) {
				return false;
			}
			return (shortcut >= EmulatorShortcut.SelectSaveSlot1 && shortcut <= EmulatorShortcut.MoveToPreviousStateSlot)
				|| (shortcut >= EmulatorShortcut.SaveStateSlot1 && shortcut <= EmulatorShortcut.SaveStateSlot10)
				|| shortcut == EmulatorShortcut.SaveStateDialog
				|| (shortcut >= EmulatorShortcut.LoadStateSlot1 && shortcut <= EmulatorShortcut.LoadStateSlotAuto)
				|| shortcut == EmulatorShortcut.LoadStateDialog;
		}

		public void UpdateFileAssociations()
		{
			FileAssociationHelper.UpdateFileAssociations();
		}

		public void ApplyFontOptions()
		{
			UpdateFonts();
		}

		private void UpdateFonts()
		{
			if(Application.Current != null) {
				string mesenFont = Configuration.GetValidFontFamily(MesenFont.FontFamily, false);
				string menuFont = Configuration.GetValidFontFamily(MesenMenuFont.FontFamily, false);

				if(Application.Current.Resources["MesenFont"] is FontFamily curMesenFont && curMesenFont.Name != mesenFont) {
					Application.Current.Resources["MesenFont"] = new FontFamily(mesenFont);
				}
				if(Application.Current.Resources["MesenMenuFont"] is FontFamily curMesenMenuFont && curMesenMenuFont.Name != menuFont) {
					Application.Current.Resources["MesenMenuFont"] = new FontFamily(menuFont);
				}

				if(Application.Current.Resources["MesenFontSize"] is double curMesenFontSize && curMesenFontSize != MesenFont.FontSize) {
					Application.Current.Resources["MesenFontSize"] = (double)MesenFont.FontSize;
				}
				if(Application.Current.Resources["MesenMenuFontSize"] is double curMesenMenuFontSize && curMesenMenuFontSize != MesenMenuFont.FontSize) {
					Application.Current.Resources["MesenMenuFontSize"] = (double)MesenMenuFont.FontSize;
				}
			}
		}

		public void InitializeFontDefaults()
		{
			MesenFont = Configuration.GetDefaultFont();
			MesenMenuFont = Configuration.GetDefaultMenuFont();
			ApplyFontOptions();
		}

		public static void UpdateTheme()
		{
			if(Application.Current != null) {
				ThemeVariant newTheme = ConfigManager.Config.Preferences.Theme == MesenTheme.Dark ? ThemeVariant.Dark : ThemeVariant.Light;
				if(Application.Current.RequestedThemeVariant != newTheme) {
					ConfigManager.ActiveTheme = ConfigManager.Config.Preferences.Theme;
					Application.Current.RequestedThemeVariant = newTheme;
				}
			}
		}

		public void ApplyConfig()
		{
			NormalizeSavestateShortcutBindings();
			UpdateFonts();

			List<InteropShortcutKeyInfo> shortcutKeys = new List<InteropShortcutKeyInfo>();
			foreach(ShortcutKeyInfo shortcutInfo in ShortcutKeys) {
				if(!shortcutInfo.KeyCombination.IsEmpty) {
					shortcutKeys.Add(new InteropShortcutKeyInfo(shortcutInfo.Shortcut, shortcutInfo.KeyCombination.ToInterop()));
				}
				if(!shortcutInfo.KeyCombination2.IsEmpty) {
					shortcutKeys.Add(new InteropShortcutKeyInfo(shortcutInfo.Shortcut, shortcutInfo.KeyCombination2.ToInterop()));
				}
			}
			ConfigApi.SetShortcutKeys(shortcutKeys.ToArray(), (UInt32)shortcutKeys.Count);

			ConfigApi.SetPreferences(new InteropPreferencesConfig() {
				ShowFps = ShowFps,
				ShowFrameCounter = ShowFrameCounter,
				ShowGameTimer = ShowGameTimer,
				ShowDebugInfo = ShowDebugInfo,
				ShowLagCounter = ShowLagCounter,
				DisableOsd = DisableOsd,
				AllowBackgroundInput = AllowBackgroundInput,
				PauseOnMovieEnd = PauseOnMovieEnd,
				ShowMovieIcons = ShowMovieIcons,
				ShowTurboRewindIcons = ShowTurboRewindIcons,
				DisableGameSelectionScreen = GameSelectionScreenMode == GameSelectionMode.Disabled,
				HudSize = HudSize,
				SaveFolderOverride = OverrideSaveDataFolder ? SaveDataFolder : "",
				SaveStateFolderOverride = OverrideSaveStateFolder ? SaveStateFolder : "",
				ScreenshotFolderOverride = OverrideScreenshotFolder ? ScreenshotFolder : "",
				RewindBufferSize = EnableRewind ? RewindBufferSize : 0,
				AutoSaveStateDelay = EnableAutoSaveState ? AutoSaveStateDelay : 0
			});
		}
	}

	public enum MesenTheme
	{
		Light = 0,
		Dark = 1
	}

	public enum FontAntialiasing
	{
		Disabled,
		Antialias,
		SubPixelAntialias
	}

	public enum GameSelectionMode
	{
		Disabled,
		ResumeState,
		PowerOn
	}

	public enum HudDisplaySize
	{
		Fixed,
		Scaled,
	}

	public struct InteropPreferencesConfig
	{
		[MarshalAs(UnmanagedType.I1)] public bool ShowFps;
		[MarshalAs(UnmanagedType.I1)] public bool ShowFrameCounter;
		[MarshalAs(UnmanagedType.I1)] public bool ShowGameTimer;
		[MarshalAs(UnmanagedType.I1)] public bool ShowLagCounter;
		[MarshalAs(UnmanagedType.I1)] public bool ShowDebugInfo;
		[MarshalAs(UnmanagedType.I1)] public bool DisableOsd;
		[MarshalAs(UnmanagedType.I1)] public bool AllowBackgroundInput;
		[MarshalAs(UnmanagedType.I1)] public bool PauseOnMovieEnd;
		[MarshalAs(UnmanagedType.I1)] public bool ShowMovieIcons;
		[MarshalAs(UnmanagedType.I1)] public bool ShowTurboRewindIcons;
		[MarshalAs(UnmanagedType.I1)] public bool DisableGameSelectionScreen;

		public HudDisplaySize HudSize;

		public UInt32 AutoSaveStateDelay;
		public UInt32 RewindBufferSize;

		public string SaveFolderOverride;
		public string SaveStateFolderOverride;
		public string ScreenshotFolderOverride;
	}
}
