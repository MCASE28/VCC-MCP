using System;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;

[assembly: InternalsVisibleTo("VccMcp.Editor")]
[assembly: InternalsVisibleTo("VccMcp.Avatar.Editor")]

namespace VccMcp.Editor
{
    // Only the SDK-specific editor assembly depends on UdonSharp or Avatar components.
    internal abstract class ProjectTools
    {
        internal abstract string Title { get; }
        internal abstract string ProjectType { get; }
        internal abstract string SdkPackage { get; }
        internal abstract string ToolPrefix { get; }
        internal virtual string ToolPatterns => ToolPrefix + "*";
        internal string StatusTool => ToolPrefix + "status";
        internal virtual string FirstCall => StatusTool;
        internal string Uri => $"vcc-mcp://{ProjectType}/guide";
        protected abstract string Workflow { get; }

        // The SDK-specific assembly registers this profile at editor load, even in an empty scene.
        internal string Guide =>
            $"Active project: {Title} ({SdkPackage}). Call {FirstCall} first and confirm the project, SDK and scene. " +
            $"Use only {ToolPatterns} tools listed by this server. If the task targets a different project or SDK, " +
            "stop before editing and reconnect to the intended Unity project. Never switch SDKs to satisfy a tool call. " +
            "Check package.updateAvailable in the status reply. If true, mention the VCC Manage Project update. " +
            "Never replace the installed package without a user request. " + Workflow;

        internal object Target => new { projectType = ProjectType, sdkPackage = SdkPackage,
            toolPrefix = ToolPrefix, statusTool = StatusTool };
        internal string SdkVersion => UnityEditor.PackageManager.PackageInfo
            .FindForAssetPath($"Packages/{SdkPackage}/package.json")?.version;
        internal ArgumentException UnknownTool() =>
            new ArgumentException($"Unknown tool for {Title}. Check {StatusTool} and tools/list before editing.");
        internal abstract object Catalog { get; }
        internal abstract object Call(string name, JObject args);

        internal virtual string[] Tabs { get; } = { "서버 · 세션", "에이전트" };
        internal virtual string[] CreationTabs => Array.Empty<string>();
        internal virtual void DrawPanel(int page) { }
        internal virtual string BusyJob => null;
        internal virtual string JobSummary => null;
        internal virtual string JobError => null;
    }
}
