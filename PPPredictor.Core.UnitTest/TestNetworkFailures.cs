using System.Net;
using System.Net.Http;
using Newtonsoft.Json;
using PPPredictor.Core.DataType.LeaderBoard;
using static PPPredictor.Core.DataType.Enums;

namespace PPPredictor.Core.UnitTest;

[TestClass]
public class TestNetworkFailures
{
    [TestMethod]
    [DataRow(404)]
    [DataRow(429)]
    [DataRow(500)]
    public async Task HttpErrorsPropagateWhenRequested(int status)
    {
        using var client = new HttpClient(new StubHandler(() => new HttpResponseMessage((HttpStatusCode)status)))
        {
            BaseAddress = new Uri("https://mock.invalid/")
        };

        await Assert.ThrowsExceptionAsync<Exception>(() => NetworkUtil.GetDataAsync<AccSaberDataTypes.AccSaberMapPage>(
            client, Leaderboard.AccSaber, "Test", "maps", true));

        var fallback = await NetworkUtil.GetDataAsync<AccSaberDataTypes.AccSaberMapPage>(
            client, Leaderboard.AccSaber, "Test", "maps");
        Assert.IsNotNull(fallback);
        Assert.AreEqual(0, fallback.content.Count);
    }

    [TestMethod]
    public async Task TransportFailurePropagatesWhenRequested()
    {
        using var client = new HttpClient(new StubHandler(() => throw new HttpRequestException("Mock connection failure.")));

        await Assert.ThrowsExceptionAsync<HttpRequestException>(() => NetworkUtil.GetDataAsync<AccSaberDataTypes.AccSaberMapPage>(
            client, Leaderboard.AccSaber, "Test", "https://mock.invalid/maps", true));
    }

    [TestMethod]
    public async Task InvalidJsonPropagatesWhenRequested()
    {
        using var client = new HttpClient(new StubHandler(() => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("not json")
        }));

        await Assert.ThrowsExceptionAsync<JsonReaderException>(() => NetworkUtil.GetDataAsync<AccSaberDataTypes.AccSaberMapPage>(
            client, Leaderboard.AccSaber, "Test", "https://mock.invalid/maps", true));
    }

    [TestMethod]
    public async Task RateLimitIsWaitedOutWhenRequested()
    {
        int calls = 0;
        using var client = new HttpClient(new StubHandler(() =>
        {
            if (++calls > 2) return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"metadata\":{\"total\":7}}") };
            var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            limited.Headers.Add("Retry-After", "1");
            return limited;
        }));

        var page = await NetworkUtil.GetDataAsync<BeatLeaderDataTypes.BeatLeaderPlayerScoreList>(
            client, Leaderboard.BeatLeader, "Test", "https://mock.invalid/scores", doThrow: true, waitOnRateLimit: true);

        Assert.AreEqual(3, calls);
        Assert.AreEqual(7, page.metadata.total);
    }

    private sealed class StubHandler(Func<HttpResponseMessage> response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            HttpResponseMessage message = response();
            message.RequestMessage = request;
            return Task.FromResult(message);
        }
    }
}
