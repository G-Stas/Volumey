using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Volumey.UITests.Infrastructure;

namespace Volumey.UITests;

[TestClass]
public class HiddenAppsTests : UiTest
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
		Hide(name, Expand(name));
		App.WaitForSettings(s => s["General"]?["HiddenApps"]?.AsArray().FirstOrDefault()?.GetValue<string>() == name, "hidden app name");
		App.Restart();
		Assert.IsTrue(Eventually(() => Header() != null));
		Assert.IsNull(Row(name));
		Unhide(name);
		App.WaitForSettings(s => s["General"]?["HiddenApps"]?.AsArray().Count == 0, "empty hidden list");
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
		var row = Expand(name);
		var slider = row.FindFirstDescendant(cf => cf.ByControlType(ControlType.Slider).And(cf.ByName(name)));
		Assert.IsNotNull(slider);
		slider.Patterns.RangeValue.Pattern.SetValue(40);
		Assert.AreEqual(40, Audio.WaitFor(() => player.Volume, 40));

		var bar = LockBar(row);
		var choice = bar.FindFirstDescendant(cf => cf.ByControlType(ControlType.ListItem).And(cf.ByName(mode)));
		Assert.IsNotNull(choice);
		choice.Patterns.SelectionItem.Pattern.Select();
		Assert.IsTrue(Eventually(() => SelectedMode(bar) == mode && !slider.IsEnabled));
		Hide(name, row);

		Audio.SetSessionVolume(player.Process.Id, 80);
		Assert.AreEqual(40, Audio.WaitFor(() => player.Volume, 40, 5000), "The hidden app lost its volume lock");
		Assert.IsNull(Row(name), "An external volume change revealed the hidden app");

		Unhide(name);
		Audio.SetSessionVolume(player.Process.Id, 20);
		Assert.AreEqual(40, Audio.WaitFor(() => player.Volume, 40, 5000), "The restored app lost its volume lock");
		App.WaitForSettings(s => s["General"]?["HiddenApps"]?.AsArray().Count == 0, "empty hidden list");
		var saved = App.ReadSettings()["General"]?["LockedAppVolumes"]?.AsArray()
			.FirstOrDefault(entry => entry?["AppName"]?.GetValue<string>() == name);
		if(mode == "Always")
			Assert.AreEqual(40, saved?["Volume"]?.GetValue<int>(), "Restoring the row lost the persistent lock");
		else
			Assert.IsNull(saved, "Restoring the row made a temporary lock persistent");
	}

	private static AutomationElement LockBar(AutomationElement row)
		=> Retry.WhileNull(() => row.FindFirstDescendant(cf => cf.ByAutomationId("AppVolumeLockBar")), TimeSpan.FromSeconds(5)).Result
		   ?? throw new AssertFailedException("No volume lock bar in the expanded row");

	private static string? SelectedMode(AutomationElement bar)
		=> bar.Patterns.Selection.Pattern.Selection.Value.FirstOrDefault()?.Name;

	private AutomationElement? Row(string name)
		=> App.Mixer.FindFirstDescendant(cf => cf.ByControlType(ControlType.DataItem).And(cf.ByName(name)));

	private AutomationElement? Header() => App.Mixer.FindFirstDescendant(cf => cf.ByAutomationId("HiddenAppsButton"));

	private AutomationElement Expand(string name)
	{
		var row = Retry.WhileNull(() => Row(name), TimeSpan.FromSeconds(10)).Result ?? throw new AssertFailedException("No test app row");
		var expand = row.FindFirstDescendant(cf => cf.ByControlType(ControlType.Button).And(cf.ByName(name)));
		Assert.IsNotNull(expand);
		var toggle = expand.Patterns.Toggle.Pattern;
		if(toggle.ToggleState.Value != ToggleState.On)
			toggle.Toggle();
		return row;
	}

	private void Hide(string name, AutomationElement row)
	{
		var hide = Retry.WhileNull(() => row.FindFirstDescendant(cf => cf.ByAutomationId("HideAppButton")), TimeSpan.FromSeconds(5)).Result;
		Assert.IsNotNull(hide);
		hide.AsButton().Invoke();
		Assert.IsTrue(Eventually(() => Row(name) == null && Header()?.Name == "Hidden apps (1)"));
	}

	private void Unhide(string name)
	{
		Header()!.AsButton().Invoke();
		var unhide = Retry.WhileNull(() => App.Automation.GetDesktop().FindAllChildren(cf => cf.ByProcessId(App.ProcessId))
			.Select(window => window.FindFirstDescendant(cf => cf.ByAutomationId("UnhideAppButton")))
			.FirstOrDefault(button => button != null), TimeSpan.FromSeconds(5)).Result;
		Assert.IsNotNull(unhide, "The flyout has no Unhide button");
		unhide.AsButton().Invoke();
		Assert.IsTrue(Eventually(() => Header() == null && Row(name) != null));
	}
}
