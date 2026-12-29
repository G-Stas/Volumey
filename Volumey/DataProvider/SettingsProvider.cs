#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Input;
using log4net;
using Nucs.JsonSettings;
using Nucs.JsonSettings.Autosave;
using Nucs.JsonSettings.Modulation.Recovery;
using Volumey.Controls;
using Volumey.DataProvider.Settings;
using Volumey.Helper;
using Volumey.Model;

namespace Volumey.DataProvider;

/// <summary>
/// Provides the app settings, stored in settings.json and saved automatically on every change.
/// </summary>
public static class SettingsProvider
{
	private const string ConfigFolderName = "Volumey";
	private const string SettingsFileName = "settings.json";
	/// <summary>BinaryFormatter settings file of Volumey 1.x, imported once when settings.json is created</summary>
	private const string LegacySettingsFileName = "appconfig";

	//use LocalApplicationData path to access local app data store instead of using Windows.Storage because
	//it's unstable when certain applications like GIMP are launched as described in this issue:
	//https://github.com/microsoft/ProjectReunion/issues/101
	internal static readonly string SettingsDir = Environment.GetEnvironmentVariable(EnvironmentArgs.SettingsDirVariable) is string dir && dir.Length > 0
		? dir
		: Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ConfigFolderName);

	private static ILog? logger;
	private static ILog Logger => logger ??= LogManager.GetLogger(typeof(SettingsProvider));

	private static VolumeySettings? settings;
	private static readonly object SettingsLock = new object();

	public static VolumeySettings Settings
	{
		get
		{
			if(Volatile.Read(ref settings) is VolumeySettings s)
				return s;
			lock(SettingsLock)
				return settings ??= LoadSettings(SettingsDir);
		}
	}

	/// <summary>
	/// Replaces the settings, e.g. with a non-persistent <c>new VolumeySettings()</c> in tests.
	/// </summary>
	internal static void UseSettings(VolumeySettings volumeySettings)
	{
		lock(SettingsLock)
			settings = volumeySettings;
	}

	/// <summary>
	/// Loads settings.json from the folder (creating it, and importing 1.x settings on the first launch) and turns on autosave.
	/// </summary>
	internal static VolumeySettings LoadSettings(string settingsDir)
		=> LoadSettings(settingsDir, () => new ScreenInfoProvider().GetAllScreensInfo().ToList());

	/// <param name="settingsDir"/>
	/// <param name="getScreens">The current screens, read only when 1.x settings with a screen index are imported</param>
	internal static VolumeySettings LoadSettings(string settingsDir, Func<IReadOnlyList<ScreenInfo>> getScreens)
	{
		string path = Path.Combine(settingsDir, SettingsFileName);
		try
		{
			Directory.CreateDirectory(settingsDir);
			bool firstLaunch = !File.Exists(path);

			//a corrupted file is renamed to settings.<n>.json and defaults are loaded
			var loaded = JsonSettings.Configure<VolumeySettings>(path)
									 .WithRecovery(RecoveryAction.RenameAndLoadDefault)
									 .LoadNow();
			if(firstLaunch)
				ImportLegacySettings(settingsDir, loaded, getScreens);
			Migrate(loaded);
			try
			{
				loaded.SaveNow();
				SettingsSaveStatus.Report(null);
			}
			catch(Exception e)
			{
				//the settings were read: they stay in use, and the next change writes them again (e.g. once the disk has room)
				Logger.Error("Failed to save the settings", e);
				SettingsSaveStatus.Report(e);
			}
			return loaded.EnableAutosave();
		}
		catch(Exception e)
		{
			//keep the app working with default settings, changes just won't be saved
			Logger.Error("Failed to load settings", e);
			SettingsSaveStatus.Report(e);
			return new VolumeySettings();
		}
	}

	private static void Migrate(VolumeySettings volumeySettings)
	{
		//add migration steps here when the layout changes, e.g.:
		//if(volumeySettings.Version < 2) { ...move values...; volumeySettings.Version = 2; }
		volumeySettings.Version = VolumeySettings.CurrentVersion;
	}

	private static void ImportLegacySettings(string settingsDir, VolumeySettings volumeySettings, Func<IReadOnlyList<ScreenInfo>> getScreens)
	{
		string legacyPath = Path.Combine(settingsDir, LegacySettingsFileName);
		if(!File.Exists(legacyPath))
			return;
		try
		{
			using(var file = File.OpenRead(legacyPath))
				LegacySettingsImporter.Import(file, volumeySettings, () => GetScreensForImport(getScreens));
			Logger.Info("Imported settings of the previous app version");
		}
		catch(Exception e)
		{
			Logger.Error("Failed to import settings of the previous app version", e);
		}
		//the legacy file is left untouched so a downgrade to 1.x keeps its settings
	}

	private static IReadOnlyList<ScreenInfo> GetScreensForImport(Func<IReadOnlyList<ScreenInfo>> getScreens)
	{
		try
		{
			return getScreens();
		}
		catch(Exception e)
		{
			//the primary screen is used then, the rest of the import still works
			Logger.Error("Failed to read the screens to import the settings of the previous app version", e);
			return Array.Empty<ScreenInfo>();
		}
	}

	/// <summary>
	/// Checks if the hotkey is already used by any feature: device volume and mute, open mixer, app volume, default device,
	/// foreground app volume and media key hotkeys.
	/// </summary>
	internal static bool HotkeyExists(HotKey hotkey) => HotkeyUsers(hotkey).Any();

	internal readonly record struct HotkeyUser(string Name, bool Localized = false);

	internal static IEnumerable<HotkeyUser> HotkeyUsers(HotKey key, string? exceptApp = null, Key? exceptMediaKey = null)
	{
		var hotkeys = Settings.Hotkeys;
		foreach(var app in hotkeys.Apps)
			if(app.ProcessName != exceptApp && (key.Equals(app.VolumeUp) || key.Equals(app.VolumeDown) || key.Equals(app.Mute)))
				yield return new HotkeyUser(app.ProcessName);

		foreach(var device in hotkeys.DefaultDevices)
			if(key.Equals(device.Hotkey))
				yield return string.IsNullOrEmpty(device.DeviceName)
					? new HotkeyUser("Nav_Devices", Localized: true)
					: new HotkeyUser(device.DeviceName);

		if(key.Equals(hotkeys.DeviceVolumeUp) || key.Equals(hotkeys.DeviceVolumeDown) || key.Equals(hotkeys.DeviceMute))
			yield return new HotkeyUser("Hotkeys_MasterVolume", Localized: true);
		if(key.Equals(hotkeys.ForegroundVolumeUp) || key.Equals(hotkeys.ForegroundVolumeDown) || key.Equals(hotkeys.ForegroundMute))
			yield return new HotkeyUser("AppHotkeys_Foreground", Localized: true);
		if(key.Equals(hotkeys.OpenMixer))
			yield return new HotkeyUser("Tray_OpenMixer", Localized: true);
		if(hotkeys.System.Any(system => system.SystemKey != exceptMediaKey && key.Equals(system.Replacement)))
			yield return new HotkeyUser("Nav_MediaKeys", Localized: true);
	}
}
