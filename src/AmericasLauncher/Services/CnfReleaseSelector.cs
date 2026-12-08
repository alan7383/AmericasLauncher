// SPDX-License-Identifier: GPL-2.0-only
using System.Globalization;
using System.Text.RegularExpressions;

namespace AmericasLauncher.Services;

public sealed record CnfReleaseInfo(
    string Tag,
    bool IsPrerelease,
    DateTimeOffset? PublishedAt,
    string DownloadUrl,
    string? UpdateUrl);

public sealed record CnfReleaseSelection(
    CnfReleaseInfo Selected,
    bool IsUpdateAvailable);

/// <summary>
/// Picks the target release for Community CNF-Larp and Larp-AMD and decides whether it is newer than
/// the installed tag, so an installed prerelease (such as a release candidate or Windows AMD test build)
/// is never offered an older stable release as an update.
/// </summary>
public static partial class CnfReleaseSelector
{
    private static readonly string[] PreTokens = ["rc", "alpha", "beta", "pre", "test", "preview", "dev"];

    [GeneratedRegex(@"^([A-Za-z]+-)?[vV]?(\d+(?:\.\d+)*)(?:-(.+))?$")]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"^([A-Za-z]+)(\d+)$")]
    private static partial Regex AlphaNumPattern();

    private sealed record ParsedTag(string Prefix, int[] Core, string[] Suffix)
    {
        public bool IsDateLike => Core.Length > 0 && Core[0] >= 2000;
    }

    public static CnfReleaseSelection? SelectLatest(
        IReadOnlyList<CnfReleaseInfo> downloadableReleases,
        string? installedTag,
        IReadOnlyList<CnfReleaseInfo>? allReleases = null)
    {
        if (downloadableReleases.Count == 0) return null;

        var installed = (installedTag ?? "").Trim();
        var lookup = allReleases ?? downloadableReleases;
        var installedRelease = string.IsNullOrEmpty(installed)
            ? null
            : lookup.FirstOrDefault(r => string.Equals(r.Tag, installed, StringComparison.OrdinalIgnoreCase));

        var installedIsPre = !string.IsNullOrEmpty(installed)
            && !string.Equals(installed, "manual", StringComparison.OrdinalIgnoreCase)
            && (installedRelease?.IsPrerelease ?? HasPrereleaseSuffix(installed));

        CnfReleaseInfo? bestStable = null;
        CnfReleaseInfo? bestAny = null;
        foreach (var release in downloadableReleases)
        {
            if (bestAny == null || CompareReleases(release, bestAny) > 0)
                bestAny = release;
            if (!release.IsPrerelease && (bestStable == null || CompareReleases(release, bestStable) > 0))
                bestStable = release;
        }

        if (bestAny == null) return null;

        CnfReleaseInfo chosen;
        if (!installedIsPre)
        {
            // Stable or fresh install: take the newest stable release; fall back to prereleases only when no stable zip exists.
            chosen = bestStable ?? bestAny;
        }
        else
        {
            // Already on a prerelease: graduate to stable once a stable release reaches or passes the newest prerelease;
            // otherwise follow newer prereleases instead of offering an older stable build.
            chosen = bestStable != null && CompareReleases(bestStable, bestAny) >= 0
                ? bestStable
                : bestAny;
        }

        var isUpdate = IsUpdateAvailable(installed, chosen, installedRelease);
        return new CnfReleaseSelection(chosen, isUpdate);
    }

    public static bool IsUpdateAvailable(
        string? installedTag,
        CnfReleaseInfo candidate,
        CnfReleaseInfo? installedRelease = null)
    {
        var installed = (installedTag ?? "").Trim();
        if (string.IsNullOrEmpty(installed)) return false;
        if (string.Equals(installed, candidate.Tag, StringComparison.OrdinalIgnoreCase)) return false;
        if (string.Equals(installed, "manual", StringComparison.OrdinalIgnoreCase)) return true;

        var installedInfo = installedRelease
            ?? new CnfReleaseInfo(installed, HasPrereleaseSuffix(installed), null, "", null);

        var cmp = CompareReleases(candidate, installedInfo, out var comparable);
        if (!comparable) return true;
        if (cmp != 0) return cmp > 0;
        return installedInfo.IsPrerelease && !candidate.IsPrerelease;
    }

    public static int CompareReleases(CnfReleaseInfo a, CnfReleaseInfo b) =>
        CompareReleases(a, b, out _);

    private static int CompareReleases(CnfReleaseInfo a, CnfReleaseInfo b, out bool comparable)
    {
        if (string.Equals(a.Tag, b.Tag, StringComparison.OrdinalIgnoreCase))
        {
            comparable = true;
            return 0;
        }

        var pa = ParseTag(a.Tag);
        var pb = ParseTag(b.Tag);
        if (pa != null && pb != null && AreComparable(pa, pb))
        {
            comparable = true;
            var core = CompareNumbers(pa.Core, pb.Core);
            if (core != 0) return core;

            var suffix = CompareSuffix(pa.Suffix, pb.Suffix);
            if (suffix != 0) return suffix;

            if (a.IsPrerelease != b.IsPrerelease)
                return a.IsPrerelease ? -1 : 1;

            return 0;
        }

        if (a.PublishedAt.HasValue && b.PublishedAt.HasValue)
        {
            comparable = true;
            return a.PublishedAt.Value.CompareTo(b.PublishedAt.Value);
        }

        comparable = false;
        return 0;
    }

    public static bool HasPrereleaseSuffix(string? tag)
    {
        var parsed = ParseTag(tag);
        if (parsed == null || parsed.Suffix.Length == 0) return false;
        return parsed.Suffix.Any(token =>
            IsPreToken(token)
            || string.Equals(token, "amd", StringComparison.OrdinalIgnoreCase)
            || string.Equals(token, "linux", StringComparison.OrdinalIgnoreCase));
    }

    private static ParsedTag? ParseTag(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var match = TagPattern().Match(tag.Trim());
        if (!match.Success) return null;

        var prefix = match.Groups[1].Success ? match.Groups[1].Value.TrimEnd('-').ToLowerInvariant() : "";
        var parts = match.Groups[2].Value.Split('.');
        var core = new int[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out core[i]))
                return null;
        }

        var suffix = match.Groups[3].Success
            ? match.Groups[3].Value.Split(['-', '.'], StringSplitOptions.RemoveEmptyEntries)
            : [];

        return new ParsedTag(prefix, core, suffix);
    }

    private static bool AreComparable(ParsedTag a, ParsedTag b) =>
        string.Equals(a.Prefix, b.Prefix, StringComparison.OrdinalIgnoreCase)
        && a.IsDateLike == b.IsDateLike;

    private static int CompareNumbers(int[] a, int[] b)
    {
        var len = Math.Max(a.Length, b.Length);
        for (var i = 0; i < len; i++)
        {
            var x = i < a.Length ? a[i] : 0;
            var y = i < b.Length ? b[i] : 0;
            if (x != y) return x.CompareTo(y);
        }
        return 0;
    }

    private static int CompareSuffix(string[] a, string[] b)
    {
        if (a.Length == 0 && b.Length == 0) return 0;
        if (a.Length == 0) return 1;
        if (b.Length == 0) return -1;

        var min = Math.Min(a.Length, b.Length);
        for (var i = 0; i < min; i++)
        {
            var cmp = CompareToken(a[i], b[i]);
            if (cmp != 0) return cmp;
        }

        if (a.Length == b.Length) return 0;

        var extra = a.Length > b.Length ? a[min] : b[min];
        var extraIsPre = IsPreToken(extra);
        return a.Length > b.Length
            ? (extraIsPre ? -1 : 1)
            : (extraIsPre ? 1 : -1);
    }

    private static int CompareToken(string a, string b)
    {
        if (int.TryParse(a, NumberStyles.None, CultureInfo.InvariantCulture, out var na)
            && int.TryParse(b, NumberStyles.None, CultureInfo.InvariantCulture, out var nb))
            return na.CompareTo(nb);

        var ma = AlphaNumPattern().Match(a);
        var mb = AlphaNumPattern().Match(b);
        if (ma.Success && mb.Success
            && string.Equals(ma.Groups[1].Value, mb.Groups[1].Value, StringComparison.OrdinalIgnoreCase)
            && int.TryParse(ma.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var da)
            && int.TryParse(mb.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var db))
            return da.CompareTo(db);

        return StringComparer.OrdinalIgnoreCase.Compare(a, b);
    }

    private static bool IsPreToken(string token)
    {
        foreach (var marker in PreTokens)
        {
            if (string.Equals(token, marker, StringComparison.OrdinalIgnoreCase))
                return true;
            if (token.StartsWith(marker, StringComparison.OrdinalIgnoreCase)
                && token.Length > marker.Length
                && char.IsDigit(token[marker.Length]))
                return true;
        }
        return false;
    }
}
