using System;
using System.ComponentModel;
using Newtonsoft.Json;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// One log, or the same log several times in a row
    /// </summary>
    public class LogEntry
    {
        public string Type { get; set; }
        public string Message { get; set; }

        /// <summary>
        /// How many times in a row the log came. The answer leaves it out for a log that came once
        /// </summary>
        [DefaultValue(1)]
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public int Count { get; set; }

        /// <summary>
        /// Stack trace text, or the name of the entry that already shows the same one
        /// </summary>
        public string StackTrace { get; set; }

        public LogEntry(string type, string message, int count, string stackTrace)
        {
            Type = type;
            Message = message;
            Count = count;
            StackTrace = stackTrace;
        }
    }

    /// <summary>
    /// Response schema for GetLogs command
    /// Provides type-safe response structure
    /// </summary>
    public class GetLogsResponse : UnityCliLoopToolResponse
    {
        /// <summary>
        /// Why the answer covers all logs of the Console although a position was given. Left out otherwise
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Message { get; set; }

        /// <summary>
        /// Total number of logs available
        /// </summary>
        public int TotalCount { get; set; }

        /// <summary>
        /// Number of logs this response covers, repeats included
        /// </summary>
        public int DisplayedCount { get; set; }

        /// <summary>
        /// Position behind the newest log of the Console, which --after takes to read only later logs
        /// </summary>
        public string Next { get; set; }

        /// <summary>
        /// Log type filter used
        /// </summary>
        public string LogType { get; set; }

        /// <summary>
        /// Maximum count limit used
        /// </summary>
        public int MaxCount { get; set; }

        /// <summary>
        /// Search text filter used
        /// </summary>
        public string SearchText { get; set; }

        /// <summary>
        /// Whether stack trace was included
        /// </summary>
        public bool IncludeStackTrace { get; set; }

        /// <summary>
        /// Array of log entries
        /// </summary>
        public LogEntry[] Logs { get; set; }

        /// <summary>
        /// Create a new GetLogsResponse
        /// </summary>
        public GetLogsResponse(string message, int totalCount, int displayedCount, string next, string logType, int maxCount, 
                              string searchText, bool includeStackTrace, LogEntry[] logs)
        {
            Message = message;
            TotalCount = totalCount;
            DisplayedCount = displayedCount;
            Next = next;
            LogType = logType;
            MaxCount = maxCount;
            SearchText = searchText;
            IncludeStackTrace = includeStackTrace;
            Logs = logs ?? Array.Empty<LogEntry>();
        }
    }
} 