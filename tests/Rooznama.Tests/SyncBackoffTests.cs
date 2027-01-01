using Rooznama.Services;
using Xunit;

namespace Rooznama.Tests;

public sealed class SyncBackoffTests
{
    [Fact]
    public void Success_means_the_normal_interval()
    {
        var b = new SyncBackoff();

        Assert.Equal(TimeSpan.FromMinutes(5), b.OnSuccess());
    }

    [Fact]
    public void Failures_double_the_wait_up_to_half_an_hour()
    {
        var b = new SyncBackoff();

        var waits = Enumerable.Range(0, 8).Select(_ => b.OnFailure().TotalMinutes).ToArray();

        Assert.Equal(new double[] { 1, 2, 4, 8, 16, 30, 30, 30 }, waits);
    }

    [Fact]
    public void A_success_starts_the_count_again()
    {
        var b = new SyncBackoff();
        b.OnFailure();
        b.OnFailure();
        b.OnFailure();

        b.OnSuccess();

        Assert.Equal(0, b.Failures);
        Assert.Equal(TimeSpan.FromMinutes(1), b.OnFailure());
    }

    [Fact]
    public void Reset_forgets_the_failures()
    {
        var b = new SyncBackoff();
        b.OnFailure();
        b.OnFailure();

        b.Reset();

        Assert.Equal(TimeSpan.FromMinutes(1), b.OnFailure());
    }

    [Fact]
    public void A_longer_pause_asked_by_the_server_wins_but_never_more_than_an_hour()
    {
        var b = new SyncBackoff();

        Assert.Equal(TimeSpan.FromMinutes(10), b.OnFailure(TimeSpan.FromMinutes(10)));
        Assert.Equal(TimeSpan.FromHours(1), b.OnFailure(TimeSpan.FromHours(5)));
    }

    [Fact]
    public void A_shorter_pause_asked_by_the_server_does_not_shorten_the_wait()
    {
        var b = new SyncBackoff();
        b.OnFailure();
        b.OnFailure();

        Assert.Equal(TimeSpan.FromMinutes(4), b.OnFailure(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void Many_failures_do_not_overflow()
    {
        var b = new SyncBackoff();

        for (int i = 0; i < 200; i++) b.OnFailure();

        Assert.Equal(TimeSpan.FromMinutes(30), b.OnFailure());
    }
}
