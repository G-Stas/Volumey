using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using Volumey.UITests.Infrastructure;

namespace Volumey.UITests;

/// <summary>
/// The Media keys page: one hotkey per media key, changed in place and cleared with the X button
/// </summary>
[TestClass]
public class MediaKeysTests : UiTest
{
	private const string PlayPause = "Play / pause";
	private const string Next = "Next track";

	private void OpenPage(bool shareKeys = false)
	{
		StartApp(shareKeys ? new JsonObject { ["Hotkeys"] = new JsonObject { ["BlockInSystem"] = false } } : null);
		Settings.Open("NavMediaKeys", "MediaKeyList");
	}

	/// <summary>A media key's hotkey box (named after the key)</summary>
	private AutomationElement Box(string key)
		=> Settings.Find("MediaKeyList").FindFirstDescendant(cf => cf.ByControlType(ControlType.Edit).And(cf.ByName(key)))
		   ?? throw new InvalidOperationException("No hotkey box for " + key);

	private static JsonNode? Saved(JsonNode settings, string systemKey)
		=> settings["Hotkeys"]?["System"]?.AsArray().FirstOrDefault(e => e?["SystemKey"]?.GetValue<string>() == systemKey)?["Replacement"];

	[TestMethod]
	public void AMediaKeyHotkeyIsSetChangedAndCleared()
	{
		OpenPage();
		var first = Combo.F(15);
		var second = Combo.F(16);

		Settings.TypeHotkey(Box(PlayPause), first);
		App.WaitForSettings(s => IsHotkey(Saved(s, "MediaPlayPause"), first), "play/pause saved");
		Assert.IsTrue(first.IsHeldByAnotherApp(), "the hotkey isn't registered");

		Settings.TypeHotkey(Box(PlayPause), second);
		App.WaitForSettings(s => IsHotkey(Saved(s, "MediaPlayPause"), second), "play/pause changed");
		Assert.IsTrue(second.IsHeldByAnotherApp(), "the new hotkey isn't registered");
		Assert.IsFalse(first.IsHeldByAnotherApp(), "the old hotkey is still registered");

		var clear = Settings.Find("MediaKeyList").FindFirstDescendant(cf => cf.ByName("Clear the hotkey for " + PlayPause))
		            ?? throw new InvalidOperationException("No clear button");
		clear.AsButton().Invoke();
		App.WaitForSettings(s => Saved(s, "MediaPlayPause") == null, "play/pause cleared");
		Assert.IsFalse(second.IsHeldByAnotherApp(), "a cleared hotkey is still registered");
	}

	[TestMethod]
	[DataRow(false, false)]
	[DataRow(false, true)]
	[DataRow(true, false)]
	public void SharedMediaShortcutShowsItsOtherUseUntilFocusLeaves(bool shareKeys, bool releaseModifiersFirst)
	{
		OpenPage(shareKeys);
		var combo = Combo.F(17);
		Settings.TypeHotkey(Box(PlayPause), combo);
		App.WaitForSettings(s => IsHotkey(Saved(s, "MediaPlayPause"), combo), "play/pause saved");

		var box = Box(Next);
		Settings.RecordHotkey(box, combo, releaseModifiersFirst);

		const string note = "Also used by Media keys.";
		Assert.IsTrue(Settings.BoxSays(box, note), "missing sharing note");
		App.WaitForSettings(s => IsHotkey(Saved(s, "MediaNextTrack"), combo), "next track saved");
		combo.Press();
		Assert.IsTrue(Settings.BoxSays(box, note), "repeat cleared the sharing note");
		Settings.LeaveBox();
		Assert.IsTrue(Eventually(() => !Settings.BoxSays(box, note, 100)), "note stayed after focus left");

		using var catcher = new MediaKeyCatcher();
		combo.Press();
		Assert.IsTrue(catcher.WaitFor(MediaKeyCatcher.PlayPause));
		Assert.IsTrue(catcher.WaitFor(MediaKeyCatcher.NextTrack));
	}

	[TestMethod]
	public void MediaKeyCanReuseAClosedAppsShortcut()
	{
		var shared = Combo.F(19);
		StartApp(new JsonObject
		{
			["Hotkeys"] = new JsonObject
			{
				["Apps"] = new JsonArray(new JsonObject { ["ProcessName"] = "ClosedPlayer", ["VolumeUp"] = HotkeyJson(shared) })
			}
		});
		Settings.Open("NavMediaKeys", "MediaKeyList");
		var box = Box(Next);
		Settings.RecordHotkey(box, shared);
		Assert.IsTrue(Settings.BoxSays(box, "Also used by ClosedPlayer."));
		App.WaitForSettings(s => IsHotkey(Saved(s, "MediaNextTrack"), shared), "shared media key saved");
		Settings.LeaveBox();
	}

	[TestMethod]
	public void EachHotkeySendsItsMediaKey() => SendsEachMediaKey(shareKeys: false);

	[TestMethod]
	public void InSharedModeEachHotkeySendsItsMediaKey() => SendsEachMediaKey(shareKeys: true);

	private void SendsEachMediaKey(bool shareKeys)
	{
		//WPF's key names, as saved
		var keys = new (string Name, Combo Combo, int VirtualKey)[]
		{
			("MediaPlayPause", Combo.F(13), MediaKeyCatcher.PlayPause),
			("MediaPreviousTrack", Combo.F(14), MediaKeyCatcher.PreviousTrack),
			("MediaNextTrack", Combo.F(15), MediaKeyCatcher.NextTrack),
			("MediaStop", Combo.F(16), MediaKeyCatcher.Stop)
		};
		StartApp(new JsonObject
		{
			["Hotkeys"] = new JsonObject
			{
				["BlockInSystem"] = !shareKeys,
				["System"] = new JsonArray(keys.Select(k => (JsonNode)new JsonObject { ["SystemKey"] = k.Name, ["Replacement"] = HotkeyJson(k.Combo) }).ToArray())
			}
		});
		//a hook can't be checked from outside: in shared mode the presses below show that it works
		if(shareKeys)
			Thread.Sleep(1000);
		else
			Assert.IsTrue(Eventually(() => keys.All(k => k.Combo.IsHeldByAnotherApp())), "the saved media key hotkeys aren't registered");

		//caught and swallowed before any player gets them
		using var catcher = new MediaKeyCatcher();
		foreach(var key in keys)
		{
			key.Combo.Press();
			Assert.IsTrue(catcher.WaitFor(key.VirtualKey), $"{key.Combo} didn't send {key.Name}");
		}
	}

	[TestMethod]
	public void SavedMediaKeyHotkeysAreRegisteredAndShownAfterARestart()
	{
		OpenPage();
		var combo = Combo.F(19);
		Settings.TypeHotkey(Box(Next), combo);
		App.WaitForSettings(s => IsHotkey(Saved(s, "MediaNextTrack"), combo), "next track saved");

		Restart();
		Settings.Open("NavMediaKeys", "MediaKeyList");

		Assert.IsTrue(combo.IsHeldByAnotherApp(), "the hotkey isn't registered after the restart");
		Assert.IsFalse(string.IsNullOrEmpty(Box(Next).AsTextBox().Text), "the box is empty after the restart");
	}
}
