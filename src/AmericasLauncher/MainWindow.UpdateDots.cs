// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using AmericasLauncher.Models;

namespace AmericasLauncher;

// Yellow "update available" dots: next to the Launch and CNF pages in the sidebar, and next to each CNF runner card.
public partial class MainWindow
{
    private readonly Dictionary<CnfRunner, string?> _cnfLatestByRunner = new();
    private readonly Dictionary<CnfRunner, bool> _cnfHasUpdateByRunner = new();

    private static string CnfFolderFor(CnfRunner runner) => runner switch
    {
        CnfRunner.Community => CnfCommunityFolder,
        CnfRunner.Amd => CnfAmdFolder,
        _ => string.IsNullOrWhiteSpace(CnfFolderOverride) ? CnfDefaultFolder : CnfFolderOverride,
    };

    private string CnfTagFor(CnfRunner runner) => runner switch
    {
        CnfRunner.Community => _config.CnfCommunityTag,
        CnfRunner.Amd => _config.CnfAmdTag,
        _ => _config.CnfTag,
    };

    private static bool CnfFilesPresentIn(string folder) => Directory.Exists(folder)
        && File.Exists(Path.Combine(folder, "bin", "larp.exe"))
        && (File.Exists(Path.Combine(folder, "series-s.cmd")) || File.Exists(Path.Combine(folder, "series-x.cmd")));

    private bool CnfHasUpdate(CnfRunner runner)
    {
        var latest = _cnfLatestByRunner.GetValueOrDefault(runner);
        var installed = CnfTagFor(runner);
        return latest != null && !string.IsNullOrEmpty(installed)
            && _cnfHasUpdateByRunner.GetValueOrDefault(runner)
            && !string.Equals(installed, latest, StringComparison.OrdinalIgnoreCase)
            && CnfFilesPresentIn(CnfFolderFor(runner));
    }

    /// <summary>Asks GitHub for the newest release of each installed CNF runner (Original, Larpcity, Larp-AMD).</summary>
    private async Task CheckCnfUpdatesAsync()
    {
        if (_cnfBusy || _cnfRunning) return;
        _cnfBusy = true;
        var saved = CnfActive;
        try
        {
            foreach (var runner in new[] { CnfRunner.Original, CnfRunner.Community, CnfRunner.Amd })
            {
                CnfActive = runner;   // the fetch helpers work on the active runner
                _cnfLatestTag = null;
                _cnfLatestUrl = null;
                _cnfLatestUpdateUrl = null;
                _cnfLatestIsNewer = false;
                if (!CnfFilesPresentIn(CnfFolderFor(runner)))
                {
                    _cnfLatestByRunner[runner] = null;
                    _cnfHasUpdateByRunner[runner] = false;
                    continue;
                }
                var ok = await (runner == CnfRunner.Original ? CnfFetchLatestAsync() : CommunityFetchLatestAsync());
                _cnfLatestByRunner[runner] = ok ? _cnfLatestTag : null;
                _cnfHasUpdateByRunner[runner] = ok && _cnfLatestIsNewer;
            }
        }
        finally
        {
            CnfActive = saved;
            _cnfLatestTag = null;
            _cnfLatestUrl = null;
            _cnfLatestUpdateUrl = null;
            _cnfLatestIsNewer = false;
            _cnfNote = null;   // the error text of a failed check is not shown on the page
            _cnfBusy = false;
            UpdateCnfState();
            RefreshUpdateDots();
        }
    }

    /// <summary>Shows or hides the yellow dots from the current update state.</summary>
    private void RefreshUpdateDots()
    {
        if (CnfCardOriginalDot == null || LaunchNavDot == null || CnfNavDot == null) return;
        static Visibility Show(bool on) => on ? Visibility.Visible : Visibility.Collapsed;

        var original = CnfHasUpdate(CnfRunner.Original);
        var community = CnfHasUpdate(CnfRunner.Community);
        var amd = CnfHasUpdate(CnfRunner.Amd);
        CnfCardOriginalDot.Visibility = Show(original);
        CnfCardCommunityDot.Visibility = Show(community);
        CnfCardAmdDot.Visibility = Show(amd);
        CnfNavDot.Visibility = Show(original || community || amd);
        LaunchNavDot.Visibility = Show(_launchProfiles.Any(p => p.HealthState == RunnerHealthState.UpdateAvailable));
    }
}
