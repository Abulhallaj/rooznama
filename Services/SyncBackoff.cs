namespace Rooznama.Services;

/// <summary>
/// How long to wait before the next sync: five minutes while everything works; after a failure one minute, doubling up to half an
/// hour, so a network that is down or a service that is struggling is not hammered. A pause the server asked for (Retry-After) wins when it is longer.
/// </summary>
public sealed class SyncBackoff
{
    public static readonly TimeSpan Normal = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan First = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan Max = TimeSpan.FromMinutes(30);
    static readonly TimeSpan MaxAsked = TimeSpan.FromHours(1);

    public int Failures { get; private set; }

    public TimeSpan OnSuccess()
    {
        Failures = 0;
        return Normal;
    }

    public TimeSpan OnFailure(TimeSpan? retryAfter = null)
    {
        Failures = Math.Min(Failures + 1, 20);
        var wait = TimeSpan.FromMinutes(Math.Min(First.TotalMinutes * Math.Pow(2, Failures - 1), Max.TotalMinutes));
        if (retryAfter is { } asked && asked > wait) wait = asked > MaxAsked ? MaxAsked : asked;
        return wait;
    }

    public void Reset() => Failures = 0;
}
