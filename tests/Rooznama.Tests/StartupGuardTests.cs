using Rooznama.Services;
using Xunit;

namespace Rooznama.Tests;

public sealed class StartupGuardTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "rooznama-guard-" + Guid.NewGuid().ToString("N"));
    DateTime _now = new(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);

    string FilePath => Path.Combine(_dir, "startup.json");
    StartupGuard Start() => new(FilePath, () => _now);

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void The_first_start_is_normal()
    {
        var g = Start();
        Assert.False(g.SafeMode);
        Assert.Equal(0, g.Failures);
    }

    [Fact]
    public void Starts_that_never_get_going_lead_to_safe_mode()
    {
        // each start dies before MarkStable and before a clean exit
        for (int i = 0; i < StartupGuard.MaxFailures; i++)
        {
            Assert.False(Start().SafeMode);
            _now = _now.AddMinutes(1);
        }
        var g = Start();
        Assert.True(g.SafeMode);
        Assert.Equal(StartupGuard.MaxFailures, g.Failures);
    }

    [Fact]
    public void A_start_that_got_going_or_was_closed_properly_counts_for_nothing()
    {
        for (int i = 0; i < 5; i++)
        {
            var g = Start();
            Assert.False(g.SafeMode);
            if (i % 2 == 0) g.MarkStable(); else g.MarkCleanExit();
            _now = _now.AddMinutes(1);
        }
        Assert.Equal(0, Start().Failures);
    }

    [Fact]
    public void Failures_that_are_old_no_longer_force_safe_mode()
    {
        for (int i = 0; i < StartupGuard.MaxFailures; i++) { Start(); _now = _now.AddMinutes(1); }
        _now = _now.AddMinutes(30);   // long after the last failed start
        Assert.False(Start().SafeMode);
    }

    [Fact]
    public void A_damaged_state_file_is_ignored()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ not json");
        Assert.False(Start().SafeMode);
    }
}
