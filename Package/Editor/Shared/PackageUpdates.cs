using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace VccMcp.Editor
{
    // VCC owns package resolution and installation. Only read its local repository listing.
    internal static class PackageUpdates
    {
        internal static string Installed => UnityEditor.PackageManager.PackageInfo
            .FindForAssembly(typeof(McpServer).Assembly)?.version;
        internal static string Latest { get; private set; }
        internal static bool Available => Version.TryParse(Installed, out var current)
            && Version.TryParse(Latest, out var latest) && latest > current;
        internal static object Status => new { installed = Installed, latestCached = Latest,
            updateAvailable = Latest == null ? (bool?)null : Available, source = "VCC local cache" };

        internal static string LatestStable(string json)
        {
            var root = JObject.Parse(json);
            var repo = root["repo"] as JObject ?? root;
            if ((string)repo["id"] != McpServer.Package + ".repo" ||
                !(repo["packages"]?[McpServer.Package]?["versions"] is JObject versions)) return null;
            Version best = null;
            foreach (var entry in versions.Properties())
            {
                if (!(entry.Value is JObject package) || (string)package["unity"] != "2022.3" ||
                    (string)package["version"] != entry.Name || !Version.TryParse(entry.Name, out var v) ||
                    v.Build < 0 || v.Revision >= 0) continue;
                if (best == null || v > best) best = v;
            }
            return best?.ToString();
        }

        internal static void Refresh()
        {
            Latest = null;
            try
            {
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "VRChatCreatorCompanion", "Repos");
                if (!Directory.Exists(folder)) return;
                foreach (var path in Directory.GetFiles(folder, McpServer.Package + ".repo-*.json"))
                {
                    try
                    {
                        var candidate = LatestStable(File.ReadAllText(path));
                        if (candidate != null && (Latest == null || Version.Parse(candidate) > Version.Parse(Latest)))
                            Latest = candidate;
                    }
                    catch (Exception e) when (e is JsonException || e is InvalidCastException ||
                        e is ArgumentException || e is InvalidOperationException || e is IOException) { }
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        internal static void OnEditorReady()
        {
            Refresh();
            const string key = "VccMcp.UpdateNotice";
            if (!Available || SessionState.GetString(key, "") == Latest) return;
            SessionState.SetString(key, Latest);
            Debug.Log($"VCC-MCP {Installed} → {Latest} 업데이트 가능. VCC의 Manage Project에서 확인하세요.");
        }
    }
}
