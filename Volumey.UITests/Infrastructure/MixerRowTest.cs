using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;

namespace Volumey.UITests.Infrastructure;

public abstract class MixerRowTest : UiTest
{
	protected AutomationElement? FindRow(string app)
		=> App.Mixer.FindFirstDescendant(cf => cf.ByControlType(ControlType.DataItem).And(cf.ByName(app)));

	protected AutomationElement Row(string app)
		=> Retry.WhileNull(() => FindRow(app), TimeSpan.FromSeconds(10)).Result ?? throw new AssertFailedException($"No row for {app} in the mixer");

	protected string SystemSoundsName()
	{
		//named in the Windows display language, which the app saves once it has read the System Sounds' session
		string? SavedName() => App.ReadSettings()["General"]?["SystemSoundsName"]?.GetValue<string>();
		if(!Eventually(() => SavedName() is { } name && FindRow(name) != null, 5000))
			Assert.Inconclusive("No System Sounds row on the default device");
		return SavedName() ?? throw new AssertFailedException("The System Sounds' name is gone from the settings");
	}

	protected AutomationElement ExpandButton(string app)
		=> Row(app).FindFirstDescendant(cf => cf.ByControlType(ControlType.Button).And(cf.ByName(app)))
		   ?? throw new AssertFailedException($"No expand button for {app}");

	protected void SetOpen(string app, bool open)
	{
		var toggle = ExpandButton(app).Patterns.Toggle.Pattern;
		if((toggle.ToggleState.Value == ToggleState.On) != open)
			toggle.Toggle();
	}

	protected AutomationElement? FindLockBar(string app) => Row(app).FindFirstDescendant(cf => cf.ByAutomationId("AppVolumeLockBar"));

	protected AutomationElement LockBar(string app)
	{
		SetOpen(app, true);
		return Retry.WhileNull(() => FindLockBar(app), TimeSpan.FromSeconds(5)).Result
		       ?? throw new AssertFailedException($"Opening {app} showed no lock bar");
	}

	protected static string? LockMode(AutomationElement bar) => bar.Patterns.Selection.Pattern.Selection.Value.FirstOrDefault()?.Name;

	protected void PickLock(string app, string mode)
	{
		var bar = LockBar(app);
		var part = bar.FindFirstDescendant(cf => cf.ByControlType(ControlType.ListItem).And(cf.ByName(mode)))
		           ?? throw new AssertFailedException($"The lock bar has no {mode}");
		part.Patterns.SelectionItem.Pattern.Select();
		Assert.IsTrue(Eventually(() => LockMode(bar) == mode), $"the lock bar shows {LockMode(bar)}, not {mode}");
	}

	protected AutomationElement Slider(string app)
		=> Retry.WhileNull(() => Row(app).FindFirstDescendant(cf => cf.ByControlType(ControlType.Slider).And(cf.ByName(app))),
			   TimeSpan.FromSeconds(5)).Result
		   ?? throw new AssertFailedException($"No slider for {app}");
}
