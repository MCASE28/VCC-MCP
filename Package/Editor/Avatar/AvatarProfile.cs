using Newtonsoft.Json.Linq;
using UnityEditor;

namespace VccMcp.Editor
{
    [InitializeOnLoad]
    internal sealed class AvatarProfile : ProjectTools
    {
        static AvatarProfile() => McpServer.Initialize(new AvatarProfile());
        readonly StandeePanel panel = new StandeePanel();

        internal override string Title => "VRChat Avatars";
        internal override string StatusTool => "avatar_status";
        internal override string Uri => "vcc-mcp://avatar/guide";
        internal override string Guide => AvatarTools.Guide;
        internal override object Catalog => AvatarTools.Catalog;
        internal override object Call(string name, JObject args) => AvatarTools.Call(name, args);
        internal override string[] Tabs { get; } = { "서버 · 세션", "에이전트", "2D 등신대" };
        internal override void DrawPanel() => panel.Draw();
    }
}
