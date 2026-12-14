using PPPredictor.Core.Calculator;
using PPPredictor.Core.DataType;
using PPPredictor.Core.DataType.BeatSaberEncapsulation;
using PPPredictor.Core.DataType.MapPool;
using PPPredictor.Core.Interface;
using static PPPredictor.Core.DataType.LeaderBoard.ScoreSaberDataTypes;

namespace PPPredictor.Core.UnitTest.LeaderBoard;

[TestClass]
[DoNotParallelize]
public class TestScoreDownload
{
    private const int Total = 250;

    [TestInitialize]
    public void Reset()
    {
        PagedScoreSaberApi.Limits.Clear();
        PagedScoreSaberApi.FailingPage = 0;
    }

    [TestMethod]
    public async Task FirstLoadUsesLargePages()
    {
        PPPMapPool pool = await Download();

        Assert.AreEqual(Total, pool.LsScores.Count);
        CollectionAssert.AreEqual(new[] { 100, 100, 100 }, PagedScoreSaberApi.Limits);
    }

    [TestMethod]
    public async Task FailedPageDoesNotSavePartialScores()
    {
        PagedScoreSaberApi.FailingPage = 2;

        PPPMapPool pool = await Download();

        Assert.AreEqual(0, pool.LsScores.Count);
        Assert.AreEqual(2, PagedScoreSaberApi.Limits.Count);
    }

    private static async Task<PPPMapPool> Download()
    {
        var settings = new Settings(true, false, false, false, "123", Enums.PPGainCalculationType.Raw, Enums.MapPoolSorting.Alphabetical, 7, 12);
        var calculator = new PPCalculatorScoreSaber<PagedScoreSaberApi>(new Dictionary<string, PPPMapPool>(), settings, x => x);
        await calculator.UpdateAvailableMapPools();
        PPPMapPool pool = calculator._dctMapPool.Values.Single();
        await calculator.GetPlayerScores(pool, 10, calculator._leaderboardInfo.LargePageSize);
        return pool;
    }

    private class PagedScoreSaberApi : IScoresaberAPI
    {
        public static readonly List<int> Limits = new();
        public static int FailingPage;

        public Task<ScoreSaberPlayer> GetPlayer(long playerId) => throw new NotSupportedException();

        public Task<ScoreSaberPlayerList> GetPlayers(double? page) => throw new NotSupportedException();

        public Task<ScoreSaberPlayerScoreList> GetPlayerScores(string playerId, int? limit, int? page)
        {
            Limits.Add(limit!.Value);
            if (page == FailingPage) throw new HttpRequestException("Mock connection failure.");
            return Task.FromResult(new ScoreSaberPlayerScoreList
            {
                metadata = new ScoreSaberScoreListMetadata { page = page!.Value, itemsPerPage = limit.Value, total = Total },
                playerScores = Enumerable.Range(0, Total).Skip((page.Value - 1) * limit.Value).Take(limit.Value).Select(i => new ScoreSaberPlayerScore
                {
                    score = new ScoreSaberScore { pp = 300 - i, timeSet = DateTimeOffset.UtcNow.AddHours(-i) },
                    leaderboard = new ScoreSaberLeaderboardInfo { songHash = $"HASH{i}", difficulty = new ScoreSaberDifficulty { difficulty = 9, gameMode = "SoloStandard" } }
                }).ToList()
            });
        }
    }
}
