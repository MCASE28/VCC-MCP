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
        internal abstract string StatusTool { get; }
        internal abstract string Uri { get; }
        internal abstract string Guide { get; }
        internal abstract object Catalog { get; }
        internal abstract object Call(string name, JObject args);

        internal virtual string[] Tabs { get; } = { "서버 · 세션", "에이전트" };
        internal virtual void DrawPanel() { }
        internal virtual string BusyJob => null;
        internal virtual string JobSummary => null;
        internal virtual string JobError => null;
    }
}
