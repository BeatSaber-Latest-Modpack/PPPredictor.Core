using System;
using System.IO;
using static PPPredictor.Core.DataType.Enums;

namespace PPPredictor.Core
{
    internal class Logging
    {
        private static readonly object LogFileLock = new object();

        public static event EventHandler<LoggingMessage> OnMessage;

        internal static void ErrorPrint(string message)
        {
            OnMessage?.Invoke(null, new LoggingMessage(LoggingMessage.LoggingType.Error, message));
        }

        internal static void LoadingStatusPrint(Leaderboard leaderboard, string message)
        {
            //Status updates are informational only; a failing listener must never abort the data loading.
            try
            {
                OnMessage?.Invoke(null, new LoggingMessage(LoggingMessage.LoggingType.LoadingStatus, leaderboard, message));
            }
            catch (Exception ex)
            {
                ErrorPrint($"Loading status display failed: {ex.Message}");
            }
        }

        internal static void DebugNetworkPrint(string message, Leaderboard leaderboard)
        {
            OnMessage?.Invoke(null, new LoggingMessage(LoggingMessage.LoggingType.DebugNetworkPrint, leaderboard, message));
        }
    }

    public class LoggingMessage
    {
        public LoggingType loggingType;
        public string message;
        public Leaderboard leaderboard;

        public LoggingMessage(LoggingType loggingType, string message)
        {
            this.loggingType = loggingType;
            this.message = message;
            this.leaderboard = Leaderboard.NoLeaderboard;
        }

        public LoggingMessage(LoggingType loggingType, Leaderboard leaderboard, string message)
        {
            this.loggingType = loggingType;
            this.message = message;
            this.leaderboard = leaderboard;
        }

        public enum LoggingType
        {
            Error,
            DebugNetworkPrint,
            LoadingStatus
        }
    }
}
