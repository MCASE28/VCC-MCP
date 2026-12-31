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
        readonly OutfitPanel outfit = new OutfitPanel();
        internal override string ToolPatterns => "2davatar_* / 3davatar_*";
        internal override string FirstCall => "2davatar_status / 3davatar_status";
        internal override string Title => "VRChat Avatars";
        internal override string ProjectType => "avatar";
        internal override string SdkPackage => "com.vrchat.avatars";
        internal override string ToolPrefix => StandeeTools.Prefix;
        protected override string Workflow => StandeeTools.Guide + " " + WearTools.Guide + " " + OutfitTools.Guide + " " + VSeeFaceTools.Guide;
        internal override object Catalog => StandeeTools.Catalog.Concat(WearTools.Catalog).Concat(OutfitTools.Catalog).Concat(VSeeFaceTools.Catalog).ToArray();
        internal override object Call(string name, JObject args)
        {
            if (name?.StartsWith(WearTools.Prefix, System.StringComparison.Ordinal) == true) return WearTools.Call(name, args);
            if (name?.StartsWith(OutfitTools.Prefix, System.StringComparison.Ordinal) == true) return OutfitTools.Call(name, args);
            if (name?.StartsWith(VSeeFaceTools.Prefix, System.StringComparison.Ordinal) == true) return VSeeFaceTools.Call(name, args);
            return StandeeTools.Call(name, args);
        }
        internal override string[] Tabs { get; } = { "서버", "세션" };
        internal override string[] CreationTabs { get; } = { "2D 등신대 제작", "3D 뚜따", "3D 컨버팅" };
        internal override void DrawPanel(int page)
        {
            if (page == 0) panel.Draw();
            else if (page == 1) outfit.Draw();
            else if (page == 2) conversion.Draw();
        }
    }
}
