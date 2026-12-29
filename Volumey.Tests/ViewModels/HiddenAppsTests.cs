using System.Globalization;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Volumey.Localization;
using Volumey.ViewModel;

namespace Volumey.Tests.ViewModels;

[TestClass]
public class HiddenAppsTests : ViewModelTestBase
{
	[TestMethod]
	public void HidingByNameSurvivesRecreationAndLeavesAudioModelsAlone()
	{
		var first = CreateProcess("Player");
		var second = CreateProcess("PLAYER");
		ActiveDevices.Add(CreateDevice("a", "One", first));
		ActiveDevices.Add(CreateDevice("b", "Two", second));
		var hidden = new HiddenAppsViewModel(DeviceProvider.Object);
		Assert.AreEqual(0, hidden.Count);
		hidden.HideCommand.Execute(first);
		hidden.HideCommand.Execute(second);
		Assert.AreEqual(1, hidden.Count);
		Assert.AreSame(first, ActiveDevices[0].Processes.Single());
		Assert.AreSame(second, ActiveDevices[1].Processes.Single());

		var restored = new HiddenAppsViewModel(DeviceProvider.Object) { IsOpen = true };
		Assert.IsTrue(restored.IsHidden(CreateProcess("player")));
		Assert.IsFalse(restored.IsHidden(CreateProcess("Other")));
		Assert.IsFalse(restored.Entries.Single().IsInactive);
		ActiveDevices.RemoveAt(0);
		Assert.IsFalse(restored.Entries.Single().IsInactive);
		Exit(ActiveDevices[0], second);
		Assert.IsTrue(restored.Entries.Single().IsInactive);
		restored.UnhideCommand.Execute(restored.Entries.Single());
		Assert.IsFalse(restored.IsOpen);
		Assert.IsFalse(new HiddenAppsViewModel(DeviceProvider.Object).IsHidden(first));
	}

	[TestMethod]
	public void SystemSoundsHaveTheirOwnIdentityAcrossLanguageChanges()
	{
		var sounds = AudioProcessModelTests.GetProcessMock("Sounds", 50, false, Hotkeys);
		var translated = AudioProcessModelTests.GetProcessMock("Töne", 50, false, Hotkeys);
		var hidden = new HiddenAppsViewModel(DeviceProvider.Object);
		hidden.HideCommand.Execute(sounds);
		ActiveDevices.Add(CreateDevice("a", "One", translated));
		var restored = new HiddenAppsViewModel(DeviceProvider.Object) { IsOpen = true };
		Assert.IsTrue(restored.IsHidden(translated));
		Assert.IsFalse(restored.IsHidden(CreateProcess("Sounds")));
		Assert.AreEqual("Töne", restored.Entries.Single().Name);
		restored.UnhideCommand.Execute(restored.Entries.Single());
		Assert.IsFalse(Settings.General.HideSystemSounds);
	}

	[TestMethod]
	public void TheOpenListTranslatesTheFallbackSystemSoundsName()
	{
		var original = TranslationSource.Instance.CurrentCulture ?? CultureInfo.CurrentUICulture;
		Settings.General.HideSystemSounds = true;
		Settings.General.SystemSoundsName = null;
		var hidden = new HiddenAppsViewModel(DeviceProvider.Object);
		try
		{
			TranslationSource.SetDefaultLanguage();
			hidden.IsOpen = true;
			string english = hidden.Entries.Single().Name;
			TranslationSource.SetLanguage(new CultureInfo("ru"));
			Assert.AreNotEqual(english, hidden.Entries.Single().Name);
			Assert.AreEqual(TranslationSource.Instance["Mixer_SystemSounds"], hidden.Entries.Single().Name);
		}
		finally
		{
			hidden.IsOpen = false;
			TranslationSource.SetLanguage(original);
		}
	}

	[TestMethod]
	public void TheOpenListTracksSessionsAcrossDevicesAndSortsEachGroup()
	{
		Settings.General.HiddenApps = ["Beta", "Delta", "Alpha", "Charlie"];
		var hidden = new HiddenAppsViewModel(DeviceProvider.Object) { IsOpen = true };
		var device = CreateDevice("a", "One", CreateProcess("Delta"));
		ActiveDevices.Add(device);
		device.Processes.Add(CreateProcess("Beta"));
		CollectionAssert.AreEqual(new[] { "Beta", "Delta", "Alpha", "Charlie" }, hidden.Entries.Select(e => e.Name).ToArray());
		var next = hidden.Entries[1];
		hidden.UnhideCommand.Execute(hidden.Entries[0]);
		Assert.IsTrue(hidden.IsOpen);
		Assert.AreEqual(3, hidden.Count);
		Assert.AreSame(next, hidden.Entries[0], "Restoring one app replaced the next entry");
		ActiveDevices.Clear();
		Assert.IsTrue(hidden.Entries.All(e => e.IsInactive));
		hidden.IsOpen = false;
	}
}
