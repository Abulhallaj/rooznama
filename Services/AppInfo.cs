using System.Reflection;

namespace Rooznama.Services;

public static class AppInfo
{
    public const string RepoOwner = "Abulhallaj";
    public const string RepoName = "rooznama";
    public const string RepoUrl = "https://github.com/Abulhallaj/rooznama";
    public const string IssuesUrl = RepoUrl + "/issues";
    public const string ReleasesUrl = RepoUrl + "/releases";
    public const string SupportUrl = "https://www.coffeete.ir/abulhallaj";

    // Not hard-coded: MinVer derives it from the git tags (tag v0.11.0 -> 0.11.0), so a release always matches its GitHub release.
    // Commits after a tag are 0.11.1-dev.0.<commits since the tag>.
    static readonly (string Version, string Commit) Info = ReadInfo();

    /// <summary>The version only (0.11.0 / 0.11.1-dev.0.5): what a user sees.</summary>
    public static string VersionText { get; } = Info.Version;

    /// <summary>For About and the log: a development build (not installed by Velopack) also shows the short commit, e.g. 0.11.1-dev.0.5+1a2b3c4.</summary>
    public static string DisplayText => IsDev && Info.Commit.Length > 0 ? $"{VersionText}+{Info.Commit}" : VersionText;

    /// <summary>Local / CI development build (not installed by Velopack): update checks are skipped.</summary>
    public static bool IsDev => !UpdateService.IsInstalled;

    public static Version Normalize(Version? v) =>
        v is null ? new Version(0, 0, 0) : new Version(v.Major, v.Minor, Math.Max(v.Build, 0));

    static (string Version, string Commit) ReadInfo()
    {
        var info = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(info)) return ("0.0.0", "");

        // 0.11.1-dev.0.5+1a2b3c4d... -> version + short commit
        var parts = info.Split('+');
        return (parts[0], parts.Length > 1 ? parts[1][..Math.Min(7, parts[1].Length)] : "");
    }
}
