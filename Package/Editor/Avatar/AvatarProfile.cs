using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;

namespace VccMcp.Editor
{
    [InitializeOnLoad]
    internal sealed class AvatarProfile : ProjectTools
    {
        static AvatarProfile() => McpServer.Initialize(new AvatarProfile());
        readonly StandeePanel panel = new StandeePanel();

        readonly VSeeFacePanel conversion = new VSeeFacePanel();
        internal override string ToolPatterns => "2davatar_* / 3davatar_*";
        internal override string FirstCall => "2davatar_status / 3davatar_status";
        internal override string Title => "VRChat Avatars";
        internal override string ProjectType => "avatar";
        internal override string SdkPackage => "com.vrchat.avatars";
        internal override string ToolPrefix => StandeeTools.Prefix;
        protected override string Workflow => StandeeTools.Guide + " " + VSeeFaceTools.Guide;
        internal override object Catalog => StandeeTools.Catalog.Concat(VSeeFaceTools.Catalog).ToArray();
        internal override object Call(string name, JObject args) =>
            name != null && name.StartsWith(VSeeFaceTools.Prefix, System.StringComparison.Ordinal)
                ? VSeeFaceTools.Call(name, args) : StandeeTools.Call(name, args);
        internal override string[] Tabs { get; } = { "서버 · 세션", "에이전트", "2D 등신대", "3D VRM" };
        internal override void DrawPanel(int page)
        {
            if (page == 3) conversion.Draw();
            else panel.Draw();
        }
    }
}
