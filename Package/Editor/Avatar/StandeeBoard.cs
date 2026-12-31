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
        readonly float inseam;
        const int BodyRows = 800;
        readonly Sleeve[,] sleeves = new Sleeve[2,2];
        sealed class Sleeve
        {
            internal float top;
            internal readonly float[] split = new float[BodyRows + 1];
        }
        Sleeve Arm(StandeeMask mask, int side) => sleeves[mask == front ? 0 : 1, side < 0 ? 0 : 1];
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
            // One stable split for both legs. Independent per-row alpha tests
            // otherwise detach and rejoin a hem as the legs pass one another.
            float knee = Mathf.Max(pins.Y(-1, Pin.Knee), pins.Y(1, Pin.Knee));
            inseam = pins.Seat;
            while (inseam > knee + .05f && front.Inseam(-1, inseam) + front.Inseam(1, inseam) < .04f)
                inseam -= 1f / BodyRows;
            foreach (int side in StandeeLayout.Sides)
            {
                int i = side < 0 ? 0 : 1;
                sleeves[0,i] = TraceSleeve(front, side);
                sleeves[1,i] = TraceSleeve(rear, side);
            }
        }

        // Follow the transparent channel upwards from the wrist. Interpolate
        // through short occlusions instead of repeatedly cutting into the coat.
        Sleeve TraceSleeve(StandeeMask mask, int s)
        {
            float shoulder = pins.Y(s, Pin.Shoulder);
            float elbow = pins.Y(s, Pin.Elbow);
            float wrist = pins.Y(s, Pin.Wrist);
            var sleeve = new Sleeve();
            int first = Mathf.FloorToInt(wrist * BodyRows);
            int end = Mathf.CeilToInt(shoulder * BodyRows);
            int lastGap = -1;
            for (int row = first; row <= end; row++)
            {
                float y = row / (float)BodyRows;
                float hint = y > elbow
                    ? Mathf.Lerp(pins.Radius(s, Pin.Elbow) - .225f, pins.Radius(s, Pin.Shoulder) - .06f, Mathf.InverseLerp(elbow, shoulder, y))
                    : Mathf.Lerp(pins.Radius(s, Pin.Wrist) - .12f, pins.Radius(s, Pin.Elbow) - .225f, Mathf.InverseLerp(wrist, elbow, y));
                float gap = mask.Gap(s, y, hint, true);
                sleeve.split[row] = gap >= 0 ? gap : hint;
                if (gap < 0) continue;
                if (lastGap >= 0 && row - lastGap < BodyRows * .04f)
                    for (int j = lastGap + 1; j < row; j++)
                        sleeve.split[j] = Mathf.Lerp(sleeve.split[lastGap], gap, Mathf.InverseLerp(lastGap, row, j));
                lastGap = row;
            }
            float anchor = Mathf.Clamp(pins.Radius(s, Pin.Shoulder) - .045f, .065f, .95f);
            int start = Mathf.Max(first, lastGap, Mathf.RoundToInt((shoulder - .13f) * BodyRows));
            int top = end;
            if (mask == front)
            {
                while (top < (shoulder + .045f) * BodyRows && front.Range(s, top / (float)BodyRows).y > anchor * .75f)
                    ++top;
            }
            else top = Mathf.RoundToInt(Arm(front, s).top * BodyRows);
            sleeve.top = top / (float)BodyRows;
            // Taper the cut towards the collar so a raised clavicle can pull
            // from a wider patch of fabric without opening a slit in the chest.
            for (int j = start + 1; j <= top; ++j)
            {
                float t = Mathf.InverseLerp(start, end, j);
                float collar = Mathf.SmoothStep(1f, .75f, Mathf.InverseLerp(rig.Join(s) * BodyRows, top, j));
                sleeve.split[j] = Mathf.SmoothStep(sleeve.split[start], anchor, t) * collar;
            }
            return sleeve;
        }

        float Cut(StandeeMask mask, int s, float y)
        {
            var sleeve = Arm(mask, s);
            if (y >= sleeve.top || y < pins.Y(s, Pin.Tip)) return 1;
            if (y >= pins.Y(s, Pin.Wrist))
                return Mathf.Clamp(sleeve.split[Mathf.RoundToInt(y * BodyRows)], .025f, 1);
            float hint = Mathf.Min(pins.Radius(s, Pin.Wrist), pins.Radius(s, Pin.Tip)) - .13f;
            float gap = mask.Gap(s, y, hint);
            if (gap >= 0) return gap;
            float outer = mask.Range(s, y).y;
            if (outer < hint + .01f) return 1;
            return Mathf.Clamp(hint, .065f, Mathf.Max(.065f, outer - .02f));
        }

        // x spans are in [-1,1]. Front art faces +Z, so its U coordinate decreases with X.
        Vector2 Span(StandeeMask mask, int side, float y, bool arm, bool hand)
        {
            if (side == 0)
            {
                float left = Cut(mask, -1, y), right = Cut(mask, 1, y);
                return new Vector2(-mask.Range(-1, y, 0, left).y, mask.Range(1, y, 0, right).y);
            }
            float split = Cut(mask, side, y);
            float from = !arm && y > pins.Y(side, Pin.Knee) ? mask.Inseam(side, y) : 0;
            Vector2 span = arm ? mask.Range(side, y, split, 1) : mask.Range(side, y, from, split);
            if (span.x >= span.y)
            {
                float mid = arm ? pins.Radius(side, y < pins.Y(side, Pin.Wrist) ? Pin.Tip : Pin.Shoulder)
                    : pins.Radius(side, Pin.Ankle);
                span = new Vector2(mid - .001f, mid + .001f);
                if (arm && !hand && y >= pins.Y(side, Pin.Shoulder))
                    span = Vector2.one * mask.Range(side, y).y;
            }
            if (side > 0) return span;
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
            int rows = hand ? Mathf.Clamp(mask.Rows, BodyRows, Mathf.FloorToInt((AtlasHeight - 3) / (top - bottom))) : BodyRows;
            int first = Mathf.FloorToInt(rows * bottom);
            int count = Mathf.CeilToInt(rows * top) - first;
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
                // The drawings may have different armpits. Stretch their printed
                // contours onto one plate rather than sampling clear background.
                var a = Span(mask, s, y, arm, hand);
                var b = Span(swap ? front : rear, s, y, arm, hand);
                float release = Mathf.Clamp01((inseam - y) / .024f);
                if (s == 0)
                {
                    // Preserve the original head and hair artwork above the shoulders.
                    float high = Mathf.Max(Arm(front, -1).top, Arm(front, 1).top);
                    b = Vector2.Lerp(b, a, Mathf.InverseLerp(high, high + .015f, y));
                }
                var f = a;
                int inside = s > 0 ? 0 : 1;
                if (!arm && s != 0) f[inside] *= Mathf.SmoothStep(0, 1, release);
                if (arm && !hand && y >= rig.Join(s))
                {
                    // Match the torso edge exactly. Even a transparent source gap
                    // must not break the shoulder when the upper arm rotates.
                    f[inside] = Span(front, 0, y, false, false)[1-inside];
                }
                PaintRim(stripe, i, a, y, swap);
                PaintRim(stripe + Stripe, i, new Vector2(a.y, a.x), y, swap);
                var w = s == 0 ? rig.Torso(y) : arm ? rig.Arm(s, y, hand, false, top) : rig.Leg(s, y);
                var inner = arm ? rig.Arm(s, y, hand, true, top) :
                    s != 0 && release < 1 ? rig.Hem(s, y, release) : w;
                int at = vertices.Count;
                void Vertex(float x, float z, float u, Rect rect)
                {
                    var local = new Vector3(x * rig.Width * .5f - pivot, y * rig.Height, z);
                    vertices.Add(turn * local + Vector3.right * pivot);
                    uv.Add(new Vector2(rect.x + rect.width * u, rect.y + rect.height * y));
                    // A skirt or coat can cross the hip split. Share its centre seam
                    // until the source alpha separates the legs, even when they move apart.
                    weights.Add(x == f[inside] ? inner : w);
                }
                float u = swap ? .5f : -.5f;
                Vertex(f.x, depth, .5f + u * a.x, swap ? rearUV : frontUV);
                Vertex(f.y, depth, .5f + u * a.y, swap ? rearUV : frontUV);
                Vertex(f.x, -depth, .5f - u * b.x, swap ? frontUV : rearUV);
                Vertex(f.y, -depth, .5f - u * b.y, swap ? frontUV : rearUV);
                // Duplicate the four vertices for independent edge UVs and flat face normals.
                for (int j = 0; j < 4; j++)
                {
                    vertices.Add(vertices[at + j]);
                    weights.Add(weights[at + j]);
                    int x = stripe + (j % 2) * Stripe + (j >= 2 ? Stripe - 1 : 0);
                    uv.Add(new Vector2((x + .5f) / AtlasWidth, (i + .5f) / AtlasHeight));
                }
                if (i > 0)
                {
                    Quad(faces, at-8, at-7, at+1, at);
                    Quad(faces, at-5, at-6, at+2, at+3);
                    // Keep the side wall continuous across fingertip steps.
                    // Missing rows are visible when the hand turns edge-on.
                    Quad(edges, at-2, at-4, at+4, at+6);
                    Quad(edges, at-3, at-1, at+7, at+5);
                }
            }
            int end = vertices.Count - 4;
            start += 4;
            if (!arm || hand) Quad(edges, start+2, start+3, start+1, start);
            if (!hand) Quad(edges, end, end+1, end+3, end+2);
        }

        // The hand stays a single angled plate. Twist the last rows of fabric to
        // meet it, including the two rim strips. Shared weights close the cuff
        // even when hand tracking rotates the wrist independently of the elbow.
        void JoinCuff(int cuff, int hand)
        {
            float wrist = vertices[hand].y;
            float band = rig.Height * .012f;
            for (int row = cuff; row < vertices.Count && vertices[row].y < wrist + band; row += 8)
            {
                float dy = vertices[row].y - wrist;
                float t = Mathf.SmoothStep(0, 1, dy / band);
                for (int j = 0; j < 8; j++)
                {
                    vertices[row+j] = Vector3.Lerp(vertices[hand+j] + Vector3.up * dy, vertices[row+j], t);
                    if (row == cuff) weights[row+j] = weights[hand+j];
                }
            }
        }

        internal void Create(GameObject root, string folder, Material art)
        {
            Strip(0, pins.Seat, 1);
            foreach (int s in StandeeLayout.Sides)
            {
                Strip(s, 0, pins.Seat);
                Strip(s, pins.Y(s, Pin.Tip), pins.Y(s, Pin.Wrist), true, true);
                int cuff = vertices.Count;
                Strip(s, pins.Y(s, Pin.Wrist), Arm(front, s).top, true);
                JoinCuff(cuff, cuff - 8);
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
