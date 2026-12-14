using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Net.Http;
using static PPPredictor.Core.DataType.Enums;

namespace PPPredictor.Core
{
    public class ParsingUtil
    {
        static readonly Dictionary<string, int> dctDifficultyNameToInt = new Dictionary<string, int>{
            { "EXPERTPLUS", 9 },
            { "EXPERT_PLUS", 9},
            { "EXPERT", 7 },
            { "HARD", 5 },
            { "NORMAL", 3 },
            { "EASY", 1 }
        };

        public static int ParseDifficultyNameToInt(string difficulty)
        {
            try
            {
                return dctDifficultyNameToInt[difficulty.ToUpper()];
            }
            catch (Exception ex)
            {
                Logging.ErrorPrint($"Error in ParseDifficultyNameToInt could not parse {difficulty}, {ex.Message}");
            }
            return -1;
        }
    }

    public class NetworkUtil
    {
        private const int MaxRateLimitWaits = 10;

        internal static async System.Threading.Tasks.Task<T> GetDataAsync<T>(HttpClient client, Leaderboard leaderboard, string callingMethod, string requestUrl, bool doThrow = false, bool waitOnRateLimit = false) where T : new()
        {
            try
            {
                HttpResponseMessage response = await client.GetAsync(requestUrl);
                for (int i = 0; waitOnRateLimit && (int)response.StatusCode == 429 && i < MaxRateLimitWaits; i++)
                {
                    TimeSpan delay = GetRetryDelay(response);
                    Logging.DebugNetworkPrint($"{leaderboard}Network {callingMethod}: rate limited, waiting {delay.TotalSeconds} seconds", leaderboard);
                    response.Dispose();
                    await System.Threading.Tasks.Task.Delay(delay);
                    response = await client.GetAsync(requestUrl);
                }
                Logging.DebugNetworkPrint($"{leaderboard}Network: {response.RequestMessage.RequestUri.ToString()}", leaderboard);
                if (response.IsSuccessStatusCode)
                {
                    string result = await response.Content.ReadAsStringAsync();
                    return JsonConvert.DeserializeObject<T>(result);
                }
                else
                {
                    if (response?.StatusCode == System.Net.HttpStatusCode.NotFound)
                        Logging.DebugNetworkPrint($"{leaderboard}Network {callingMethod}: not found for {requestUrl}", leaderboard);
                    else
                        Logging.ErrorPrint($"Error in {leaderboard}Network {callingMethod}: {response?.StatusCode} {response?.ReasonPhrase} for {requestUrl}");
                    if (doThrow) throw new Exception($"Error in {leaderboard}Network {callingMethod}: {response?.StatusCode} {response?.ReasonPhrase} for {requestUrl}");
                }
            }
            catch (Exception ex)
            {
                Logging.ErrorPrint($"Error in {leaderboard}Network {callingMethod}: {ex.Message} for {requestUrl}");
                if (doThrow) throw;
            }
            return new T();
        }

        private static TimeSpan GetRetryDelay(HttpResponseMessage response)
        {
            double seconds = response.Headers.RetryAfter?.Delta?.TotalSeconds ?? 10;
            return TimeSpan.FromSeconds(Math.Min(Math.Max(seconds, 1), 60));
        }
    }
}
