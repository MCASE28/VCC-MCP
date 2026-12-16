using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace VccMcp.Editor
{
    // Unity can clear its Console on Play. Keep a bounded per-editor-session history.
    [InitializeOnLoad]
    internal static class EditorLogs
    {
        const string Key = "VccMcp.RecentLogs";
        const int Capacity = 250;
        sealed class Entry
        {
            public int seq;
            public string utc, level, message, stack;
        }

        static readonly Queue<Entry> Entries;
        internal static int Sequence { get; private set; }
        static readonly Regex Url = new Regex(@"(?i)\b(?:https?|wss?)://[^\s""'<>]+");
        static readonly Regex Token = new Regex(@"(?i)\b(authorization|api[-_]?key|access[-_]?token|password|secret)\s*[:=]\s*(?:Bearer\s+)?[^\s,;]+");

        static EditorLogs()
        {
            Entries = JsonConvert.DeserializeObject<Queue<Entry>>(SessionState.GetString(Key, "[]"));
            Sequence = Entries.LastOrDefault()?.seq ?? 0;
            Application.logMessageReceived += Receive;
            CompilationPipeline.assemblyCompilationFinished += (_, messages) =>
            {
                foreach (var m in messages)
                    if (m.type == CompilerMessageType.Error)
                        Receive(m.message, "", LogType.Error);
            };
            AssemblyReloadEvents.beforeAssemblyReload += () =>
                SessionState.SetString(Key, JsonConvert.SerializeObject(Entries));
        }

        internal static string Redact(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            string clean = Url.Replace(value, "[url]");
            return Token.Replace(McpServer.MaskKey(clean), "$1=[redacted]");
        }

        static string Clip(string s, int max) => s.Length > max ? s.Substring(0, max) + "…" : s;

        static void Receive(string message, string stack, LogType type)
        {
            string level = type == LogType.Log ? "info" : type == LogType.Warning ? "warning" : "error";
            if (Entries.Count >= Capacity) Entries.Dequeue();
            Entries.Enqueue(new Entry {
                seq = ++Sequence, utc = DateTime.UtcNow.ToString("o"), level = level,
                message = Clip(Redact(message), 2048), stack = Clip(Redact(stack), 3072)
            });
        }

        internal static object Read(JObject args)
        {
            int after = (int?)args["after"] ?? 0;
            int limit = (int?)args["limit"] ?? 30;
            bool includeStack = (bool?)args["stackTrace"] == true;
            string level = (string)args["level"] ?? "all", query = (string)args["query"] ?? "";
            var matches = Entries.Where(e => e.seq > after && (level == "all" || e.level == level) &&
                e.message.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            var items = matches.Skip(Math.Max(0, matches.Length - limit)).Select(e =>
                new { e.seq, e.utc, e.level, e.message, stack = includeStack ? e.stack : null }).ToArray();
            return new { items, latest = Sequence, oldest = Entries.FirstOrDefault()?.seq ?? 0,
                truncated = items.Length < matches.Length || (after > 0 && after < Sequence - Capacity) };
        }
    }
}
