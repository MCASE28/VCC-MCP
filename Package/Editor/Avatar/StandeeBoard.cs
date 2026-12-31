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
        readonly float handAngle, footAngle, toeLength;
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
        // Ten narrow side walls and four leg walls. Only projected shoes
        // need enough horizontal samples to carry the heel and sole artwork.
        const int Stripe = 8, ShoeStripe = 108, AtlasHeight = 1024;
        readonly int atlasWidth;
        Color32[] rim;
        int nextStripe, usedRows;
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<BoneWeight> weights = new List<BoneWeight>();
        readonly List<int> faces = new List<int>(), edges = new List<int>();

        internal StandeeBoard(StandeeLayout layout, StandeeRig skeleton, StandeeMask frontMask,
            StandeeMask backMask, Rect frontRect, Rect backRect, float depth, bool handBackFromRear,
            float handDegrees, float footDegrees, float toeMeters)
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
            handAngle = handDegrees;
            footAngle = footDegrees;
            toeLength = toeMeters;
            atlasWidth = Stripe * 10 + 4 * (toeLength > 0 ? ShoeStripe : Stripe);
            rim = new Color32[atlasWidth * AtlasHeight];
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

        static float Ease(float start, float end, float t) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, t));

        // Normalized height runs from the level sole (0) to the ankle (1).
        // Move the front and rear separately along the avatar's forward axis.
        // A displacement along the rotated normal would also splay the toes.
        Vector2 ShoeProfile(float h)
        {
            float toe = .17f * Ease(1, .68f, h) + .41f * Ease(.73f, .34f, h)
                + .42f * Ease(.435f, .185f, h) - .055f * Ease(.09f, 0, h);
            float heel = .20f * Ease(1, .68f, h) + .04f * Ease(.56f, .33f, h) - .035f * Ease(.09f, 0, h);
            return new Vector2(toe, -heel) * toeLength;
        }

        void PaintShoe(int column, int row, Vector2 a, Vector2 b, float y, float h)
        {
            // Wrap a narrow part of the front around the toe. Draw the rest
            // from the rear quarter, sampling farther in for the sole so a
            // dark contour or a shoelace cannot stretch over the whole side.
            float upper = Ease(.17f, .31f, h);
            float join = .094f + .059f * Ease(.57f, .26f, h);
            var fore = front.SidePixel(a, y, Mathf.Lerp(.25f, .085f, upper));
            for (int k = 0; k < ShoeStripe; ++k)
            {
                float u = k / (ShoeStripe - 1f);
                float inset = Mathf.Lerp(.374f, .093f + .274f * Ease(.16f, .97f, u), upper);
                var aft = rear.SidePixel(b, y, inset);
                var sample = Color.Lerp(fore, aft, Ease(join - .04f, join + .04f, u));
                float shade = Mathf.Lerp(.68f, .985f, Ease(0, .029f, Mathf.Min(u, 1-u))) * (1 - .09f * u);
                int at = row * atlasWidth + column + k;
                var color = Color.Lerp(rim[at], sample * shade, Mathf.Min(sample.a, Ease(.99f, .8f, h)));
                color.a = 1;
                rim[at] = color;
            }
        }

        void PaintRim(int column, int row, Vector2 span, float y, bool swap, int width)
        {
            var a = front.EdgeColor(span.x, span.y, y);
            var b = rear.EdgeColor(span.x, span.y, y);
            if (swap) (a, b) = (b, a);
            if (a.a == 0) a = b;
            if (b.a == 0) b = a;
            if (a.a == 0 && row > 0)
            {
                Array.Copy(rim, (row - 1) * atlasWidth + column, rim, row * atlasWidth + column, width);
                return;
            }
            for (int x = 0; x < width; ++x)
            {
                float u = x / (width - 1f);
                Color tint = Color.Lerp(a, b, u);
                // Dark printed outline with a narrow highlight on the cut edge.
                int edge = Mathf.RoundToInt(u * (Stripe - 1));
                float light = edge == 0 || edge == Stripe - 1 ? .49f : edge == 1 ? 1.04f : .84f;
                tint = tint * light + new Color(.025f, .025f, .032f);
                tint.a = 1;
                rim[row * atlasWidth + column + x] = tint;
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
            usedRows = Mathf.Max(usedRows, count + 1);
            int start = vertices.Count;
            int stripe = nextStripe;
            bool leg = s != 0 && !arm;
            int width = leg && toeLength > 0 ? ShoeStripe : Stripe;
            nextStripe += 2 * width;
            // At a diagonal a full-width rim would read like a second thumb.
            float depth = hand ? Mathf.Min(halfDepth, .00155f * rig.Height) : halfDepth;
            float ankle = leg ? pins.Y(s, Pin.Ankle) : 0;
            float band = leg ? Mathf.Min(.04f, (pins.Y(s, Pin.Knee) - ankle) * .25f) : 0;
            float center = hand || leg ? pins.Radius(s, hand ? Pin.Wrist : Pin.Ankle) * s * rig.Width * .5f : 0;
            var handTurn = hand ? Quaternion.AngleAxis(handAngle * s, Vector3.up) : Quaternion.identity;
            for (int i = 0; i <= count; ++i)
            {
                float y = i == 0 ? bottom : i == count ? top : (float)(first + i) / rows;
                // The shoe is part of the same continuous strip as the shin.
                // Turn every corner around the ankle on Y so the sole stays level.
                // Ease back to the original artwork above the ankle, below the knee.
                bool twist = leg && footAngle > 0 && y < ankle + band;
                float pivot = hand || twist ? center : 0;
                Quaternion turn = twist
                    ? Quaternion.AngleAxis(s * Mathf.SmoothStep(footAngle, 0, (y - ankle) / band), Vector3.up)
                    : handTurn;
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
                var reversed = new Vector2(a.y, a.x);
                PaintRim(stripe, i, a, y, swap, width);
                PaintRim(stripe + width, i, reversed, y, swap, width);
                var profile = Vector2.zero;
                if (leg && toeLength > 0 && y < ankle)
                {
                    float h = y / ankle;
                    profile = ShoeProfile(h);
                    // Smooth only the sampling coordinates. Keep the original
                    // contour, face UVs, ankle weights and shared rim vertices.
                    Vector2 heel = Vector2.zero;
                    for (int j = -3; j <= 3; ++j)
                        heel += Span(rear, s, Mathf.Clamp01(y + j / (float)BodyRows), false, false);
                    heel /= 7;
                    PaintShoe(stripe, i, a, heel, y, h);
                    PaintShoe(stripe + width, i, reversed, new Vector2(heel.y, heel.x), y, h);
                }
                var w = s == 0 ? rig.Torso(y) : arm ? rig.Arm(s, y, hand, false, top) : rig.Leg(s, y);
                var inner = arm ? rig.Arm(s, y, hand, true, top) :
                    s != 0 && release < 1 ? rig.Hem(s, y, release) : w;
                int at = vertices.Count;
                void Vertex(float x, float z, float u, Rect rect)
                {
                    var local = new Vector3(x * rig.Width * .5f - pivot, y * rig.Height, z);
                    var point = turn * local + Vector3.right * pivot;
                    point.z += z > 0 ? profile.x : profile.y;
                    vertices.Add(point);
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
                    int x = stripe + (j % 2) * width + (j >= 2 ? width - 1 : 0);
                    uv.Add(new Vector2((x + .5f) / atlasWidth, (i + .5f) / AtlasHeight));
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
            // Most rigs fit the wider side artwork into 512 rows. Preserve
            // the exact old atlas for flat feet, including its UV coordinates.
            int height = AtlasHeight;
            if (toeLength > 0 && usedRows <= AtlasHeight / 2)
            {
                height /= 2;
                Array.Resize(ref rim, atlasWidth * height);
                for (int i = 4; i < uv.Count; i += 8)
                    for (int j = 0; j < 4; ++j)
                        uv[i + j] = new Vector2(uv[i + j].x, uv[i + j].y * 2);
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
            var tex = new Texture2D(atlasWidth, height, TextureFormat.RGBA32, false)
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
