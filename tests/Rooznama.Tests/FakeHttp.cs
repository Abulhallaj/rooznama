using System.Net;
using System.Text;

namespace Rooznama.Tests;

// A scripted HTTP server for the Google tests: every request is recorded, the answer comes from the function given.
sealed class FakeHttp : HttpMessageHandler
{
    public sealed record Call(HttpMethod Method, Uri Uri, string? Authorization, string Body);

    readonly Func<Call, HttpResponseMessage> _respond;
    readonly List<Call> _calls = new();

    /// <summary>Time every answer takes, to make concurrent callers overlap.</summary>
    public TimeSpan Latency { get; set; }

    public FakeHttp(Func<Call, HttpResponseMessage> respond) => _respond = respond;

    public IReadOnlyList<Call> Calls { get { lock (_calls) return _calls.ToList(); } }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
        var call = new Call(request.Method, request.RequestUri!, request.Headers.Authorization?.ToString(), body);
        lock (_calls) _calls.Add(call);
        if (Latency > TimeSpan.Zero) await Task.Delay(Latency, ct);
        return _respond(call);
    }

    public static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>Several answers in turn; the last one repeats.</summary>
    public static Func<Call, HttpResponseMessage> Sequence(params Func<HttpResponseMessage>[] answers)
    {
        int n = 0;
        return _ => answers[Math.Min(Interlocked.Increment(ref n) - 1, answers.Length - 1)]();
    }
}
