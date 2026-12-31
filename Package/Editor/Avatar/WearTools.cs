using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace VccMcp.Editor
{
    // A review is bound to the exact draft and project state seen during inspection.
    internal sealed class WearReview
    {
        internal readonly string Id = Guid.NewGuid().ToString("N");
        internal readonly WearDraft Draft;
        internal readonly JObject Report;
        readonly JObject input;
        readonly string revision;

        internal WearReview(WearDraft draft)
        {
            Draft = draft;
            Report = WearPlan.Run(draft);
            input = WearInput.Write(draft);
            revision = WearPlan.Revision(draft);
        }

        internal JObject Execute(bool save, Action<GameObject> preview = null)
        {
            if (!JToken.DeepEquals(input, WearInput.Write(Draft)) || WearPlan.Revision(Draft) != revision)
                throw new InvalidOperationException("아바타 또는 착용 설정이 변경되었습니다. 다시 검사하세요.");
            return WearPlan.Run(Draft, save, preview, Report);
        }
    }

    internal static class WearTools
    {
        internal const string Prefix = "3davatar_wear_";
        internal const string Guide =
            "For multi-item outfits, hair and accessories first check 3davatar_status, outfit.available and the scene. " +
            "Use 3davatar_wear_analyze to discover actual renderer paths and roles. Call 3davatar_wear_plan with {} to read the current panel or supply one avatar and numbered slots. " +
            "Preserve manual choices in input. Only send panelRevision to replace the panel when asked. " +
            "Resolve by part and layer: Keep wins, then higher slot numbers replace matching parts. allowOverlap stacks that slot. Never assume input order or guess a hand/finger or attachment bone. " +
            "Review active parts, reasons, existing hidden renderers, shrink, heel pose and physics. Ask once about ambiguous targets, conflicts or indivisible parts. " +
            "Use existing toggles and shape keys only. Opt into flatFeet only for requested flat-shoe correction with supported keys. Never cut meshes, change weights, force bone transforms or transmit source assets. Follow each asset's license and delegation terms. " +
            "Only request 3davatar_wear_preview for an authorized rendered image. For analysis or preview only, stop before saving. " +
            "If requested to dress the avatar and canApply is true, call 3davatar_wear_apply once with the latest planId in this session. Re-plan after changes. " +
            "Use 3davatar_wear_validate with the returned prefab and receipt. Report choices and checks, including outstanding motion and FX checks. Never place, upload or publish automatically.";

        static readonly object prefab = new { type = "string", description = "Project asset path under Assets/ ending in .prefab" };
        static readonly object planId = new { type = "string", description = "ID from the latest successful wear plan" };
        static readonly object selection = new { type = "array", items = new { type = "string" }, uniqueItems = true,
            description = "Explicit selection instead of recommendations. [] preserves all originals." };
        static readonly object edits = new
        {
            type = "array", items = new { type = "object", required = new[] { "path" }, additionalProperties = false,
                properties = new {
                    path = new { type = "string", description = "Exact enabled renderer path from analyze. Root renderer uses a dot." },
                    role = new { type = "string", @enum = Enum.GetNames(typeof(WearRole)) },
                    area = new { type = "string", @enum = Enum.GetNames(typeof(WearArea)) },
                    mode = new { type = "string", @enum = Enum.GetNames(typeof(WearMode)) }
                } }
        };
        static readonly object slots = new
        {
            type = "array", minItems = 1, maxItems = WearPlan.MaxSlots,
            items = new { type = "object", required = new[] { "slot", "prefab" }, additionalProperties = false,
                properties = new {
                    slot = new { type = "integer", minimum = 1, maximum = WearPlan.MaxSlots }, prefab,
                    allowOverlap = new { type = "boolean", description = "Layer this item without displacing other parts." },
                    flatFeet = new { type = "boolean", description = "Only for active flat shoes. Reset supported heel pose and foot shrink keys on the copy. Default preserves the original." },
                    bone = new { type = "string", @enum = WearInput.Bones, description = "Rigid accessory attachment in authored pose. Omit for existing MA bindings." },
                    adjustSkirt = new { type = "boolean" }, parts = edits
                } }
        };
        internal static readonly object[] Catalog =
        {
            StandeeTools.Tool(Prefix + "analyze", "List a wearable's parts, original visibility, roles and areas. No scene changes.",
                new { prefab }, "prefab"),
            StandeeTools.Tool(Prefix + "plan", "Inspect a combination. {} reads the panel. Otherwise pass slots with prefab or instanceId. Saving requires canApply.",
                new { prefab, instanceId = new { type = "integer" }, slots, hide = selection, shrink = selection,
                    panelRevision = new { type = "integer", description = "Only to update the panel: supply the current revision. Omit for an independent plan." } }),
            StandeeTools.Tool(Prefix + "preview", "Return a rendered PNG of a resolved plan only when image sharing is authorized. Does not save.",
                new { planId, view = new { type = "string", @enum = new[] { "front", "side", "back" } } }, "planId"),
            StandeeTools.Tool(Prefix + "apply", "Save one new checked avatar prefab. Consumes planId. No placement or upload.",
                new { planId }, "planId"),
            StandeeTools.Tool(Prefix + "validate", "Reopen the saved prefab and check the active parts, references, MA connections and upload ID.",
                new { prefab, receipt = new { type = "object", description = "Unchanged receipt returned by wear_apply" } }, "prefab", "receipt")
        };

        internal static WearDraft Panel = new WearDraft { Slots = { new WearSlot { Number = 1 } } };
        internal static int PanelRevision { get; private set; }
        internal static WearReview PanelReview;
        internal static GameObject Result;
        // Independent plans belong to the caller. Clients can inspect a shared panel without
        // taking over another session's plan. Editing that panel invalidates every panel review.
        static readonly ConditionalWeakTable<McpServer.Client, WearReview> Plans = new ConditionalWeakTable<McpServer.Client, WearReview>();
        static readonly McpServer.Client Local = new McpServer.Client();
        static McpServer.Client Caller => McpServer.CallingClient ?? Local;

        static void ForgetPanelPlans()
        {
            foreach (var client in McpServer.Sessions.Append(Local))
                if (Plans.TryGetValue(client, out var review) && review.Draft == Panel) Plans.Remove(client);
        }

        internal static void Changed()
        {
            PanelRevision++;
            ForgetPanelPlans();
            PanelReview = null;
            Result = null;
        }

        internal static JObject SavePanel()
        {
            ForgetPanelPlans();
            return PanelReview.Execute(true);
        }

        static JObject Plan(JObject args)
        {
            bool panel = !args.HasValues;
            bool synchronize = args["panelRevision"] != null;
            if (synchronize && (args["panelRevision"].Type != JTokenType.Integer || (int)args["panelRevision"] != PanelRevision))
                throw new InvalidOperationException("패널이 변경되었습니다. 3davatar_wear_plan을 빈 인수로 다시 조회하세요.");
            var draft = panel ? Panel : WearInput.Parse(args);
            if (panel && (!draft.Avatar || !draft.Filled.Any()))
            {
                Plans.Remove(Caller);
                return new JObject { ["panelRevision"] = PanelRevision, ["input"] = WearInput.Write(draft),
                    ["canApply"] = false, ["message"] = "아바타와 착용 프리팹을 선택하세요." };
            }
            var review = new WearReview(draft);
            if (synchronize)
            {
                Changed();
                Panel = draft;
            }
            if (panel || synchronize) PanelReview = review;
            var response = (JObject)review.Report.DeepClone();
            Plans.Remove(Caller);
            if ((bool)response["canApply"]) Plans.Add(Caller, review);
            response["planId"] = (bool)response["canApply"] ? review.Id : null;
            response["input"] = WearInput.Write(draft);
            response["panelRevision"] = PanelRevision;
            return response;
        }

        internal static object Call(string name, JObject args)
        {
            OutfitTools.CheckEditor();
            switch (name)
            {
                case Prefix + "analyze":
                    WearInput.RequireFields(args, "prefab");
                    var slot = new WearSlot { Number = 1, Prefab = WearInput.Prefab(args["prefab"]) };
                    WearParts.Scan(slot);
                    var conflicts = new JArray();
                    WearResolver.Resolve(new[] { slot }, conflicts);
                    var info = WearPlan.Describe(slot);
                    info["conflicts"] = conflicts;
                    return info;
                case Prefix + "plan": return Plan(args);
                case Prefix + "validate":
                    WearInput.RequireFields(args, "prefab", "receipt");
                    return WearPlan.Validate((string)args["prefab"], args["receipt"] as JObject);
                case Prefix + "preview":
                case Prefix + "apply":
                    bool save = name == Prefix + "apply";
                    WearInput.RequireFields(args, save ? new[] { "planId" } : new[] { "planId", "view" });
                    if (!Plans.TryGetValue(Caller, out var review) || (string)args["planId"] != review.Id)
                        throw new ArgumentException("유효한 착용 계획이 없습니다. 3davatar_wear_plan으로 다시 검사하세요.");
                    if (!save)
                    {
                        ViewCapture image = null;
                        review.Execute(false, copy => image = OutfitPreviewWindow.Capture(copy, (string)args["view"] ?? "front"));
                        return image;
                    }
                    Plans.Remove(Caller);
                    if (review.Draft == Panel) ForgetPanelPlans();
                    var output = review.Execute(true);
                    if (review.Draft == Panel) Result = AssetDatabase.LoadAssetAtPath<GameObject>((string)output["prefab"]);
                    return output;
                default: throw McpServer.Tools.UnknownTool();
            }
        }
    }
}
