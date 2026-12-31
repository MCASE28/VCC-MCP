using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Pin = VccMcp.Editor.StandeeLayout.Pin;

namespace VccMcp.Editor
{
    // Skin thin horizontal sections of the actual contour, not a full rectangular box.
    // The sides and end caps remain opaque when a plate is viewed edge-on.
    internal sealed class StandeeBoard
    {
        readonly StandeeLayout pins;
        readonly StandeeMask front, rear;
        readonly Rect frontUV, rearUV;
        readonly StandeeRig rig;
        readonly float halfDepth;
        readonly float handAngle;
        readonly bool rearHands;
        // Eight texels per wall. Two walls per strip, seven strips in total.
        const int Stripe = 8, AtlasWidth = Stripe * 14, AtlasHeight = 1024;
        readonly Color32[] rim = new Color32[AtlasWidth * AtlasHeight];
        int nextStripe;
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<BoneWeight> weights = new List<BoneWeight>();
        readonly List<int> faces = new List<int>(), edges = new List<int>();

        internal StandeeBoard(StandeeLayout layout, StandeeRig skeleton, StandeeMask frontMask,
            StandeeMask backMask, Rect frontRect, Rect backRect, float depth, bool handBackFromRear, float degrees)
        {
            pins = layout;
            rig = skeleton;
            front = frontMask;
            rear = backMask;
            frontUV = frontRect;
            rearUV = backRect;
            halfDepth = depth * .5f;
            // Swap artwork in place. Turning the plate another 180 degrees would
            // swing an off-centre fingertip to the wrong side of the wrist.
            rearHands = handBackFromRear;
            handAngle = degrees;
        }

        // When a transparent gap separates an arm from the body, follow that gap.
        // Through the shoulder and overlapping sleeves split along the inner arm.
        float Cut(StandeeMask mask, int s, float y)
        {
            float shoulder = pins.Y(s, Pin.Shoulder);
            float elbow = pins.Y(s, Pin.Elbow);
            float wrist = pins.Y(s, Pin.Wrist);
            if (y > shoulder + .02f || y < pins.Y(s, Pin.Tip)) return 1;
            float hint;
            if (y > elbow)
            {
                float t = Mathf.InverseLerp(elbow, shoulder, y);
                hint = Mathf.Lerp(pins.Radius(s, Pin.Elbow) - .225f, pins.Radius(s, Pin.Shoulder) - .10f, t);
            }
            else if (y > wrist)
            {
                float t = Mathf.InverseLerp(wrist, elbow, y);
                hint = Mathf.Lerp(pins.Radius(s, Pin.Wrist) - .12f, pins.Radius(s, Pin.Elbow) - .225f, t);
            }
            else hint = Mathf.Min(pins.Radius(s, Pin.Wrist), pins.Radius(s, Pin.Tip)) - .13f;
            float gap = mask.Gap(s, y, hint);
            if (gap >= 0) return gap;
            float outer = mask.Range(s, y).y;
            if (y < wrist && outer < hint + .01f) return 1;
            return Mathf.Lerp(Mathf.Clamp(hint, .065f, Mathf.Max(.065f, outer - .02f)),
                outer, Mathf.InverseLerp(shoulder, shoulder + .02f, y));
        }

        // x spans are in [-1,1]. Front art faces +Z, so its U coordinate decreases with X.
        Vector2 Span(StandeeMask mask, int side, float y, bool arm, bool hand, out Vector2 face)
        {
            // The printed faces meet at the same UV within the transparent gap. The
            // opaque rim must stay on the actual silhouette, never across the gap.
            if (side == 0)
            {
                float left = Cut(mask, -1, y), right = Cut(mask, 1, y);
                var edge = new Vector2(-mask.Range(-1, y, 0, left).y, mask.Range(1, y, 0, right).y);
                face = new Vector2(left < 1 ? -left : edge.x, right < 1 ? right : edge.y);
                return edge;
            }
            float split = Cut(mask, side, y);
            Vector2 span = arm ? mask.Range(side, y, split, 1) : mask.Range(side, y, 0, split);
            face = span;
            if (span.x >= span.y)
            {
                float mid = arm ? pins.Radius(side, y < pins.Y(side, Pin.Wrist) ? Pin.Tip : Pin.Shoulder)
                    : pins.Radius(side, Pin.Ankle);
                face = span = new Vector2(mid - .001f, mid + .001f);
            }
            else if (!hand && split < 1)
            {
                if (arm) face.x = split;
                else face.y = split;
            }
            if (side > 0) return span;
            face = new Vector2(-face.y, -face.x);
            return new Vector2(-span.y, -span.x);
        }

        static void Quad(List<int> list, int a, int b, int c, int d)
        {
            list.Add(a); list.Add(b); list.Add(c);
            list.Add(c); list.Add(d); list.Add(a);
        }

        void PaintRim(int column, int row, Vector2 span, float y, bool swap)
        {
            var a = front.EdgeColor(span.x, span.y, y);
            var b = rear.EdgeColor(span.x, span.y, y);
            if (swap) (a, b) = (b, a);
            if (a.a == 0) a = b;
            if (b.a == 0) b = a;
            if (a.a == 0 && row > 0)
            {
                Array.Copy(rim, (row - 1) * AtlasWidth + column, rim, row * AtlasWidth + column, Stripe);
                return;
            }
            for (int x = 0; x < Stripe; ++x)
            {
                Color tint = Color.Lerp(a, b, x / (Stripe - 1f));
                // Dark printed outline with a narrow highlight on the cut edge.
                float light = x == 0 || x == Stripe - 1 ? .49f : x == 1 ? 1.04f : .84f;
                tint = tint * light + new Color(.025f, .025f, .032f);
                tint.a = 1;
                rim[row * AtlasWidth + column + x] = tint;
            }
        }

        void Strip(int s, float bottom, float top, bool arm = false, bool hand = false)
        {
            bool swap = hand && rearHands;
            var mask = swap ? rear : front;
            // Sample both sides of a shared seam at exactly the same heights. Local
            // subdivision per strip left triangular holes where a sleeve touches the body.
            int rows = hand ? Mathf.Clamp(mask.Rows, 800, Mathf.FloorToInt((AtlasHeight - 3) / (top - bottom))) : 800;
            int first = Mathf.FloorToInt(rows * bottom);
            int count = Mathf.CeilToInt(rows * top) - first;
            Vector2 previous = default;
            int start = vertices.Count;
            int stripe = nextStripe;
            nextStripe += 2 * Stripe;
            // At a diagonal a full-width rim would read like a second thumb.
            float depth = hand ? Mathf.Min(halfDepth, .00155f * rig.Height) : halfDepth;
            float pivot = hand ? pins.Radius(s, Pin.Wrist) * s * rig.Width * .5f : 0;
            Quaternion turn = hand ? Quaternion.AngleAxis(handAngle * s, Vector3.up) : Quaternion.identity;
            for (int i = 0; i <= count; ++i)
            {
                float y = i == 0 ? bottom : i == count ? top : (float)(first + i) / rows;
                var edge = Span(mask, s, y, arm, hand, out var f);
                // Keep the same X across the plate so mismatched drawings do not stretch the back UVs.
                PaintRim(stripe, i, edge, y, swap);
                PaintRim(stripe + Stripe, i, new Vector2(edge.y, edge.x), y, swap);
                var w = s == 0 ? rig.Torso(y) : arm ? rig.Arm(s, y, hand) : rig.Leg(s, y);
                int at = vertices.Count;
                void Vertex(float x, float z, float u, Rect rect)
                {
                    var local = new Vector3(x * rig.Width * .5f - pivot, y * rig.Height, z);
                    vertices.Add(turn * local + Vector3.right * pivot);
                    uv.Add(new Vector2(rect.x + rect.width * u, rect.y + rect.height * y));
                    // A skirt or coat can cross the hip split. Share its centre seam
                    // until the source alpha separates the legs, even when they move apart.
                    weights.Add(s != 0 && !arm && Mathf.Abs(x) < .001f && y > pins.Y(s, Pin.Knee)
                        ? rig.Hem(y) : w);
                }
                float u = swap ? .5f : -.5f;
                Vertex(f.x, depth, .5f + u * f.x, swap ? rearUV : frontUV);
                Vertex(f.y, depth, .5f + u * f.y, swap ? rearUV : frontUV);
                Vertex(f.x, -depth, .5f - u * f.x, swap ? frontUV : rearUV);
                Vertex(f.y, -depth, .5f - u * f.y, swap ? frontUV : rearUV);
                // Duplicate the four vertices for independent edge UVs and flat face normals.
                for (int j = 0; j < 4; j++)
                {
                    var point = vertices[at + j];
                    if (!hand) point.x = edge[j % 2] * rig.Width * .5f;
                    vertices.Add(point);
                    weights.Add(weights[at + j]);
                    int x = stripe + (j % 2) * Stripe + (j >= 2 ? Stripe - 1 : 0);
                    uv.Add(new Vector2((x + .5f) / AtlasWidth, (i + .5f) / AtlasHeight));
                }
                if (i > 0)
                {
                    Quad(faces, at-8, at-7, at+1, at);
                    Quad(faces, at-5, at-6, at+2, at+3);
                    // The outside contour can jump from one fingertip to the next.
                    // Never stretch an opaque wall across the transparent gap.
                    float limit = 6 * rig.Height * (top - bottom) / (count * rig.Width);
                    if (!hand || Mathf.Abs(f.x - previous.x) <= limit)
                        Quad(edges, at-2, at-4, at+4, at+6);
                    if (!hand || Mathf.Abs(f.y - previous.y) <= limit)
                        Quad(edges, at-3, at-1, at+7, at+5);
                }
                previous = f;
            }
            int end = vertices.Count - 4;
            start += 4;
            Quad(edges, start+2, start+3, start+1, start);
            Quad(edges, end, end+1, end+3, end+2);
        }

        internal void Create(GameObject root, string folder, Material art)
        {
            Strip(0, pins.Seat, 1);
            foreach (int s in StandeeLayout.Sides)
            {
                Strip(s, 0, pins.Seat);
                Strip(s, pins.Y(s, Pin.Wrist), pins.Y(s, Pin.Shoulder) + .02f, true);
                Strip(s, pins.Y(s, Pin.Tip), pins.Y(s, Pin.Wrist), true, true);
            }
            var mesh = new Mesh { name = StandeeTools.RiggedMesh };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(faces, 0);
            mesh.SetTriangles(edges, 1);
            var bones = rig.Bones;
            mesh.bindposes = Array.ConvertAll(bones, t => t.worldToLocalMatrix * root.transform.localToWorldMatrix);
            mesh.boneWeights = weights.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, folder + "/StandeeBoard.asset");
            var tex = new Texture2D(AtlasWidth, AtlasHeight, TextureFormat.RGBA32, false)
                { name = "StandeeEdge", wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(rim);
            tex.Apply(false);
            AssetDatabase.CreateAsset(tex, folder + "/StandeeEdge.asset");
            var edge = new Material(Shader.Find("Unlit/Texture")) { mainTexture = tex };
            AssetDatabase.CreateAsset(edge, folder + "/StandeeEdge.mat");
            var panel = new GameObject(StandeeTools.RiggedMesh);
            panel.transform.SetParent(root.transform, false);
            var renderer = panel.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.bones = bones;
            renderer.rootBone = rig.Hips;
            renderer.sharedMaterials = new[] { art, edge };
            // Include the fully outstretched arms and seated feet in the culling volume.
            renderer.localBounds = new Bounds(Vector3.zero, Vector3.one * (2 * Mathf.Max(rig.Height, rig.Width)));
        }
    }
}
