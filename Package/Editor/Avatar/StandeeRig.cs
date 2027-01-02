using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using Pin = VccMcp.Editor.StandeeLayout.Pin;
using Layer = VRC.SDK3.Avatars.Components.VRCAvatarDescriptor.AnimLayerType;

namespace VccMcp.Editor
{
    internal sealed class StandeeRig
    {
        readonly List<Transform> bones = new List<Transform>();
        readonly Dictionary<string,int> ids = new Dictionary<string,int>();
        readonly StandeeLayout layout;
        internal readonly float Height, Width;
        internal Transform[] Bones => bones.ToArray();
        internal Transform Hips => bones[ids["Hips"]];
        internal static string Side(int s) => s < 0 ? "Left" : "Right";

        Vector3 Position(int s, Pin pin) => new Vector3(layout.Radius(s, pin) * s * Width * .5f,
            layout.Y(s, pin) * Height, 0);

        Transform Bone(string name, Transform parent, Vector3 position)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.position = position;
            ids.Add(name, bones.Count);
            bones.Add(t);
            return t;
        }

        internal StandeeRig(GameObject root, string folder, StandeeLayout pins, float height, float width, StandeeMode mode)
        {
            layout = pins;
            Height = height;
            Width = width;
            var up = Vector3.up * Height;
            var pelvis = Bone("Hips", root.transform, up * pins.Seat);
            var spine = Bone("Spine", pelvis, up * Mathf.Lerp(pins.Seat, pins.Shoulders, .33f));
            var chest = Bone("Chest", spine, up * Mathf.Lerp(pins.Seat, pins.Shoulders, .78f));
            var neck = Bone("Neck", chest, up * (pins.Shoulders + .027f));
            Bone("Head", neck, up * (pins.Shoulders + .061f));
            // Unity calibrates Humanoid axes from a straight T-pose. Bind the mesh
            // only after placing the joints back onto the illustration below.
            foreach (int s in StandeeLayout.Sides)
            {
                string side = Side(s);
                var shoulder = Position(s, Pin.Shoulder);
                var elbow = Position(s, Pin.Elbow);
                var wrist = Position(s, Pin.Wrist);
                var clavicle = Bone(side + "Shoulder", chest, new Vector3(shoulder.x * .44f, shoulder.y, 0));
                var upper = Bone(side + "UpperArm", clavicle, shoulder);
                var lower = Bone(side + "LowerArm", upper, upper.position + s * Vector3.right * Vector3.Distance(elbow, shoulder));
                Bone(side + "Hand", lower, lower.position + s * Vector3.right * Vector3.Distance(wrist, elbow));
                var hip = Position(s, Pin.Hip);
                var knee = Position(s, Pin.Knee);
                var ankle = Position(s, Pin.Ankle);
                var thigh = Bone(side + "UpperLeg", pelvis, hip);
                // SDK3 checks that the femur's local up axis points down relative to the hips.
                thigh.rotation = Quaternion.AngleAxis(180, Vector3.forward);
                var shin = Bone(side + "LowerLeg", thigh, hip + Vector3.down * Vector3.Distance(hip, knee));
                // Child orientation must match the world-space shin aim used for the bind pose.
                shin.rotation = Quaternion.identity;
                Bone(side + "Foot", shin, shin.position + Vector3.down * Vector3.Distance(knee, ankle));
            }

            var description = new HumanDescription
            {
                human = bones.Select(t => new HumanBone { boneName = t.name, humanName = t.name,
                    limit = new HumanLimit { useDefaultValues = true } }).ToArray(),
                skeleton = root.GetComponentsInChildren<Transform>().Select(t => new SkeletonBone
                {
                    name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale
                }).ToArray(),
                upperArmTwist = .5f, lowerArmTwist = .5f, upperLegTwist = .5f, lowerLegTwist = .5f,
                armStretch = .03f, legStretch = .03f, feetSpacing = 0, hasTranslationDoF = false
            };
            var avatar = AvatarBuilder.BuildHumanAvatar(root, description);
            if (!avatar || !avatar.isHuman || !avatar.isValid)
            {
                if (avatar) UnityEngine.Object.DestroyImmediate(avatar);
                throw new InvalidOperationException("Humanoid 생성 실패. 관절 표시와 원화 비율을 확인하세요.");
            }
            // Unity derives an imported Avatar's name from its asset filename.
            string assetName = mode == StandeeMode.Half ? StandeeHalf.AvatarName : "Humanoid";
            AssetDatabase.CreateAsset(avatar, folder + "/" + assetName + ".asset");
            root.AddComponent<Animator>().avatar = avatar;
            foreach (int s in StandeeLayout.Sides)
            {
                string side = Side(s);
                void Aim(string name, Vector3 axis, Pin start, Pin end)
                {
                    var calibration = name == "UpperLeg" ? Quaternion.AngleAxis(180, Vector3.forward) : Quaternion.identity;
                    bones[ids[side + name]].rotation = Quaternion.FromToRotation(axis, Position(s, end) - Position(s, start)) * calibration;
                }
                Aim("UpperArm", s * Vector3.right, Pin.Shoulder, Pin.Elbow);
                Aim("LowerArm", s * Vector3.right, Pin.Elbow, Pin.Wrist);
                Aim("UpperLeg", Vector3.down, Pin.Hip, Pin.Knee);
                Aim("LowerLeg", Vector3.down, Pin.Knee, Pin.Ankle);
                bones[ids[side + "Foot"]].rotation = Quaternion.identity;
            }
        }

        BoneWeight Mix(string a, string b, float t)
        {
            float w = Mathf.SmoothStep(0, 1, t);
            return new BoneWeight { boneIndex0 = ids[w > .5f ? b : a], weight0 = Mathf.Max(w, 1-w),
                boneIndex1 = ids[w > .5f ? a : b], weight1 = Mathf.Min(w, 1-w) };
        }

        internal BoneWeight Torso(float y)
        {
            float p = Mathf.InverseLerp(layout.Seat, layout.Shoulders, y);
            if (p < .35f) return Mix("Hips", "Spine", p / .35f);
            if (p < .78f) return Mix("Spine", "Chest", (p - .35f) / .43f);
            float dy = y - layout.Shoulders;
            if (dy < .035f) return Mix("Chest", "Neck", (dy - .014f) / .021f);
            return Mix("Neck", "Head", (dy - .035f) / .021f);
        }

        internal float Join(int s) => layout.Y(s, Pin.Shoulder) -
            Mathf.Min(.013f, (layout.Y(s, Pin.Shoulder) - layout.Y(s, Pin.Elbow)) * .16f);

        // Along the collar the sleeve and the torso must deform identically.
        // Fade the outer contour into the upper arm sooner than the armpit.
        internal BoneWeight Arm(int s, float y, bool hand, bool inner, float cap)
        {
            string side = Side(s);
            if (hand) return Mix(side + "Hand", side + "Hand", 0);
            float elbow = layout.Y(s, Pin.Elbow);
            float shoulder = layout.Y(s, Pin.Shoulder);
            float falloff = Mathf.Min(.052f, (shoulder - elbow) * .47f);
            if (y > shoulder - falloff)
            {
                float t = Mathf.InverseLerp(shoulder - falloff * .5f, cap, y);
                float amount = inner
                    ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(Join(s), shoulder - falloff, y))
                    : 1 - t * t;
                return Third(Torso(y), side + "UpperArm", amount);
            }
            return Mix(side + "UpperArm", side + "LowerArm", (elbow + .016f - y) / .032f);
        }

        BoneWeight Third(BoneWeight w, string bone, float amount)
        {
            if (amount <= 0) return w;
            w.weight0 *= 1 - amount;
            w.weight1 *= 1 - amount;
            w.boneIndex2 = ids[bone];
            w.weight2 = amount;
            if (w.weight2 > w.weight1)
            {
                (w.boneIndex1, w.boneIndex2) = (w.boneIndex2, w.boneIndex1);
                (w.weight1, w.weight2) = (w.weight2, w.weight1);
            }
            if (w.weight1 > w.weight0)
            {
                (w.boneIndex0, w.boneIndex1) = (w.boneIndex1, w.boneIndex0);
                (w.weight0, w.weight1) = (w.weight1, w.weight0);
            }
            return w;
        }

        internal BoneWeight Hem(int s, float y, float release)
        {
            var w = Mix("LeftUpperLeg", "RightUpperLeg", .5f + .5f * s * release);
            return Third(w, "Hips", 1 - Mathf.SmoothStep(0, 1, (layout.Seat - y) / .02f));
        }

        internal BoneWeight Leg(int s, float y)
        {
            string side = Side(s);
            if (y > layout.Seat - .02f) return Mix("Hips", side + "UpperLeg", (layout.Seat - y) / .02f);
            float knee = layout.Y(s, Pin.Knee);
            if (y > knee - .02f) return Mix(side + "UpperLeg", side + "LowerLeg", (knee + .02f - y) / .04f);
            return Mix(side + "LowerLeg", side + "Foot", (layout.Y(s, Pin.Ankle) + .015f - y) / .03f);
        }

        internal static void ConfigureMotion(VRCAvatarDescriptor descriptor, string folder, float strength, StandeeMode mode)
        {
            bool half = mode == StandeeMode.Half;
            if (!half && strength <= 0) return;
            var locomotion = half ? StandeeHalf.Create(descriptor, folder) : null;
            var additive = half ? StandeeHalf.NoSway(folder) : Idle(folder, strength);
            VRCAvatarDescriptor.CustomAnimLayer Slot(Layer type, AnimatorController controller = null) =>
                new VRCAvatarDescriptor.CustomAnimLayer { type = type, isDefault = !controller, animatorController = controller };
            descriptor.customizeAnimationLayers = true;
            descriptor.baseAnimationLayers = new[] { Slot(Layer.Base, locomotion), Slot(Layer.Additive, additive),
                Slot(Layer.Gesture), Slot(Layer.Action), Slot(Layer.FX) };
            descriptor.specialAnimationLayers = new[] { Slot(Layer.Sitting), Slot(Layer.TPose), Slot(Layer.IKPose) };
        }

        static AnimatorController Idle(string folder, float strength)
        {
            // Tiny muscle deltas only. Never take over the Base locomotion, IK or Sitting controllers.
            var clip = new AnimationClip { name = "StandeeIdle", frameRate = 30 };
            void Sway(string muscle, float amplitude)
            {
                var curve = new AnimationCurve(new Keyframe(0, 0, amplitude, amplitude),
                    new Keyframe(1.3f, amplitude), new Keyframe(2.6f, 0, -amplitude, -amplitude),
                    new Keyframe(3.9f, -amplitude), new Keyframe(5.2f, 0, amplitude, amplitude));
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), muscle), curve);
            }
            foreach (int side in StandeeLayout.Sides)
            {
                Sway(Side(side) + " Arm Front-Back", side * .0024f * strength);
                Sway(Side(side) + " Upper Leg Front-Back", -side * .00085f * strength);
            }
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            AnimationUtility.SetAdditiveReferencePose(clip, clip, 0);
            AssetDatabase.CreateAsset(clip, folder + "/StandeeIdle.anim");
            string path = folder + "/StandeeIdle.controller";
            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            controller.AddParameter("Seated", AnimatorControllerParameterType.Bool);
            controller.AddParameter("VelocityMagnitude", AnimatorControllerParameterType.Float);
            var sm = controller.layers[0].stateMachine;
            var idle = sm.AddState("Idle");
            idle.motion = clip;
            var paused = sm.AddState("Moving or seated");
            sm.defaultState = idle;
            AnimatorStateTransition Fade(AnimatorState a, AnimatorState b)
            {
                var t = a.AddTransition(b);
                t.hasExitTime = false;
                t.hasFixedDuration = true;
                t.duration = .18f;
                return t;
            }
            Fade(idle, paused).AddCondition(AnimatorConditionMode.If, 0, "Seated");
            Fade(idle, paused).AddCondition(AnimatorConditionMode.Greater, .12f, "VelocityMagnitude");
            var resume = Fade(paused, idle);
            resume.AddCondition(AnimatorConditionMode.IfNot, 0, "Seated");
            resume.AddCondition(AnimatorConditionMode.Less, .08f, "VelocityMagnitude");
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                if (asset) AssetDatabase.SaveAssetIfDirty(asset);
            return controller;
        }
    }
}
