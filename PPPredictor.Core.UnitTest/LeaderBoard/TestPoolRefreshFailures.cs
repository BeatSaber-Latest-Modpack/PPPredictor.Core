using System.Net.Http;
using PPPredictor.Core.Calculator;
using PPPredictor.Core.DataType;
using PPPredictor.Core.DataType.Curve;
using PPPredictor.Core.DataType.LeaderBoard;
using PPPredictor.Core.DataType.MapPool;
using PPPredictor.Core.DataType.Score;
using PPPredictor.Core.UnitTest.MockService;
using static PPPredictor.Core.DataType.Enums;

namespace PPPredictor.Core.UnitTest.LeaderBoard;

[TestClass]
public class TestPoolRefreshFailures
{
    [TestMethod]
    public async Task AccSaberMapFetchFailurePreservesCacheAndAllowsImmediateRetry()
    {
        PPPMapPool pool = CreatePool("standard");
        var calculator = new PPCalculatorAccSaber<RetryAccSaber>(
            new Dictionary<string, PPPMapPool> { { pool.Id, pool } }, Settings());
        var cachedMaps = pool.LsLeaderboadInfo.ToArray();
        DateTime previousRefresh = pool.DtUtcLastRefresh;

        await calculator.UpdateMapPoolDetails(pool);

        CollectionAssert.AreEqual(cachedMaps, pool.LsLeaderboadInfo.ToArray());
        Assert.AreEqual(previousRefresh, pool.DtUtcLastRefresh);
        Assert.AreEqual(0, pool.LsScores.Count);

        DateTime retryStarted = DateTime.UtcNow;
        await calculator.UpdateMapPoolDetails(pool);

        Assert.AreEqual(1, pool.LsLeaderboadInfo.Count);
        Assert.AreEqual("ACCHASH_SOLOSTANDARD_9", pool.LsLeaderboadInfo[0].Searchstring);
        Assert.AreEqual(13.5, pool.LsLeaderboadInfo[0].StarRating.Stars);
        Assert.AreEqual(2, pool.LsScores.Count);
        Assert.IsTrue(pool.DtUtcLastRefresh >= retryStarted);
        Assert.IsTrue(pool.DtUtcLastRefresh <= DateTime.UtcNow);

        var refreshedMaps = pool.LsLeaderboadInfo.ToArray();
        DateTime successfulRefresh = pool.DtUtcLastRefresh;
        await calculator.UpdateMapPoolDetails(pool);
        CollectionAssert.AreEqual(refreshedMaps, pool.LsLeaderboadInfo.ToArray());
        Assert.AreEqual(successfulRefresh, pool.DtUtcLastRefresh);
    }

    [TestMethod]
    [DataRow("transport")]
    [DataRow("invalid-playlist")]
    public async Task BeatLeaderFailurePreservesEntireCacheAndAllowsImmediateRetry(string failure)
    {
        PPPMapPool pool = CreatePool("987");
        pool.PlayListId = failure == "transport" ? "654" : "655";
        var calculator = new PPCalculatorBeatLeader<RetryBeatLeader>(
            new Dictionary<string, PPPMapPool> { { pool.Id, pool } }, Settings());
        var cachedMaps = pool.LsLeaderboadInfo.ToArray();
        DateTime previousRefresh = pool.DtUtcLastRefresh;

        await calculator.UpdateMapPoolDetails(pool);

        CollectionAssert.AreEqual(cachedMaps, pool.LsLeaderboadInfo.ToArray());
        Assert.AreEqual(previousRefresh, pool.DtUtcLastRefresh);

        DateTime retryStarted = DateTime.UtcNow;
        await calculator.UpdateMapPoolDetails(pool);

        Assert.AreEqual(1, pool.LsLeaderboadInfo.Count);
        Assert.AreEqual("BLHASH_SOLOSTANDARD_9", pool.LsLeaderboadInfo[0].Searchstring);
        Assert.IsTrue(pool.DtUtcLastRefresh >= retryStarted);

        // A successful refresh must be cached instead of requesting details again immediately.
        var refreshedMaps = pool.LsLeaderboadInfo.ToArray();
        DateTime successfulRefresh = pool.DtUtcLastRefresh;
        await calculator.UpdateMapPoolDetails(pool);
        CollectionAssert.AreEqual(refreshedMaps, pool.LsLeaderboadInfo.ToArray());
        Assert.AreEqual(successfulRefresh, pool.DtUtcLastRefresh);
    }

    [TestMethod]
    [DataRow("transport")]
    [DataRow("invalid-curve")]
    public async Task HitBloqFailurePreservesWeightingAndCurveAndAllowsImmediateRetry(string failure)
    {
        PPPMapPool pool = CreatePool(failure);
        var calculator = new PPCalculatorHitBloq<RetryHitBloq>(
            new Dictionary<string, PPPMapPool> { { pool.Id, pool } }, Settings());
        PPPWeightingInfo previousWeighting = pool.WeightingInfo;
        IPPPCurve previousCurve = pool.Curve;
        DateTime previousRefresh = pool.DtUtcLastRefresh;

        await calculator.UpdateMapPoolDetails(pool);

        Assert.AreSame(previousWeighting, pool.WeightingInfo);
        Assert.AreSame(previousCurve, pool.Curve);
        Assert.AreEqual(previousRefresh, pool.DtUtcLastRefresh);

        DateTime retryStarted = DateTime.UtcNow;
        await calculator.UpdateMapPoolDetails(pool);

        Assert.AreNotSame(previousWeighting, pool.WeightingInfo);
        Assert.AreNotSame(previousCurve, pool.Curve);
        Assert.AreEqual(0.95f, pool.WeightingInfo.AccumulationConstant);
        Assert.AreEqual(CurveType.Linear, pool.Curve.ToCurveInfo().CurveType);
        Assert.IsTrue(pool.DtUtcLastRefresh >= retryStarted);

        PPPWeightingInfo refreshedWeighting = pool.WeightingInfo;
        DateTime successfulRefresh = pool.DtUtcLastRefresh;
        await calculator.UpdateMapPoolDetails(pool);
        Assert.AreSame(refreshedWeighting, pool.WeightingInfo);
        Assert.AreEqual(successfulRefresh, pool.DtUtcLastRefresh);
    }

    private static Settings Settings() => new(false, false, false, false, "123",
        PPGainCalculationType.Raw, MapPoolSorting.Alphabetical, 7, 12);

    private static PPPMapPool CreatePool(string id)
    {
        var pool = new PPPMapPool(id, id, MapPoolType.Custom, "Cached pool",
            new PPPWeightingInfo(0.8f), 0, CustomPPPCurve.CreateDummyPPPCurve(), string.Empty)
        {
            DtUtcLastRefresh = DateTime.UtcNow.AddDays(-2)
        };
        pool.LsLeaderboadInfo.Add(new ShortScore("CACHED_SOLOSTANDARD_9", new PPPStarRating(8), DateTime.Now));
        return pool;
    }

    internal sealed class RetryAccSaber : MockAccSaber
    {
        private int calls;
        public RetryAccSaber() { }

        public override Task<List<AccSaberDataTypes.AccSaberMap>> GetRankedMaps(string mapPoolId)
        {
            if (++calls == 1)
                return Task.FromException<List<AccSaberDataTypes.AccSaberMap>>(new HttpRequestException("Mock map request failed."));
            return base.GetRankedMaps(mapPoolId);
        }
    }

    internal sealed class RetryBeatLeader : MockBeatLeader
    {
        private int calls;
        public RetryBeatLeader() { }

        public override async Task<BeatLeaderDataTypes.BeatLeaderPlayListSongList> GetSongsInPlaylistById(long playListId)
        {
            if (++calls == 1)
            {
                if (playListId == 654)
                    throw new HttpRequestException("Mock playlist request failed.");

                var playlist = await base.GetSongsInPlaylistById(playListId);
                // Fail after processing a valid song to detect partial cache replacement.
                playlist.data.Add(new BeatLeaderDataTypes.BeatLeaderSong { difficulties = null! });
                return playlist;
            }
            return await base.GetSongsInPlaylistById(playListId);
        }
    }

    internal sealed class RetryHitBloq : MockHitBloq
    {
        private int calls;
        public RetryHitBloq() { }

        public override async Task<HitBloqDataTypes.HitBloqMapPoolDetails> GetHitBloqMapPoolDetails(string poolIdent, int page)
        {
            if (++calls == 1)
            {
                if (poolIdent == "transport")
                    throw new HttpRequestException("Mock pool details request failed.");

                var details = await base.GetHitBloqMapPoolDetails(poolIdent, page);
                details.cr_curve.points = null!;
                return details;
            }
            return await base.GetHitBloqMapPoolDetails(poolIdent, page);
        }
    }
}
