using Newtonsoft.Json.Linq;
using PPPredictor.Core.API;
using PPPredictor.Core.Calculator;
using PPPredictor.Core.DataType;
using PPPredictor.Core.DataType.BeatSaberEncapsulation;
using PPPredictor.Core.DataType.Curve;
using PPPredictor.Core.DataType.MapPool;
using System;
using System.Collections.Generic;
using static PPPredictor.Core.DataType.Enums;

namespace PPPredictor.Core.Development
{
    internal class Program
    {
        static async Task Main(string[] args)
        {
            if (args.Length > 0 && args[0].Equals("beatleader", StringComparison.OrdinalIgnoreCase))
                await TestBeatLeaderPP();
            else
                await TestAccSaberPPGain();
        }

        static async Task TestAccSaberPPGain()
        {
            const string hash = "AE9CA369573C058CF6A6DCA70EA94F14F3BFACA1"; // https://accsaber.com/maps/194b4?difficulty=easy
            const string userId = "76561197980340660";
            const string profilePath = "/var/home/nub/.local/share/Steam/steamapps/common/BeatSaberDev/1_40_7/Beat Saber/UserData/PPPredictorProfileInfo.json";
            const double acc = 98.00; // Percentage, not a fraction.

            if (!double.IsFinite(acc) || acc < 0 || acc > 100)
                throw new ArgumentOutOfRangeException(nameof(acc), "Accuracy must be between 0 and 100.");

            var settings = new Settings(false, false, false, true, userId,
                PPGainCalculationType.Weighted, MapPoolSorting.Alphabetical, 7, 12);
            Console.WriteLine($"Loading saved AccSaber data from {profilePath}");
            var profile = JObject.Parse(await File.ReadAllTextAsync(profilePath));
            var pools = profile["DctleaderBoardData"]?["AccSaber"]?["DctMapPool"]?.ToObject<Dictionary<string, PPPMapPool>>()
                ?? throw new InvalidDataException("The profile does not contain AccSaber map pools.");
            var calculator = new PPCalculatorAccSaber<AccSaberAPI>(pools, settings);

            // Saved profiles omit curve points. Refresh curves only, keeping the saved score snapshot intact.
            Console.WriteLine("Loading AccSaber curve definitions (no live scores or player totals)...");
            var api = new AccSaberAPI();
            var curves = await api.GetAccSaberCurves();
            var categories = await api.GetAccSaberMapPools();
            foreach (var pool in pools.Values.Where(pool => pool.MapPoolType == MapPoolType.Custom))
            {
                var category = categories.Single(category => category.id == pool.Id);
                var curve = curves.Single(curve => curve.id == category.scoreCurve.id);
                var points = curve.GetPointsAsTuples();
                points.Reverse();
                pool.Curve = CurveParser.ParseToCurve(new CurveInfo(CurveType.AccSaber, points,
                    category.scoreCurve.scale, -category.scoreCurve.shift));
            }

            var overallPool = pools.Values.SingleOrDefault(pool => pool.PlayListId == "overall")
                ?? throw new InvalidOperationException("AccSaber overall category was not loaded.");
            var beatMapInfo = new PPPBeatMapInfo
            {
                CustomLevelHash = hash,
                BeatmapKey = new BeatmapKey { serializedName = "Standard", difficulty = BeatMapDifficulty.Easy }
            };
            string searchString = calculator.CreateSeachString(hash, beatMapInfo.BeatmapKey);
            beatMapInfo.SelectedMapSearchString = searchString;
            var categoryPool = pools.Values.SingleOrDefault(pool => pool.MapPoolType == MapPoolType.Custom
                && pool.LsLeaderboadInfo.Any(map => map.Searchstring == searchString))
                ?? throw new InvalidOperationException("Big Daddy Standard/Easy was not found in a ranked AccSaber category.");
            var rankedPools = pools.Values.Where(pool => pool.MapPoolType == MapPoolType.Custom).ToList();
            if (rankedPools.Any(pool => !pool.IsPlayerFound || pool.CurrentPlayer.IsErrorUser
                || (pool.CurrentPlayer.Pp > 0 && pool.LsScores.Count == 0)))
                throw new InvalidDataException("The profile is missing AccSaber player data or scores for a ranked category.");

            var modifiers = new GameplayModifiers();
            beatMapInfo = await calculator.GetBeatMapInfoAsync(beatMapInfo, categoryPool, modifiers);
            beatMapInfo = await calculator.ApplyModifiersToBeatmapInfo(beatMapInfo, categoryPool, modifiers);
            double overallBefore = rankedPools.Sum(pool => pool.TotalWeightedSum);
            double otherCategories = overallBefore - categoryPool.TotalWeightedSum;

            Console.WriteLine($"Map: USAO - Big Daddy | Standard/Easy | {searchString}");
            Console.WriteLine($"Category: {categoryPool.MapPoolName} ({categoryPool.Id}) | Complexity: {beatMapInfo.ModifiedStarRating.Stars}");
            Console.WriteLine($"Personal best: {calculator.GetPersonalBest(searchString, categoryPool)?.ToString("F4") ?? "none"} AP");
            Console.WriteLine($"Category before: {categoryPool.TotalWeightedSum:F4} AP | Profile: {categoryPool.CurrentPlayer.Pp:F4} AP");
            Console.WriteLine($"Overall before: {overallBefore:F4} AP | Other categories: {otherCategories:F4} AP");

            foreach (double accuracy in new[] { Math.Max(0, acc - 0.01), acc, Math.Min(100, acc + 0.01), 100.0 }.Distinct())
            {
                double pp = calculator.CalculatePPatPercentage(beatMapInfo, categoryPool, accuracy, false, false);
                double overallPP = calculator.CalculatePPatPercentage(beatMapInfo, overallPool, accuracy, false, false);

                // Predictions do not submit a score or modify the cached player scores.
                PPGainResult categoryGain = calculator.GetPlayerScorePPGain(searchString, pp, categoryPool);
                PPGainResult overallGain = calculator.GetPlayerScorePPGain(searchString, overallPP, overallPool);
                double expectedOverall = categoryGain.PpTotal + otherCategories;
                bool matches = double.IsFinite(pp) && pp > 0 && Math.Abs(pp - overallPP) < 0.000001
                    && Math.Abs(categoryGain.PpGainWeighted - overallGain.PpGainWeighted) <= 0.02
                    && Math.Abs(expectedOverall - overallGain.PpTotal) <= 0.02;

                Console.WriteLine($"\nAccuracy: {accuracy:F2}% | Map AP: {pp:F4}");
                Console.WriteLine($"Category: total {categoryGain.PpTotal:F4} | Weighted gain {categoryGain.PpGainWeighted:F4} | Raw gain {categoryGain.PpGainRaw:F4}");
                Console.WriteLine($"Overall:  total {overallGain.PpTotal:F4} | Weighted gain {overallGain.PpGainWeighted:F4} | Raw gain {overallGain.PpGainRaw:F4}");
                Console.WriteLine($"{(matches ? "PASS" : "FAIL")}: same weighted gain; overall total = category total + unchanged other categories ({expectedOverall:F4}).");
                if (!matches)
                    throw new InvalidOperationException("AccSaber category and overall PP gain predictions do not agree.");
            }
        }

        static async Task TestBeatLeaderPP()
        {
            const string hash = "2E887F6CD0FA896A890D2FB8D023A17DB47F0EA9"; //https://beatleader.com/leaderboard/global/13b2b71/1
            const string characteristic = "Standard";
            const int difficulty = 1; // Easy=1, Normal=3, Hard=5, Expert=7, ExpertPlus=9.
            const double acc = 95.00; // Percentage, not a fraction.
            const string mapPoolId = "-4";
            const LeaderboardContext context = LeaderboardContext.BeatLeaderDefault;
            const bool failed = false;
            const bool paused = false;
            var modifiers = new GameplayModifiers
            {
                songSpeed = GameplayModifiers.SongSpeed.Normal,
                disappearingArrows = false,
                ghostNotes = false,
                proMode = false,
                smallCubes = false,
                noFailOn0Energy = false,
            };

            if (!double.IsFinite(acc) || acc < 0 || acc > 100)
                throw new ArgumentOutOfRangeException(nameof(acc), "Accuracy must be between 0 and 100.");

            string searchString = $"{hash}_SOLO{characteristic}_{difficulty}".ToUpperInvariant();
            var beatMapInfo = new PPPBeatMapInfo
            {
                CustomLevelHash = hash,
                SelectedMapSearchString = searchString,
                BeatmapKey = new BeatmapKey { serializedName = characteristic, difficulty = (BeatMapDifficulty)difficulty }
            };
            var mapPool = new PPPMapPool { Id = mapPoolId, MapPoolType = MapPoolType.Default, LeaderboardContext = context };
            var settings = new Settings(false, true, false, false, "76561197980340660",
                PPGainCalculationType.Raw, MapPoolSorting.Alphabetical, 7, 12);
            var calculator = new PPCalculatorBeatLeader<BeatleaderAPI>(new Dictionary<string, PPPMapPool>(), settings);

            beatMapInfo = await calculator.GetBeatMapInfoAsync(beatMapInfo, mapPool, modifiers);
            beatMapInfo = await calculator.ApplyModifiersToBeatmapInfo(beatMapInfo, mapPool, modifiers, failed, paused);

            var curve = new BeatLeaderPPPCurve();

            // Set a breakpoint here and step into CalculatePPatPercentage.
            double pp = curve.CalculatePPatPercentage(beatMapInfo, acc, failed, paused, context);

            Console.WriteLine($"Map: {searchString}");
            Console.WriteLine($"Accuracy: {acc}% | Modifiers: {beatMapInfo.Modifiers} | Context: {context}");
            Console.WriteLine($"Base ratings: {beatMapInfo.BaseStarRating}");
            Console.WriteLine($"Modified ratings: {beatMapInfo.ModifiedStarRating}");
            Console.WriteLine($"PP-0.01: {curve.CalculatePPatPercentage(beatMapInfo, acc-0.01, failed, paused, context)}");
            Console.WriteLine($"PP+0.00: {curve.CalculatePPatPercentage(beatMapInfo, acc, failed, paused, context)}");
            Console.WriteLine($"PP+0.01: {curve.CalculatePPatPercentage(beatMapInfo, acc+0.01, failed, paused, context)}");
        }

    }
}
