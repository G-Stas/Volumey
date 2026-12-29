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
		AutomationElement? Row() => App.Mixer.FindFirstDescendant(cf => cf.ByControlType(ControlType.DataItem).And(cf.ByName(name)));
		AutomationElement? Header() => App.Mixer.FindFirstDescendant(cf => cf.ByAutomationId("HiddenAppsButton"));
		var row = Retry.WhileNull(Row, TimeSpan.FromSeconds(10)).Result ?? throw new AssertFailedException("No test app row");
		var expand = row.FindFirstDescendant(cf => cf.ByControlType(ControlType.Button).And(cf.ByName(name)));
		Assert.IsNotNull(expand);
		expand.Patterns.Toggle.Pattern.Toggle();
		var hide = Retry.WhileNull(() => row.FindFirstDescendant(cf => cf.ByAutomationId("HideAppButton")), TimeSpan.FromSeconds(5)).Result;
		Assert.IsNotNull(hide);
		hide.AsButton().Invoke();
		Assert.IsTrue(Eventually(() => Row() == null && Header()?.Name == "Hidden apps (1)"));
		App.WaitForSettings(s => s["General"]?["HiddenApps"]?.AsArray().FirstOrDefault()?.GetValue<string>() == name, "hidden app name");
		App.Restart();
		Assert.IsTrue(Eventually(() => Header() != null));
		Assert.IsNull(Row());
		Header()!.AsButton().Invoke();
		var unhide = Retry.WhileNull(() => App.Automation.GetDesktop().FindAllChildren(cf => cf.ByProcessId(App.ProcessId))
			.Select(window => window.FindFirstDescendant(cf => cf.ByAutomationId("UnhideAppButton")))
			.FirstOrDefault(button => button != null), TimeSpan.FromSeconds(5)).Result;
		Assert.IsNotNull(unhide, "The flyout has no Unhide button");
		unhide.AsButton().Invoke();
		Assert.IsTrue(Eventually(() => Header() == null && Row() != null));
		App.WaitForSettings(s => s["General"]?["HiddenApps"]?.AsArray().Count == 0, "empty hidden list");
	}
}
