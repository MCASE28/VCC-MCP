using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using VccMcp.Conversion;

namespace VccMcp.Editor
{
    [InitializeOnLoad]
    internal static class VSeeFaceBridge
    {
        static VSeeFaceBridge()
        {
            VSeeFaceTools.Analyze = Inspect;
            VSeeFaceTools.ConvertAvatar = Export;
        }

        static object Inspect(GameObject root)
        {
            var a = VrcAvatarAnalysis.Analyze(root);
            return new
            {
                a.LipSyncSource, vowels = a.Vowels.ToDictionary(v => v.Key.ToString(),
                    v => v.Value.Select(shape => shape.ShapeName).ToArray()),
                a.BlinkShape, a.BlinkLeftShape, a.BlinkRightShape, a.LookUpShape, a.LookDownShape,
                eyeBones = a.LeftEye && a.RightEye, a.PhysBoneCount, a.ColliderCount, a.InactiveRendererCount,
                emotions = ShapeNameHeuristics.GuessEmotions(a.Candidates).ToDictionary(k => k.Key.ToString(), k => k.Value.Name),
                a.Warnings, a.Notes
            };
        }

        static JObject Export(GameObject root, string author, string title, string output, VSeeFaceTools.Destination target)
        {
            var a = VrcAvatarAnalysis.Analyze(root);
            var emotions = ShapeNameHeuristics.GuessEmotions(a.Candidates);
            var options = new ConversionOptions
            {
                // Keep morphs without VRM preset or FX bindings for Warudo's blendshape controls.
                ReduceBlendshape = target == VSeeFaceTools.Destination.VSeeFace,
                OutputFolder = VSeeFaceTools.Folder(target), OutputName = output, Title = title, Author = author,
                Blink = a.BlinkShape, BlinkLeft = a.BlinkLeftShape, BlinkRight = a.BlinkRightShape,
                LookUp = a.LookUpShape, LookDown = a.LookDownShape, Emotions = emotions,
                Customs = new HashSet<ExpressionCandidate>(a.Candidates.Where(c => !emotions.ContainsValue(c)))
            };
            var result = VrcToVrmConverter.Convert(root, a, options);
            if (!result.Success || result.Log.Any(l => l.StartsWith("[Validate:Error]")))
                throw new InvalidOperationException("Conversion failed in " + options.OutputFolder + "/" + output +
                    "\n" + string.Join("\n", result.Log));
            return JObject.FromObject(new { vrm = result.VrmPath, setupPrefab = result.PrefabPath,
                preserveExtraShapes = !options.ReduceBlendshape, warnings = a.Warnings, log = result.Log });
        }
    }
}
