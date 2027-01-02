using System;
using System.Linq;
using UnityEngine;
using Bone = UnityEngine.HumanBodyBones;

namespace VccMcp.Editor
{
    // Deterministic joint stress tests. Only ever pose an isolated prefab copy.
    // These cycles are not runtime controllers or recordings of VRChat IK.
    internal sealed class StandeeMotion
    {
        internal enum Pose { T, Walk, Run, Pickup, Sit }
        internal static readonly string[] Names = { "T 포즈", "걷기", "뛰기", "집기", "앉기" };
        internal static readonly float[] Seconds = { 2.5f, 1.12f, .72f, 3.2f, 3.4f };
        readonly Animator animator;
        readonly Transform[] bones;
        readonly Quaternion[] rotations;
        readonly Vector3[] positions;
        readonly Vector3[] grip = new Vector3[2];
        readonly Vector3[] palmNormal = new Vector3[2];
        readonly Bounds[] shoes = new Bounds[2];
        internal float Height { get; }
        internal bool Half => animator.avatar.name == StandeeHalf.AvatarName;
        internal Vector3 FeetCenter => (T(Bone.LeftFoot).position + T(Bone.RightFoot).position
            + Vector3.forward * (shoes[0].center.z + shoes[1].center.z)) * .5f;
        internal float FootDepth => Mathf.Max(shoes[0].size.z, shoes[1].size.z);
        internal float PropSize => .048f * Height;
        internal Quaternion PropRotation { get; private set; }
        internal Vector3 Target { get; private set; }
        internal Vector3 Palm { get; private set; }
        internal bool Held { get; private set; }
        Transform T(Bone key) => animator.GetBoneTransform(key);
        Transform Hip => T(Bone.Hips);

        internal StandeeMotion(GameObject copy)
        {
            animator = copy.GetComponent<Animator>();
            var skin = copy.GetComponentInChildren<SkinnedMeshRenderer>();
            if (!skin || !skin.sharedMesh || !animator || !animator.avatar || !animator.avatar.isHuman)
                throw new ArgumentException("관절형 등신대 프리팹을 선택하세요.");
            bones = skin.bones;
            rotations = bones.Select(b => b.localRotation).ToArray();
            positions = bones.Select(b => b.localPosition).ToArray();
            var mesh = skin.sharedMesh;
            Height = mesh.bounds.size.y;
            var vertices = mesh.vertices;
            var weights = mesh.boneWeights;
            var bind = mesh.bindposes;
            for (int i = 0; i < 2; i++)
            {
                int id = Array.IndexOf(bones, T(i == 0 ? Bone.RightHand : Bone.LeftHand));
                int foot = Array.IndexOf(bones, T(i == 0 ? Bone.RightFoot : Bone.LeftFoot));
                if (id < 0 || foot < 0) throw new ArgumentException("양손과 양발 본을 확인하세요.");
                var bounds = new Bounds(Vector3.zero, Vector3.zero);
                for (int j = 0; j < vertices.Length; ++j)
                {
                    if (weights[j].boneIndex0 == foot)
                        shoes[i].Encapsulate(bind[foot].MultiplyPoint3x4(vertices[j]));
                    if (weights[j].boneIndex0 == id)
                    {
                        bounds.Encapsulate(bind[id].MultiplyPoint3x4(vertices[j]));
                        if (j % 8 == 0 && j + 2 < vertices.Length)
                            palmNormal[i] = bind[id].MultiplyVector(vertices[j + 2] - vertices[j]).normalized;
                    }
                }
                grip[i] = bounds.center;
            }
        }

        internal void Sample(Pose pose, float phase, bool left = false)
        {
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i].localRotation = rotations[i];
                bones[i].localPosition = positions[i];
            }
            Held = false;
            float cycle = Mathf.Clamp01(phase);
            float t = Mathf.Min(cycle, 1 - cycle) * 2;
            if (pose == Pose.Walk || pose == Pose.Run)
            {
                if (!Half) Stride(cycle, pose == Pose.Run);
                return;
            }
            if (pose == Pose.Pickup)
            {
                Pick(t, left);
                return;
            }
            float blend = Mathf.SmoothStep(0, 1, t / .76f);
            if (pose == Pose.Sit)
            {
                Sit(blend);
                return;
            }
            foreach (var s in StandeeLayout.Sides)
            {
                var arm = T(s > 0 ? Bone.RightUpperArm : Bone.LeftUpperArm);
                var forearm = T(s > 0 ? Bone.RightLowerArm : Bone.LeftLowerArm);
                arm.rotation = Quaternion.Slerp(arm.rotation, Quaternion.identity, blend);
                forearm.localRotation = Quaternion.Slerp(forearm.localRotation, Quaternion.identity, blend);
            }
        }

        internal void RaiseShoulder(bool left, float degrees)
        {
            Sample(Pose.T, 0);
            var clavicle = T(left ? Bone.LeftShoulder : Bone.RightShoulder);
            clavicle.localRotation = Quaternion.AngleAxis((left ? -1 : 1) * degrees, Vector3.forward);
        }

        // Two-segment IK in the pole plane. Preserve both bone lengths even
        // at the extremes of the gait or when the hand approaches full reach.
        static void Solve(Transform a, Transform b, Transform c, Vector3 goal, Vector3 pole)
        {
            float u = Vector3.Distance(a.position, b.position);
            float v = Vector3.Distance(b.position, c.position);
            Vector3 ray = goal - a.position;
            float d = Mathf.Clamp(ray.magnitude, Mathf.Abs(u - v) + .00001f, u + v - .00001f);
            float along = (u * u - v * v + d * d) / (2 * d);
            Vector3 axis = ray.normalized;
            Vector3 bend = Vector3.ProjectOnPlane(pole, axis).normalized;
            Vector3 mid = axis * along + bend * Mathf.Sqrt(Mathf.Max(0, u * u - along * along));
            a.rotation = Quaternion.FromToRotation(b.position - a.position, mid) * a.rotation;
            b.rotation = Quaternion.FromToRotation(c.position - b.position, axis * d - mid) * b.rotation;
        }

        static void Swing(Transform bone, float degrees) =>
            bone.rotation = Quaternion.AngleAxis(degrees, Vector3.right) * bone.rotation;

        void Stride(float phase, bool run)
        {
            var leftFoot = T(Bone.LeftFoot).position;
            var rightFoot = T(Bone.RightFoot).position;
            float angle = phase * 2 * Mathf.PI;
            float bob = Mathf.Cos(2 * angle - (run ? 2.26f : .63f));
            float drop = run ? .051f + .027f * bob : .022f + .015f * bob;
            Hip.position += Height * new Vector3(.009f * Mathf.Sin(angle), -drop, 0);
            Hip.rotation = Quaternion.Euler(0, -4 * Mathf.Cos(angle), 0);
            T(Bone.Spine).rotation = Quaternion.Euler(run ? 11 : 4, (run ? 8 : 4) * Mathf.Cos(angle), 0);
            T(Bone.Head).rotation = Quaternion.identity;
            float support = run ? .36f : .60f;
            foreach (int s in StandeeLayout.Sides)
            {
                bool right = s > 0;
                float p = Mathf.Repeat(phase + (right ? 0 : .5f), 1);
                float swing = Mathf.InverseLerp(support, 1, p);
                float advance = p < support ? 1 - 2 * p / support : Mathf.SmoothStep(-1, 1, swing);
                float lift = Mathf.Sin(swing * Mathf.PI);
                Vector3 foot = right ? rightFoot : leftFoot;
                foot.z += Height * (run ? .168f : .141f) * advance;
                foot.y += Height * (run ? .19f : .061f) * lift * lift;
                // At toe-off the foot pitches down before the ankle rises.
                // Keep the lowest possible toe above the preview floor,
                // solving for the new ankle height before bending the knee.
                var pitch = Quaternion.Euler(lift * (run ? 37 : 14) * (1 - swing), 0, 0);
                var shoe = shoes[right ? 0 : 1];
                var toe = new Vector3(0, shoe.min.y, shoe.max.z);
                foot.y = Mathf.Max(foot.y, -(pitch * toe).y);
                var ankle = T(right ? Bone.RightFoot : Bone.LeftFoot);
                Solve(T(right ? Bone.RightUpperLeg : Bone.LeftUpperLeg),
                    T(right ? Bone.RightLowerLeg : Bone.LeftLowerLeg), ankle, foot,
                    Vector3.forward + s * .08f * Vector3.right);
                ankle.rotation = pitch;
                float arm = s * Mathf.Cos(angle + (run ? .35f : -.22f));
                Swing(T(right ? Bone.RightUpperArm : Bone.LeftUpperArm), run ? 18 + 43 * arm : 4 + 23 * arm);
                Swing(T(right ? Bone.RightLowerArm : Bone.LeftLowerArm), run ? -74 + 13 * arm : -15 + 6 * arm);
            }
        }

        void Pick(float t, bool left)
        {
            var a = T(left ? Bone.LeftUpperArm : Bone.RightUpperArm);
            var b = T(left ? Bone.LeftLowerArm : Bone.RightLowerArm);
            var c = T(left ? Bone.LeftHand : Bone.RightHand);
            float length = Vector3.Distance(a.position, b.position) + Vector3.Distance(b.position, c.position);
            float reach = Mathf.SmoothStep(0, 1, t / .53f);
            float lift = Mathf.SmoothStep(0, 1, (t - .56f) / .38f);
            var offset = grip[left ? 1 : 0];
            var start = c.rotation;
            var contact = Quaternion.AngleAxis(-73, Vector3.right) * start;
            var normal = contact * palmNormal[left ? 1 : 0];
            PropRotation = Quaternion.LookRotation(normal, contact * offset);
            var goal = a.position + length * new Vector3(left ? -.05f : .05f, -.34f, .87f);
            Target = goal + contact * offset;
            var initial = c.position - a.position;
            goal += length * lift * new Vector3(0, .59f, -.19f);
            var wrist = a.position + Vector3.Slerp(initial, goal - a.position, reach);
            var upper = a.rotation;
            var lower = b.localRotation;
            Solve(a, b, c, wrist, Vector3.down + (left ? -.6f : .6f) * Vector3.right);
            float fade = Mathf.SmoothStep(0, 1, reach * 4);
            a.rotation = Quaternion.Slerp(upper, a.rotation, fade);
            b.localRotation = Quaternion.Slerp(lower, b.localRotation, fade);
            c.rotation = Quaternion.Slerp(start, contact, reach);
            Palm = c.TransformPoint(offset);
            Held = t >= .53f;
            if (Held) Target = Palm;
            Target += normal * (.5f * PropSize);
        }

        void Sit(float t)
        {
            float ankle = T(Bone.RightFoot).position.y;
            float angle = 90 * t;
            foreach (int s in StandeeLayout.Sides)
            {
                bool r = s > 0;
                Swing(T(r ? Bone.RightUpperLeg : Bone.LeftUpperLeg), -angle);
                Swing(T(r ? Bone.RightLowerLeg : Bone.LeftLowerLeg), angle);
            }
            Hip.position += new Vector3(0, ankle - T(Bone.RightFoot).position.y, -.068f * Height * t);
            Swing(T(Bone.Spine), 14 * Mathf.Sin(Mathf.PI * t));
            T(Bone.Head).rotation = Quaternion.identity;
            foreach (int s in StandeeLayout.Sides)
            {
                bool r = s > 0;
                var knee = T(r ? Bone.RightLowerLeg : Bone.LeftLowerLeg);
                var thigh = T(r ? Bone.RightUpperLeg : Bone.LeftUpperLeg);
                var upper = T(r ? Bone.RightUpperArm : Bone.LeftUpperArm);
                var elbow = T(r ? Bone.RightLowerArm : Bone.LeftLowerArm);
                var wrist = T(r ? Bone.RightHand : Bone.LeftHand);
                var goal = Vector3.Lerp(thigh.position, knee.position, .47f) + Vector3.up * (.027f * Height);
                var arm = upper.rotation;
                var forearm = elbow.localRotation;
                var hand = wrist.rotation;
                Solve(upper, elbow, wrist, goal, Vector3.back + Vector3.right * s * .45f);
                upper.rotation = Quaternion.Slerp(arm, upper.rotation, t);
                elbow.localRotation = Quaternion.Slerp(forearm, elbow.localRotation, t);
                wrist.rotation = Quaternion.AngleAxis(-86 * t, Vector3.right) * hand;
            }
        }
    }
}
