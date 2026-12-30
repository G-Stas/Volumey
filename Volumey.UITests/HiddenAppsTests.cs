using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Volumey.UITests.Infrastructure;

namespace Volumey.UITests;

[TestClass]
public class HiddenAppsTests : MixerRowTest
{
	[TestMethod]
	[TestCategory("Audio")]
	[DataRow(false)]
	[DataRow(true)]
	public void HideRestartAndRestore(bool popup)
	{
		var player = Later(TestAudioApp.Start("VolumeyUiHidden"));
		string name = player.DisplayName;
		StartMixer(new JsonObject { ["Window"] = new JsonObject { ["PopupMode"] = popup } });
		Hide(name);
		App.WaitForSettings(s => s["General"]?["HiddenApps"]?.AsArray().FirstOrDefault()?.GetValue<string>() == name, "hidden app name");
		App.Restart();
		Assert.IsTrue(Eventually(() => Header() != null));
		Assert.IsFalse(HasVisibleRow(name));
		RestoreOnlyRunningApp(name);
	}

	[TestMethod]
	[TestCategory("Audio")]
	[DataRow("Until closed")]
	[DataRow("Always")]
	public void VolumeLockHoldsWhileHiddenAndAfterRestoring(string mode)
	{
		var player = Later(TestAudioApp.Start("VolumeyUiHiddenLock"));
		string name = player.DisplayName;
		StartMixer();
		var slider = Slider(name);
		slider.Patterns.RangeValue.Pattern.SetValue(40);
		Assert.AreEqual(40, Audio.WaitFor(() => player.Volume, 40));

		PickLock(name, mode);
		Assert.IsTrue(Eventually(() => !slider.IsEnabled));
		Hide(name);

		Audio.SetSessionVolume(player.Process.Id, 80);
		Assert.AreEqual(40, Audio.WaitFor(() => player.Volume, 40, 5000), "The hidden app lost its volume lock");
		Assert.IsFalse(HasVisibleRow(name), "An external volume change revealed the hidden app");

		RestoreOnlyRunningApp(name);
		Audio.SetSessionVolume(player.Process.Id, 20);
		Assert.AreEqual(40, Audio.WaitFor(() => player.Volume, 40, 5000), "The restored app lost its volume lock");
		var saved = App.ReadSettings()["General"]?["LockedAppVolumes"]?.AsArray()
			.FirstOrDefault(entry => entry?["AppName"]?.GetValue<string>() == name);
		if(mode == "Always")
			Assert.AreEqual(40, saved?["Volume"]?.GetValue<int>(), "Restoring the row lost the persistent lock");
		else
			Assert.IsNull(saved, "Restoring the row made a temporary lock persistent");
	}

	[TestMethod]
	[TestCategory("Audio")]
	[DataRow("Off")]
	[DataRow("Until closed")]
	[DataRow("Always")]
	public void HidingGroupedSessionsAlsoHidesNewSessionsAndRestoresEverySlider(string mode)
	{
		const string exe = "VolumeyUiHiddenSessions";
		var first = Later(TestAudioApp.Start(exe));
		var second = Later(TestAudioApp.Start(exe));
		string name = first.DisplayName;
		StartMixer();
		SetOpen(name, true);
		Assert.IsTrue(Eventually(() => Sliders(name).Length == 3), "Expected one app slider and two sessions");
		Slider(name).Patterns.RangeValue.Pattern.SetValue(40);
		Assert.IsTrue(Eventually(() => first.Volume == 40 && second.Volume == 40));
		if(mode != "Off")
			PickLock(name, mode);
		Hide(name);

		//The player's reset to 100% after playback starts can overwrite the inherited level unless a lock holds it.
		var start = mode == "Off" ? TestAudioApp.StartVolume.Remembered : TestAudioApp.StartVolume.FullNotWaited;
		var third = Later(TestAudioApp.Start(exe, volume: start));
		Assert.AreEqual(40, Audio.WaitFor(() => third.Volume, 40, 5000), "The third session did not join the hidden app");
		Assert.IsFalse(HasVisibleRow(name));
		Assert.AreEqual("Hidden apps (1)", Header()?.Name);

		Audio.SetSessionVolume(first.Process.Id, 25);
		Audio.SetSessionVolume(second.Process.Id, 65);
		Audio.SetSessionVolume(third.Process.Id, 45);
		int[] expected = mode == "Off" ? [25, 65, 45] : [40, 40, 40];
		bool VolumesMatch() => first.Volume == expected[0] && second.Volume == expected[1] && third.Volume == expected[2];
		Assert.IsTrue(Eventually(VolumesMatch, 5000), "Unexpected session volumes while hidden");
		Assert.IsFalse(HasVisibleRow(name));

		RestoreOnlyRunningApp(name);
		Assert.AreEqual(mode, LockMode(LockBar(name)));
		Assert.IsTrue(Eventually(() =>
		{
			var sliders = Sliders(name);
			return sliders.Length == 4 && SliderValue(sliders[0]) == expected.Max()
				&& sliders.Skip(1).Select(SliderValue).Order().SequenceEqual(expected.Order());
		}), "The restored row must show the loudest volume and all three session volumes");
		Assert.IsTrue(VolumesMatch(), "Restoring the row changed a session's volume");

		Audio.SetSessionVolume(third.Process.Id, 80);
		int expectedThird = mode == "Off" ? 80 : 40;
		Assert.AreEqual(expectedThird, Audio.WaitFor(() => third.Volume, expectedThird, 5000));
		Assert.AreEqual(expected[0], first.Volume);
		Assert.AreEqual(expected[1], second.Volume);
	}

	private AutomationElement[] Sliders(string name)
		=> Row(name).FindAllDescendants(cf => cf.ByControlType(ControlType.Slider).And(cf.ByName(name)));

	private static int SliderValue(AutomationElement slider) => (int)Math.Round(slider.Patterns.RangeValue.Pattern.Value.Value);

	[TestMethod]
	[TestCategory("Audio")]
	public void HidingAndRestoringKeepsOtherRowsExpanded()
	{
		var player = Later(TestAudioApp.Start("VolumeyUiExpanded"));
		StartMixer();
		string sounds = SystemSoundsName();
		SetOpen(sounds, true);
		Hide(player.DisplayName);
		Assert.AreEqual(ToggleState.On, ExpandButton(sounds).Patterns.Toggle.Pattern.ToggleState.Value);
		RestoreOnlyRunningApp(player.DisplayName);
		Assert.AreEqual(ToggleState.On, ExpandButton(sounds).Patterns.Toggle.Pattern.ToggleState.Value);
	}

	[TestMethod]
	public void RestoringOneOfTwoClosedAppsKeepsTheListOpen()
	{
		const string first = "Hidden Alpha";
		const string second = "Hidden Beta";
		StartMixer(new JsonObject { ["General"] = new JsonObject { ["HiddenApps"] = new JsonArray(first, second) } });
		OpenList();
		Unhide(second, first);
		Assert.IsTrue(Eventually(() => Header()?.Name == "Hidden apps (1)"));
		Assert.IsNotNull(FindFlyoutElement("HiddenAppsList"), "The list closed after the first restore");
		Unhide(first);
	}

	[TestMethod]
	public void ClickingTheHiddenAppsButtonAgainDismissesTheList()
	{
		StartMixer(new JsonObject { ["General"] = new JsonObject { ["HiddenApps"] = new JsonArray("Hidden Alpha") } });
		App.Mixer.SetForeground();
		var header = Header();
		Assert.IsNotNull(header);
		var point = header.GetClickablePoint();
		Assert.AreEqual(App.ProcessId, App.Automation.FromPoint(point).Properties.ProcessId.Value);
		Mouse.Click(point);
		FlyoutElement("HiddenAppsList");
		Assert.AreEqual(App.ProcessId, App.Automation.FromPoint(point).Properties.ProcessId.Value);
		Mouse.Click(point);
		Assert.IsTrue(Eventually(() => FindFlyoutElement("HiddenAppsList") == null));
		Assert.IsNotNull(Header());
	}

	[TestMethod]
	public void ArrowsScrollTheHiddenListAndEscapeDismissesIt()
	{
		var names = new JsonArray();
		for(int i = 0; i < 15; i++)
			names.Add($"Hidden {i}");
		StartMixer(new JsonObject { ["General"] = new JsonObject { ["HiddenApps"] = names } });
		App.Mixer.SetForeground();
		OpenList();
		var viewer = FlyoutElement("HiddenAppsScrollViewer");
		var scroll = viewer.Patterns.Scroll.Pattern;
		Assert.IsTrue(Eventually(() => scroll.VerticallyScrollable.Value));
		Keyboard.Type(VirtualKeyShort.DOWN);
		Assert.IsTrue(Eventually(() => scroll.VerticalScrollPercent.Value > 0));
		Keyboard.Type(VirtualKeyShort.UP);
		Assert.IsTrue(Eventually(() => scroll.VerticalScrollPercent.Value == 0));
		Keyboard.Type(VirtualKeyShort.ESCAPE);
		Assert.IsTrue(Eventually(() => FindFlyoutElement("HiddenAppsScrollViewer") == null));
		Assert.IsNotNull(Header());
	}

	private AutomationElement? Header() => App.Mixer.FindFirstDescendant(cf => cf.ByAutomationId("HiddenAppsButton"));

	//A collapsed row can still have an automation peer, but takes no space in the mixer.
	private bool HasVisibleRow(string name) => FindRow(name)?.BoundingRectangle.Height > 0;

	private void Hide(string name)
	{
		SetOpen(name, true);
		var row = Row(name);
		var hide = Retry.WhileNull(() => row.FindFirstDescendant(cf => cf.ByAutomationId("HideAppButton")), TimeSpan.FromSeconds(5)).Result;
		Assert.IsNotNull(hide);
		hide.AsButton().Invoke();
		Assert.IsTrue(Eventually(() => !HasVisibleRow(name) && Header()?.Name == "Hidden apps (1)"));
	}

	private void OpenList()
	{
		App.Mixer.SetForeground();
		var header = Header();
		Assert.IsNotNull(header, "No hidden apps button");
		header.AsButton().Invoke();
	}

	private AutomationElement? FindFlyoutElement(string id)
		=> App.Automation.GetDesktop().FindAllChildren(cf => cf.ByProcessId(App.ProcessId))
			.Select(window => window.FindFirstDescendant(cf => cf.ByAutomationId(id)))
			.FirstOrDefault(element => element != null);

	private AutomationElement FlyoutElement(string id)
		=> Retry.WhileNull(() => FindFlyoutElement(id), TimeSpan.FromSeconds(5)).Result
		   ?? throw new AssertFailedException($"No {id} in the hidden apps list");

	private void RestoreOnlyRunningApp(string name)
	{
		OpenList();
		Unhide(name);
		Assert.IsTrue(Eventually(() => HasVisibleRow(name)));
	}

	private void Unhide(string name, params string[] remaining)
	{
		var list = FlyoutElement("HiddenAppsList");
		var entry = list.FindFirstDescendant(cf => cf.ByControlType(ControlType.DataItem).And(cf.ByName(name)));
		Assert.IsNotNull(entry, $"No hidden entry for {name}");
		var button = entry.FindFirstDescendant(cf => cf.ByAutomationId("UnhideAppButton"));
		Assert.IsNotNull(button);
		button.AsButton().Invoke();
		App.WaitForSettings(s => s["General"]?["HiddenApps"]?.AsArray()
			.Select(item => item?.GetValue<string>()).SequenceEqual(remaining) == true, $"removed {name} from the hidden list");
		if(remaining.Length == 0)
			Assert.IsTrue(Eventually(() => Header() == null && FindFlyoutElement("HiddenAppsList") == null));
	}
}
