using PPPredictor.Core.API;
using PPPredictor.Core.Calculator;
using PPPredictor.Core.DataType;
using PPPredictor.Core.DataType.LeaderBoard;
using PPPredictor.Core.DataType.MapPool;
using PPPredictor.Core.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using static PPPredictor.Core.DataType.Enums;

namespace PPPredictor.Core
{
    public class CalculatorInstance
    {
        Dictionary<Leaderboard, PPCalculator> dctCalculator = new Dictionary<Leaderboard, PPCalculator> ();
        public event EventHandler<LoggingMessage> OnMessage;
        private readonly Settings settings;
        private bool _isDisposed = false;

        /// <summary>
        /// True once the instance was replaced (settings change or game restart). Running downloads stop and
        /// their partial results are dropped.
        /// </summary>
        public bool IsDisposed => _isDisposed;

        public CalculatorInstance(Settings settings)
        {
            this.settings = settings;
            Logging.OnMessage += Logging_OnMessage;
        }

        private void Logging_OnMessage(object sender, LoggingMessage message)
        {
            OnMessage?.Invoke(this, message);
        }

        /// <summary>
        /// Stop forwarding the shared log messages and cancel the downloads that are still running.
        /// </summary>
        public void Dispose()
        {
            if (_isDisposed) return;
            _isDisposed = true;
            Logging.OnMessage -= Logging_OnMessage;
            foreach (var calculator in dctCalculator.Values)
            {
                calculator.IsCancelled = true;
            }
        }

        public static async Task<CalculatorInstance> CreateAsync(Settings settings, Dictionary<string, LeaderboardData> dctLeaderboardData, Func<PPPBeatMapInfo, PPPBeatMapInfo> scoreSaberLookUpFunction)
        {
            var instance = new CalculatorInstance(settings);
            await instance.InitializeAsync<ScoresaberAPI, BeatleaderAPI, HitbloqAPI, AccSaberAPI>(settings, dctLeaderboardData, scoreSaberLookUpFunction);
            return instance;
        }

        internal static async Task<CalculatorInstance> CreateAsyncMock<SSAPI, BLAPI, HBAPI, ASAPI>(Settings settings, Dictionary<string, LeaderboardData> dctLeaderboardData, Func<PPPBeatMapInfo, PPPBeatMapInfo> scoreSaberLookUpFunction) where SSAPI : IScoresaberAPI, new() where BLAPI : IBeatLeaderAPI, new() where HBAPI : IHitBloqAPI, new() where ASAPI : IAccSaberAPI, new()
        {
            var instance = new CalculatorInstance(settings);
            await instance.InitializeAsync<SSAPI, BLAPI, HBAPI, ASAPI>(settings, dctLeaderboardData, scoreSaberLookUpFunction);
            return instance;
        }

        private async Task InitializeAsync<SSAPI, BLAPI, HBAPI, ASAPI>(Settings settings, Dictionary<string, LeaderboardData> dctLeaderboardData, Func<PPPBeatMapInfo, PPPBeatMapInfo> scoreSaberLookUpFunction) where SSAPI : IScoresaberAPI, new() where BLAPI : IBeatLeaderAPI, new() where HBAPI : IHitBloqAPI, new() where ASAPI : IAccSaberAPI, new()
        {

            if (settings.IsScoreSaberEnabled)
            {
                if (scoreSaberLookUpFunction == null) throw new Exception("ScoreSaberLookUpFunction is missing");
                var v = new PPCalculatorScoreSaber<SSAPI>(dctLeaderboardData.TryGetValue(Leaderboard.ScoreSaber.ToString(), out var result) ? result.DctMapPool : null, settings, scoreSaberLookUpFunction);
                dctCalculator.Add(Leaderboard.ScoreSaber, v);
            }
            if(settings.IsBeatLeaderEnabled)
            {
                var v = new PPCalculatorBeatLeader<BLAPI>(dctLeaderboardData.TryGetValue(Leaderboard.BeatLeader.ToString(), out var result) ? result.DctMapPool : null, settings);
                dctCalculator.Add(Leaderboard.BeatLeader, v);
            }
            if (settings.IsHitbloqEnabled)
            {
                var v = new PPCalculatorHitBloq<HBAPI>(dctLeaderboardData.TryGetValue(Leaderboard.HitBloq.ToString(), out var result) ? result.DctMapPool : null, settings);
                dctCalculator.Add(Leaderboard.HitBloq, v);
            }
            if (settings.IsAccSaberEnabled)
            {
                var v = new PPCalculatorAccSaber<ASAPI>(dctLeaderboardData.TryGetValue(Leaderboard.AccSaber.ToString(), out var result) ? result.DctMapPool : null, settings);
                dctCalculator.Add(Leaderboard.AccSaber, v);
            }
            if(dctCalculator.Count == 0)
            {
                var v = new PPCalculatorNoLeaderboard(null, settings);
                dctCalculator.Add(Leaderboard.NoLeaderboard, v);
            }

            var updateAvailableMapPoolsTask = dctCalculator.Values.Select(item => item.UpdateAvailableMapPools());
            await Task.WhenAll(updateAvailableMapPoolsTask);
        }

        public void AssignSettings(Settings settings)
        {
            foreach (var item in dctCalculator.Values)
            {
                item.Settings = settings;
            }
        }

        internal PPCalculator GetCalculator(Leaderboard leaderboard)
        {
            if(dctCalculator.TryGetValue(leaderboard, out PPCalculator calculator)){
                return calculator;
            }
            else
            {
                throw new Exception($"PPCalculator not found for {leaderboard}");
            }
        }

        public double CalculatePPatPercentage(Leaderboard leaderBoard, string mapPoolId, PPPBeatMapInfo _currentBeatMapInfo, double percentage, bool failed, bool paused)
        {
            (PPCalculator calculator, PPPMapPool mapPool) = GetCalculatorAndMapPool(leaderBoard, mapPoolId);
            return calculator.CalculatePPatPercentage(_currentBeatMapInfo, mapPool, percentage, failed, paused);
        }

        public async Task<PPPBeatMapInfo> ApplyModifiersToBeatmapInfo(Leaderboard leaderBoard, string mapPoolId, PPPBeatMapInfo beatMapInfo, DataType.BeatSaberEncapsulation.GameplayModifiers gameplayModifiers, bool levelFailed = false, bool levelPaused = false)
        {
            (PPCalculator calculator, PPPMapPool mapPool) = GetCalculatorAndMapPool(leaderBoard, mapPoolId);
            var i = await SemaphoreFunction(calculator.Semaphore,
                () => Task.Run(() => calculator.ApplyModifiersToBeatmapInfo(beatMapInfo, mapPool, gameplayModifiers, levelFailed, levelPaused))
            );
            return i;
        }

        public double CalculateMaxPP(Leaderboard leaderBoard, string mapPoolId, PPPBeatMapInfo currentBeatMapInfo)
        {
            try
            {
                (PPCalculator calculator, PPPMapPool mapPool) = GetCalculatorAndMapPool(leaderBoard, mapPoolId);
                return calculator.CalculateMaxPP(currentBeatMapInfo, mapPool);
            }
            catch (Exception ex)
            {

                throw new Exception($"Error in CalculateMaxPP {ex.Message}");
            }
        }

        public async Task<RankGainResult> GetPlayerRankGain(Leaderboard leaderBoard, string mapPoolId, double pp)
        {
            (PPCalculator calculator, PPPMapPool mapPool) = GetCalculatorAndMapPool(leaderBoard, mapPoolId);
            var i = await SemaphoreFunction(calculator.Semaphore,
                () => Task.Run(() => calculator.GetPlayerRankGain(pp, mapPool))
            );
            return i;
        }

        public PPGainResult GetPlayerScorePPGain(Leaderboard leaderBoard, string mapPoolId, string mapSearchString, double pp)
        {
            (PPCalculator calculator, PPPMapPool mapPool) = GetCalculatorAndMapPool(leaderBoard, mapPoolId);
            return calculator.GetPlayerScorePPGain(mapSearchString, pp, mapPool);
        }

        public PPPMapPoolShort FindPoolWithPlayListId(Leaderboard leaderBoard, string playListId)
        {
            PPCalculator calculator = GetCalculator(leaderBoard);
            return calculator.FindPoolWithPlayListId(playListId);
        }
        public PPPMapPoolShort FindPoolWithSyncURL(Leaderboard leaderBoard, string syncUrl)
        {
            PPCalculator calculator = GetCalculator(leaderBoard);
            return calculator.FindPoolWithSyncURL(syncUrl);
        }

        public List<PPPMapPoolShort> GetMapPools(Leaderboard leaderBoard)
        {
            PPCalculator calculator = GetCalculator(leaderBoard);
            return calculator.GetMapPools();
        }
        


        public double? GetPersonalBest(Leaderboard leaderBoard, string mapPoolId, string mapSearchString)
        {
            (PPCalculator calculator, PPPMapPool mapPool) = GetCalculatorAndMapPool(leaderBoard, mapPoolId);
            return calculator.GetPersonalBest(mapSearchString, mapPool);
        }

        
        public async Task<(PPPPlayer, PPPPlayer)> UpdatePlayer(Leaderboard leaderBoard, string mapPoolId, bool doResetSession, bool doPlayerFetch)
        {
            (PPCalculator calculator, PPPMapPool mapPool) = GetCalculatorAndMapPool(leaderBoard, mapPoolId);
            var i = await SemaphoreFunction(calculator.Semaphore,
                () => Task.Run(() => calculator.UpdatePlayer(mapPool, doResetSession, doPlayerFetch))
            );
            return i;
        }

        public bool IsScoreSetOnCurrentMapPool(Leaderboard leaderBoard, string mapPoolId, PPPScoreSetData data)
        {
            (PPCalculator calculator, PPPMapPool mapPool) = GetCalculatorAndMapPool(leaderBoard, mapPoolId);
            return calculator.IsScoreSetOnCurrentMapPool(mapPool, data);
        }

        public async Task<PPPBeatMapInfo> GetBeatMapInfoAsync(Leaderboard leaderBoard, string mapPoolId, PPPBeatMapInfo beatMapInfo, DataType.BeatSaberEncapsulation.GameplayModifiers gameplayModifiers)
        {
            (PPCalculator calculator, PPPMapPool mapPool) = GetCalculatorAndMapPool(leaderBoard, mapPoolId);
            var i = await SemaphoreFunction(calculator.Semaphore,
                () => Task.Run(() => calculator.GetBeatMapInfoAsync(beatMapInfo, mapPool, gameplayModifiers))
            );
            return i;
        }

        public async Task UpdateMapPoolDetails(Leaderboard leaderBoard, string mapPoolId)
        {
            (PPCalculator calculator, PPPMapPool mapPool) = GetCalculatorAndMapPool(leaderBoard, mapPoolId);
            await SemaphoreFunction(calculator.Semaphore,
                () => Task.Run(() => calculator.UpdateMapPoolDetails(mapPool))
            );
        }

        public async Task GetPlayerScores(Leaderboard leaderBoard, string mapPoolId, int pageSize, int largePageSize, bool fetchOnePage = false)
        {
            (PPCalculator calculator, PPPMapPool mapPool) = GetCalculatorAndMapPool(leaderBoard, mapPoolId);
            await SemaphoreFunction(calculator.Semaphore,
                () => Task.Run(() => calculator.GetPlayerScores(mapPool, pageSize, largePageSize, fetchOnePage))
            );
        }

        /// <summary>
        /// True when scores for this map pool were already downloaded, so a refresh only has to fetch new ones.
        /// </summary>
        public bool HasCachedScores(Leaderboard leaderBoard, string mapPoolId)
        {
            (PPCalculator calculator, PPPMapPool mapPool) = GetCalculatorAndMapPool(leaderBoard, mapPoolId);
            return mapPool?.LsScores?.Count > 0;
        }

        public Dictionary<string, LeaderboardData> GetSaveData()
        {
            Dictionary<string, LeaderboardData> dctLeaderboardData = new Dictionary<string, LeaderboardData>();
            foreach (var calculator in dctCalculator.Values)
            {
                LeaderboardData data = new LeaderboardData()
                {
                    DctMapPool = calculator._dctMapPool
                };
            dctLeaderboardData.Add(calculator._leaderboardInfo.LeaderboardName, data);
            }
            return dctLeaderboardData;
        }

        private (PPCalculator, PPPMapPool) GetCalculatorAndMapPool(Leaderboard leaderBoard, string mapPoolId)
        {
            var calculator = GetCalculator(leaderBoard);
            var mapPool = calculator.GetMapPoolById(mapPoolId);
            return (calculator, mapPool);
        }

        internal string GetStarDisplayForCalculator(Leaderboard leaderboardName, string mapPoolId, PPPBeatMapInfo beatMapInfo)
        {
            (PPCalculator calculator, PPPMapPool mapPool) = GetCalculatorAndMapPool(leaderboardName, mapPoolId);
            return calculator.GetStarDisplay(beatMapInfo);
        }

        private async Task<T> SemaphoreFunction<T>(SemaphoreSlim sem, Func<Task<T>> function)
        {
            await sem.WaitAsync(); // Wait for access
            try
            {
                return await function();
            }
            finally
            {
                sem.Release(); // Ensure the semaphore is released
            }
        }

        private async Task SemaphoreFunction(SemaphoreSlim sem, Func<Task> function)
        {
            await sem.WaitAsync(); // Wait for access
            try
            {
                await function();
            }
            finally
            {
                sem.Release(); // Ensure the semaphore is released
            }
        }
    }
}
