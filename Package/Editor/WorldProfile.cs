using Newtonsoft.Json.Linq;
using UnityEditor;

namespace VccMcp.Editor
{
    [InitializeOnLoad]
    internal sealed class WorldProfile : ProjectTools
    {
        static WorldProfile() => McpServer.Initialize(new WorldProfile());

        internal override string Title => "VRChat Worlds";
        internal override string StatusTool => "world_status";
        internal override string Uri => "vcc-mcp://world/guide";
        internal override string Guide => WorldTools.Guide;
        internal override object Catalog => WorldTools.Catalog;
        internal override object Call(string name, JObject args) => WorldTools.Call(name, args);
        internal override string BusyJob => EditorJobs.Busy ? EditorJobs.Current.id : null;
        internal override string JobError => EditorJobs.Current?.error;
        internal override string JobSummary => EditorJobs.Current is EditorJobs.Job job
            ? $"{job.tool} · {job.phase} · {job.status}" : null;
    }
}
