using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Volumey.CoreAudioWrapper.Wrapper;
using Volumey.Localization;
using Volumey.Model;
using Volumey.View.Converters;
using Volumey.ViewModel;
using Volumey.ViewModel.Settings;

namespace Volumey.Tests.ViewModels;

[TestClass]
public class HiddenAppsTests : ViewModelTestBase
{
	[TestMethod]
	public void RestoringAnAppOnlyShowsItsRowOnDevicesWhereItBelongs()
	{
		var app = CreateProcess("Player");
		var other = CreateProcess("Other");
		var hidden = new HiddenAppsViewModel(DeviceProvider.Object);
		var converter = new AppRowVisibilityConverter();
		object Row(AudioProcessModel model) => converter.Convert([model, model.PlaysHere, hidden, hidden.Count],
			typeof(Visibility), null, CultureInfo.InvariantCulture);

		Assert.AreEqual(Visibility.Visible, Row(app));
		hidden.HideCommand.Execute(app);
		Assert.AreEqual(Visibility.Collapsed, Row(app));
		Assert.AreEqual(Visibility.Visible, Row(other));
		app.SetPlacement(new AppRoute.FollowsDefault(), null, false);
		hidden.IsOpen = true;
		hidden.UnhideCommand.Execute(hidden.Entries.Single());
		Assert.AreEqual(Visibility.Collapsed, Row(app));
		app.SetPlacement(new AppRoute.FollowsDefault(), null, true);
		Assert.AreEqual(Visibility.Visible, Row(app));
	}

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
	[DataRow(VolumeLockMode.Off)]
	[DataRow(VolumeLockMode.UntilClosed)]
	[DataRow(VolumeLockMode.Always)]
	public void OneHiddenEntryKeepsEverySessionIncludingNewArrivals(VolumeLockMode mode)
	{
		var app = CreateProcess("Player", 40, withSession: false);
		app.Lock.RunWork = work => work();
		Mock<IAudioSessionStateNotifications> Join(uint id)
		{
			var events = new Mock<IAudioSessionStateNotifications>();
			app.AddSession(new AudioSessionModel(false, 40, $"session-{id}", id, app.Name, app.FilePath,
				Guid.Empty, new Mock<IAudioSessionVolume>().Object, events.Object));
			return events;
		}

		var first = Join(app.ProcessId);
		var second = Join(app.ProcessId + 1);
		SetDefaultDevice(CreateDevice("a", "One", app));
		_ = new AppVolumeLockViewModel(DeviceProvider.Object, AppRouting, (_, _) => true);
		app.Lock.Mode = mode;
		var hidden = new HiddenAppsViewModel(DeviceProvider.Object);
		hidden.HideCommand.Execute(app);
		hidden.IsOpen = true;
		var third = Join(app.ProcessId + 2);
		Assert.IsTrue(hidden.IsHidden(app));
		Assert.IsFalse(hidden.Entries.Single().IsInactive);
		Assert.AreEqual("Player", Settings.General.HiddenApps.Single());
		var sessions = app.Sessions.ToArray();
		Assert.HasCount(3, sessions);

		first.Raise(m => m.VolumeChanged += null, new VolumeChangedEventArgs(25, false));
		second.Raise(m => m.VolumeChanged += null, new VolumeChangedEventArgs(65, false));
		third.Raise(m => m.VolumeChanged += null, new VolumeChangedEventArgs(45, false));
		int[] expected = mode == VolumeLockMode.Off ? [25, 65, 45] : [40, 40, 40];
		CollectionAssert.AreEqual(expected, app.Sessions.Select(s => s.Volume).ToArray());

		hidden.UnhideCommand.Execute(hidden.Entries.Single());
		Assert.IsFalse(hidden.IsHidden(app));
		Assert.IsEmpty(Settings.General.HiddenApps);
		Assert.AreEqual(mode, app.Lock.Mode);
		CollectionAssert.AreEqual(sessions, app.Sessions.ToArray());
		CollectionAssert.AreEqual(expected, app.Sessions.Select(s => s.Volume).ToArray());
		Assert.AreEqual(expected.Max(), app.Volume);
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
