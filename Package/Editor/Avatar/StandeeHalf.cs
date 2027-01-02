using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using Tracking = VRC.SDKBase.VRC_AnimatorTrackingControl.TrackingType;

namespace VccMcp.Editor
{
    // Bake the illustration's own rest pose and the same seated pose used in
    // the joint preview. VRChat still owns translation, hand IK and stations.
    internal static class StandeeHalf
    {
        internal const string AvatarName = "StandeeHalfHumanoid";

        // The SDK's default Additive layer can introduce idle movement on top
        // of the standing pose. Use an explicit empty state for Half only.
        internal static AnimatorController NoSway(string folder)
        {
            string path = folder + "/HalfNoSway.controller";
            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            var machine = controller.layers[0].stateMachine;
            machine.defaultState = machine.AddState("Still");
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                if (asset) AssetDatabase.SaveAssetIfDirty(asset);
            return controller;
        }

        internal static AnimatorController Create(VRCAvatarDescriptor descriptor, string folder)
        {
            var root = descriptor.gameObject;
            var animator = root.GetComponent<Animator>();
            var motion = new StandeeMotion(root);
            descriptor.autoFootsteps = false;
            descriptor.autoLocomotion = true;
            string path = folder + "/StandeeHalf.controller";
            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            controller.AddParameter("Seated", AnimatorControllerParameterType.Bool);
            controller.AddParameter(new AnimatorControllerParameter {
                name = "Grounded", type = AnimatorControllerParameterType.Bool, defaultBool = true });
            controller.AddParameter(new AnimatorControllerParameter {
                name = "Upright", type = AnimatorControllerParameterType.Float, defaultFloat = 1 });
            var sm = controller.layers[0].stateMachine;
            var stand = sm.AddState("Stand");
            var sit = sm.AddState("Sit");
            sm.defaultState = stand;
            using var handler = new HumanPoseHandler(animator.avatar, root.transform);
            try
            {
                stand.motion = Capture(handler, animator, folder, "Stand");
                motion.Sample(StandeeMotion.Pose.Sit, .5f);
                sit.motion = Capture(handler, animator, folder, "Sit");
            }
            finally { motion.Sample(StandeeMotion.Pose.Sit, 0); }

            foreach (var state in new[] { stand, sit })
            {
                var tracking = state.AddStateMachineBehaviour<VRCAnimatorTrackingControl>();
                tracking.trackingHip = tracking.trackingLeftFoot = tracking.trackingRightFoot = Tracking.Animation;
                tracking.trackingLeftHand = tracking.trackingRightHand = Tracking.Tracking;
            }
            // No velocity blend tree or airborne pose. Use hysteresis for
            // crouching and let an occupied station take precedence in air.
            AnimatorStateTransition Fade(AnimatorState from, AnimatorState to)
            {
                var transition = from.AddTransition(to);
                transition.hasExitTime = false;
                transition.hasFixedDuration = true;
                transition.duration = .22f;
                return transition;
            }
            Fade(stand, sit).AddCondition(AnimatorConditionMode.If, 0, "Seated");
            var crouch = Fade(stand, sit);
            crouch.AddCondition(AnimatorConditionMode.If, 0, "Grounded");
            crouch.AddCondition(AnimatorConditionMode.Less, .55f, "Upright");
            var rise = Fade(sit, stand);
            rise.AddCondition(AnimatorConditionMode.IfNot, 0, "Seated");
            rise.AddCondition(AnimatorConditionMode.Greater, .65f, "Upright");
            var jump = Fade(sit, stand);
            jump.AddCondition(AnimatorConditionMode.IfNot, 0, "Seated");
            jump.AddCondition(AnimatorConditionMode.IfNot, 0, "Grounded");
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                if (asset) AssetDatabase.SaveAssetIfDirty(asset);
            return controller;
        }

        static AnimationClip Capture(HumanPoseHandler handler, Animator animator, string folder, string name)
        {
            var pose = new HumanPose();
            handler.GetHumanPose(ref pose);
            var clip = new AnimationClip { name = "Half" + name, frameRate = 30 };
            void Hold(string key, float value) =>
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), key),
                    AnimationCurve.Constant(0, 1, value));
            var muscles = HumanTrait.MuscleName;
            for (int i = 0; i < muscles.Length; i++)
            {
                int bone = HumanTrait.BoneFromMuscle(i);
                if (bone < 0 || !animator.GetBoneTransform((HumanBodyBones)bone)) continue;
                Hold(muscles[i], pose.muscles[i]);
            }
            for (int axis = 0; axis < 3; ++axis) Hold("RootT." + "xyz"[axis], pose.bodyPosition[axis]);
            for (int axis = 0; axis < 4; ++axis) Hold("RootQ." + "xyzw"[axis], pose.bodyRotation[axis]);
            AssetDatabase.CreateAsset(clip, folder + "/" + clip.name + ".anim");
            return clip;
        }
    }
}
