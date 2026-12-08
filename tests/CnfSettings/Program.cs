// SPDX-License-Identifier: GPL-2.0-only
using System.Text;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

static void Check(bool ok, string description)
{
    if (!ok) throw new InvalidOperationException(description);
}

const string fixture = """
    [picture]
    ; Future setting. A version the launcher has never shipped.
    ; Values: default, -1.5, +0.25, ultra quality, 6x. Takes effect at once.
    future = +0.25 ; my choice
    [untested]
    ; Detail level. A consecutive range.
    ; Values: default, -2 to 4. Takes effect at once.
    future = 1
    future = 2 # last wins
    [layer]
    ; Residency. Keep pipelines.
    ; Values: default (off), off, on. Takes effect at the next start.
    residency = default
    """;

var rows = CnfIni.Rows(fixture).ToList();
Check(rows.Count == 4, "Only assignments become rows");
var setting = rows[0].Setting!;
Check(setting.Label == "Future setting" && setting.Values.Select(c => c.Value).SequenceEqual(["default", "-1.5", "+0.25", "ultra quality", "6x"]), "Preserve tokens from a future release");
Check(rows[1].Setting!.Values.Select(c => c.Value).SequenceEqual(["default", "-2", "-1", "0", "1", "2", "3", "4"]), "Expand numeric ranges");
Check(rows[3].Setting!.Values[0] == ("default", "default (off)"), "Store the underlying default token");

var path = Path.GetTempFileName();
try
{
    var before = fixture.ReplaceLineEndings("\r\n");
    File.WriteAllText(path, before, Encoding.Unicode);
    CnfIni.Save(path, "untested", "future", "4", "2");
    Check(File.ReadAllText(path) == before.Replace("2 # last wins", "4 # last wins"), "Preserve unrelated text and update the effective duplicate");
    Check(File.ReadAllBytes(path).Take(2).SequenceEqual(Encoding.Unicode.GetPreamble()), "Preserve UTF-16 BOM");
    try { CnfIni.Save(path, "untested", "future", "3", "2"); throw new Exception("Accepted a stale edit"); } catch (IOException) { }
    CnfIni.Save(path, "picture", "added", "1", null);
    Check(CnfIni.Rows(File.ReadAllText(path)).Single(r => r.Key == "added").Section == "picture", "Insert into the intended section");
    File.Delete(path);
    CnfIni.Save(path, "", "style", "new", null);
    Check(File.ReadAllText(path) == "style = new\n", "Menu preferences use a headerless INI");
    try { CnfIni.Save(path, "", "style", "new\nx=y", "new"); throw new Exception("Accepted a multiline value"); } catch (ArgumentException) { }
    File.Delete(path);
    CnfIni.Save(path, "", "frame_rate", "40", null, StringComparison.OrdinalIgnoreCase);
    File.AppendAllText(path, "STREAM_BUDGET = 3000 ; manual override\n");
    try { CnfIni.Save(path, "", "stream_budget", "4000", null, StringComparison.OrdinalIgnoreCase); throw new Exception("Overwrote a newly added package option"); } catch (IOException) { }
    CnfIni.Save(path, "", "stream_budget", "4000", "3000", StringComparison.OrdinalIgnoreCase);
    Check(File.ReadAllText(path) == "frame_rate = 40\nSTREAM_BUDGET = 4000 ; manual override\n", "Create a missing package INI and preserve existing key spelling and comments");
}
finally { File.Delete(path); }

Check(new LarpCityHdr().Environment().Count == 0, "Defaults inherit the package environment");
var env = new LarpCityHdr(true, 1000, 180).Environment();
Check(env.Count == 3 && env["DARNER_HDR"] == "1" && env["DARNER_HDR_MAX_NITS"] == "1000" && env["DARNER_HDR_PAPER_WHITE"] == "180",
    "Pass all three HDR settings through the package's LARP_* cleanup");
Check(new LarpCityHdr(false, -1, 501).Environment().Count == 0, "Ignore invalid stored luminance values");
var autoHdr = new LarpCityHdr(Enable: true);
Check(autoHdr.Environment(false, 200).Count == 0, "SDR suppresses saved HDR overrides");
Check(autoHdr.Environment(true, 203)["DARNER_HDR_PAPER_WHITE"] == "203", "Follow Windows paper white");
Check(autoHdr.Environment(true, 550)["DARNER_HDR_PAPER_WHITE"] == "500", "Respect the runner's paper-white limit");
Check(autoHdr.Environment(true, null).Count == 1, "Missing luminance leaves the runner default");
Check(new LarpCityHdr(true, null, 180).Environment(true, 203)["DARNER_HDR_PAPER_WHITE"] == "180", "Explicit white overrides Windows");
Check(autoHdr.Environment(true, 240, 600)["DARNER_HDR_MAX_NITS"] == "600", "Pass the selected monitor peak to the runner");
Check(LarpCitySettings.ControlSwitchValue("invert_y", "true") == "1", "Read legacy switch aliases");
Check(LarpCitySettings.ControlSwitchValue("vehicle_auto_center", "delay") == "auto", "Keep the third camera mode");
Check(LarpCitySettings.IsControlSwitch("wheel_invert") && !LarpCitySettings.IsControlSwitch("sensitivity"), "Distinguish switches from numbers");
Check(!LarpCitySettings.HasBindingExample("1") && LarpCitySettings.HasBindingExample("Q, MOUSE3"), "Identify binding suggestions without guessing numeric settings");
var shared = LarpCityShaderHeap.Parse("larp.exe: profile \"My games\", shader heap 1536 MiB (0x60000000)");
Check(shared is { Profile: "My games", SizeMiB: 1536 } && shared.ApplyScope.Contains("My games") && shared.ApplyScope.Contains("Larp (shader heap)"),
    "Disclose both affected profiles and preserve a custom size");
var unassigned = LarpCityShaderHeap.Parse("larp.exe: in no profile, shader heap not set (the driver's 512 MiB)");
Check(unassigned is { Profile: null, SizeMiB: null } && unassigned.ApplyScope.Contains("assigns larp.exe"), "Show the target profile before the first assignment");
var dedicated = LarpCityShaderHeap.Parse("larp.exe: profile \"Larp (shader heap)\", shader heap not set (the driver's 512 MiB)");
Check(dedicated is { Profile: "Larp (shader heap)", SizeMiB: null } && dedicated.ApplyScope.Contains("every application"), "Existing profile can inherit the driver default");
Check(LarpCityShaderHeap.Parse("larp.exe: unknown target, shader heap 1024 MiB (0x40000000)") == null, "Require a recognized profile target before enabling Apply");
Check(LarpCityBindings.Actions.Length == 45, "Include 40 F10 actions and five additional INI bindings");
var throttle = LarpCityBindings.Actions.Single(a => a.Key == "flight_throttle_up");
var jump = LarpCityBindings.Actions.Single(a => a.Key == "sprint");
var dpadUp = LarpCityBindings.Actions.Single(a => a.Key == "dpad_up");
Check(LarpCityBindings.SupportsAlternatives(dpadUp.Key) && !LarpCityBindings.SupportsAlternatives("handbrake"), "Offer alternatives for actions that read a list");
Check(LarpCityBindings.AddAlternative("UP", "T") == "UP, T" && LarpCityBindings.AddAlternative("UP, T", "MOUSE5") == "UP, T, MOUSE5", "Append independent keyboard and mouse bindings");
Check(LarpCityBindings.AddAlternative("ARROW_UP, T", "UP") == "ARROW_UP, T" && LarpCityBindings.AddAlternative("0x54", "T") == "0x54", "Recognize aliases for an already-bound key");
Check(LarpCityBindings.AddAlternative("unbound", "UP") == "UP" && LarpCityBindings.AddAlternative("", "T") == "T", "Add the first key to an unbound action");
Check(jump.Label == "Jump / Confirm (A)", "Display the action for the Xbox button");
foreach (var keys in new[] { "0", "F12, RCTRL", "NUM+, Mouse4", "0xE2", "LBRACKET", "none" }) LarpCityBindings.Validate(keys);
try { LarpCityBindings.Validate("W, NOTAKEY"); throw new Exception("Accepted an unknown key"); } catch (ArgumentException) { }
for (int vk = 1; vk <= 255; vk++) LarpCityBindings.Validate(LarpCityBindings.Token(vk));
var controls = Path.GetTempFileName();
try
{
    LarpCityBindings ReadBindings() => new(CnfIni.Rows(File.ReadAllText(controls)));
    foreach (var (layout, expected) in new[] { ("", "classic"), ("sprint = SHIFT", "modern"), ("sprint = F9", "custom") })
    {
        File.WriteAllText(controls, $"profile = old-name\n{layout}\n");
        Check(ReadBindings().Profile == expected, $"Infer {expected} for an unrecognized profile name");
    }
    File.WriteAllText(controls, "; keep comments\r\nprofile = old-name\r\nsensitivity = 1.75\r\n");
    var initial = ReadBindings();
    var original = File.ReadAllBytes(controls);
    static void GameRunning() => throw new IOException("Runner is active");
    try { initial.Save(controls, "custom", jump, "Mouse5", GameRunning); throw new Exception("Saved a binding while blocked"); }
    catch (IOException ex) when (ex.Message == "Runner is active") { }
    try { CnfIni.Save(controls, "", "sensitivity", "2", "1.75", beforeReplace: GameRunning); throw new Exception("Saved a control while blocked"); }
    catch (IOException ex) when (ex.Message == "Runner is active") { }
    Check(File.ReadAllBytes(controls).SequenceEqual(original), "A blocked edit preserves the complete controls file");
    initial.Save(controls, "custom", dpadUp, "ARROW_UP, T");
    Check(ReadBindings().Profile == "classic", "An unchanged binding preserves the preset");
    Check(initial.Profile == "classic" && initial.Value(throttle) == "NUMADD", "Fill inherited Classic aircraft bindings");
    initial.Save(controls, "custom", jump, "Mouse5");
    var custom = ReadBindings();
    Check(custom.Profile == "custom" && custom.Value(jump) == "Mouse5" && custom.Value(throttle) == "NUMADD", "A rebind keeps the rest of the Classic layout");
    Check(initial.KeyboardDriving == null && custom.KeyboardDriving == "1", "Keep the inherited driving preference on the first rebind");
    try { initial.Save(controls, "modern"); throw new Exception("Overwrote concurrent edits"); } catch (IOException) { }
    File.AppendAllText(controls, "A = F2 ; an alias\r\n");
    Check(ReadBindings().Value(jump) == "F2", "Pad aliases take precedence like the runner");
    ReadBindings().Save(controls, "modern");
    var modern = ReadBindings();
    Check(modern.Profile == "modern" && modern.Value(jump) == "Shift" && modern.Value(throttle) == "none", "Modern resets overrides and aliases");
    var alternative = LarpCityBindings.AddAlternative(modern.Value(dpadUp).ToUpperInvariant(), "T");
    modern.Save(controls, "custom", dpadUp, alternative);
    var multi = ReadBindings();
    Check(multi.Profile == "custom" && multi.Value(dpadUp) == "UP, T" && multi.Value(jump) == modern.Value(jump), "Saving alternatives switches profile and keeps the other bindings");
    multi.Save(controls, "classic");
    Check(ReadBindings().Profile == "classic" && ReadBindings().Value(jump) == "SPACE", "Classic restores the mapped keys");
    var preserved = File.ReadAllText(controls);
    Check(preserved.Contains("sensitivity = 1.75") && preserved.Contains("; keep comments") && preserved.Contains("; an alias"), "Profiles preserve unrelated options and comments");
    var menu = LarpCityBindings.Actions.Single(a => a.Key == "menu");
    var view = LarpCityBindings.Actions.Single(a => a.Key == "view");
    File.WriteAllText(controls, "profile = custom\nmenu = ESC\nstart = F1\nview = V\nback = F2\nselect = F3\n");
    var conflicts = ReadBindings();
    Check(conflicts.Value(menu) == "ESC" && conflicts.Value(view) == "V", "Menu and View prefer canonical keys");
    conflicts.Save(controls, "custom", menu, "F1");
    ReadBindings().Save(controls, "custom", view, "F2");
    Check(ReadBindings().Value(menu) == "F1" && ReadBindings().Value(view) == "F2"
        && CnfIni.Rows(File.ReadAllText(controls)).All(r => r.Key is not ("start" or "back" or "select")), "Rebind to a shadowed alias and remove competing aliases");
    File.WriteAllText(controls, "profile = custom\nstart = F1\nselect = F3\nback = F2\n");
    Check(ReadBindings().Value(menu) == "F1" && ReadBindings().Value(view) == "F2", "Read alias-only bindings in runner order");
    File.WriteAllText(controls, "console = series-s\nstream_budget = 2000\nstream_budget = 3000\n");
    LarpCitySettings.SelectLaunchConsole(controls, false);
    Check(File.ReadAllText(controls).StartsWith("console = series-x"), "Series X overrides a saved Series S preference");
    LarpCitySettings.SelectLaunchConsole(controls, true);
    CnfIni.Update(controls, text => CnfIni.ReplaceFlatValues(text, new(StringComparer.Ordinal) { ["stream_budget"] = null }));
    Check(File.ReadAllText(controls) == "console = series-s\n", "Clear all F10 budget entries without touching the saved console");
}
finally { File.Delete(controls); }

// Release selection & prerelease update checks (#459)
static CnfReleaseInfo Rel(string tag, bool pre, string isoDate, string url = "https://example.test/full.zip", string? upd = null) =>
    new(tag, pre, DateTimeOffset.Parse(isoDate), url, upd);

var nvidiaReleases = new[]
{
    Rel("v1.2.6-rc.2", true,  "2026-12-08T16:31:10Z"),
    Rel("v1.2.6-rc.1", true,  "2026-12-08T05:44:22Z"),
    Rel("v1.2.5",      true,  "2026-12-08T01:51:53Z"),
    Rel("v1.2.5-rc.1", true,  "2026-12-07T23:01:57Z"),
    Rel("v1.2.4",      false, "2026-12-07T17:31:00Z"),
    Rel("v1.2.3",      false, "2026-12-07T04:27:31Z"),
};
var freshNvidia = CnfReleaseSelector.SelectLatest(nvidiaReleases, "", includePrereleases: false)!;
Check(freshNvidia.Selected.Tag == "v1.2.4" && !freshNvidia.IsUpdateAvailable, "Fresh NVIDIA install on Stable channel picks newest stable release");
var freshNvidiaPre = CnfReleaseSelector.SelectLatest(nvidiaReleases, "", includePrereleases: true)!;
Check(freshNvidiaPre.Selected.Tag == "v1.2.6-rc.2" && !freshNvidiaPre.IsUpdateAvailable, "Fresh NVIDIA install on Prerelease channel picks newest prerelease");
var stableNvidia = CnfReleaseSelector.SelectLatest(nvidiaReleases, "v1.2.4", includePrereleases: false)!;
Check(stableNvidia.Selected.Tag == "v1.2.4" && !stableNvidia.IsUpdateAvailable, "Stable channel stays on stable and skips prereleases");
var stableOptInPre = CnfReleaseSelector.SelectLatest(nvidiaReleases, "v1.2.4", includePrereleases: true)!;
Check(stableOptInPre.Selected.Tag == "v1.2.6-rc.2" && stableOptInPre.IsUpdateAvailable, "Switching to Prerelease channel from v1.2.4 offers v1.2.6-rc.2");
var rc2OnStable = CnfReleaseSelector.SelectLatest(nvidiaReleases, "v1.2.6-rc.2", includePrereleases: false)!;
Check(rc2OnStable.Selected.Tag == "v1.2.4" && !rc2OnStable.IsUpdateAvailable, "Installed v1.2.6-rc.2 on Stable channel is never offered older stable v1.2.4 as an update");
var rc2OnPre = CnfReleaseSelector.SelectLatest(nvidiaReleases, "v1.2.6-rc.2", includePrereleases: true)!;
Check(rc2OnPre.Selected.Tag == "v1.2.6-rc.2" && !rc2OnPre.IsUpdateAvailable, "Installed v1.2.6-rc.2 on Prerelease channel is up to date");
var rc1OnPre = CnfReleaseSelector.SelectLatest(nvidiaReleases, "v1.2.6-rc.1", includePrereleases: true)!;
Check(rc1OnPre.Selected.Tag == "v1.2.6-rc.2" && rc1OnPre.IsUpdateAvailable, "Installed v1.2.6-rc.1 on Prerelease channel is offered newer v1.2.6-rc.2");
var v125Pre = CnfReleaseSelector.SelectLatest(nvidiaReleases, "v1.2.5", includePrereleases: true)!;
Check(v125Pre.Selected.Tag == "v1.2.6-rc.2" && v125Pre.IsUpdateAvailable, "GitHub-flagged prerelease without suffix follows newer prereleases on Prerelease channel");
var graduatedStable = CnfReleaseSelector.SelectLatest([Rel("v1.2.6", false, "2026-12-09T10:00:00Z"), .. nvidiaReleases], "v1.2.6-rc.2", includePrereleases: false)!;
Check(graduatedStable.Selected.Tag == "v1.2.6" && graduatedStable.IsUpdateAvailable, "Final stable v1.2.6 upgrades v1.2.6-rc.2 on Stable channel");
var graduatedPre = CnfReleaseSelector.SelectLatest([Rel("v1.2.6", false, "2026-12-09T10:00:00Z"), .. nvidiaReleases], "v1.2.6-rc.2", includePrereleases: true)!;
Check(graduatedPre.Selected.Tag == "v1.2.6" && graduatedPre.IsUpdateAvailable, "Final stable v1.2.6 also graduates v1.2.6-rc.2 on Prerelease channel");
Check(!CnfReleaseSelector.IsUpdateAvailable("v1.2.6-rc.2", Rel("v1.2.4", false, "2026-12-07T17:31:00Z")), "Direct downgrade check rejects v1.2.4 over v1.2.6-rc.2");

var amdCommunityReleases = new[]
{
    Rel("v1.2.4-amd",   true,  "2026-12-07T17:31:23Z"),
    Rel("v1.2.3-amd.2", true,  "2026-12-07T12:42:50Z"),
    Rel("v1.2.3-amd.1", true,  "2026-12-07T08:25:20Z"),
    Rel("v1.2.3-amd",   true,  "2026-12-07T06:40:59Z"),
    Rel("v1.2.1",       false, "2026-12-07T01:32:32Z"),
};
var amd124Stable = CnfReleaseSelector.SelectLatest(amdCommunityReleases, "v1.2.4-amd", includePrereleases: false)!;
Check(amd124Stable.Selected.Tag == "v1.2.1" && !amd124Stable.IsUpdateAvailable, "Installed Windows-AMD v1.2.4-amd on Stable channel is not offered older stable v1.2.1");
var amd124Pre = CnfReleaseSelector.SelectLatest(amdCommunityReleases, "v1.2.4-amd", includePrereleases: true)!;
Check(amd124Pre.Selected.Tag == "v1.2.4-amd" && !amd124Pre.IsUpdateAvailable, "Installed Windows-AMD v1.2.4-amd on Prerelease channel is up to date");
var amd123Pre = CnfReleaseSelector.SelectLatest(amdCommunityReleases, "v1.2.3-amd.2", includePrereleases: true)!;
Check(amd123Pre.Selected.Tag == "v1.2.4-amd" && amd123Pre.IsUpdateAvailable, "Installed Windows-AMD v1.2.3-amd.2 on Prerelease channel is offered newer v1.2.4-amd");
var amd123Base = CnfReleaseSelector.SelectLatest(amdCommunityReleases.Skip(1).ToArray(), "v1.2.3-amd", includePrereleases: true)!;
Check(amd123Base.Selected.Tag == "v1.2.3-amd.2" && amd123Base.IsUpdateAvailable, "Revision suffix v1.2.3-amd.2 is newer than v1.2.3-amd");

var larpAmdReleases = new[]
{
    Rel("amd-4.6.1",              false, "2026-12-08T09:23:17Z"),
    Rel("amd-4.6",                false, "2026-12-07T19:55:07Z"),
    Rel("v2026.12.06-amd-4.5.1",  false, "2026-12-06T22:13:37Z"),
    Rel("v2026.12.06-amd-4.3-test1", true, "2026-12-06T02:21:43Z"),
};
var larpAmdCurrent = CnfReleaseSelector.SelectLatest(larpAmdReleases, "amd-4.6.1", includePrereleases: false)!;
Check(larpAmdCurrent.Selected.Tag == "amd-4.6.1" && !larpAmdCurrent.IsUpdateAvailable, "Larp-AMD amd-4.6.1 is up to date");
var larpAmdLegacy = CnfReleaseSelector.SelectLatest(larpAmdReleases, "v2026.12.06-amd-4.5.1", includePrereleases: false)!;
Check(larpAmdLegacy.Selected.Tag == "amd-4.6.1" && larpAmdLegacy.IsUpdateAvailable, "Legacy date-prefixed Larp-AMD upgrades to amd-4.6.1 via publish date");

Console.WriteLine("CNF settings checks passed.");
