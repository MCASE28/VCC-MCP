using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace VccMcp.Editor
{
    // Coordinates are relative to the trimmed front view, with (0,0) at bottom left.
    // The avatar's own right is screen left, or +X in the Unity rig.
    internal sealed class StandeeLayout
    {
        internal enum Pin { Shoulder, Elbow, Wrist, Tip, Hip, Knee, Ankle }
        internal const int PinCount = 7;
        internal static readonly int[] Sides = { -1, 1 };
        internal static readonly string[] Labels = { "어깨", "팔꿈치", "손목", "손끝", "엉덩이", "무릎", "발목" };
        readonly Vector2[,] points = new Vector2[2, PinCount];

        internal static string Key(int side, Pin pin) => (side < 0 ? "left" : "right") + pin;
        internal Vector2 Get(int side, Pin pin) => points[side < 0 ? 0 : 1, (int)pin];
        internal float Y(int side, Pin pin) => Get(side, pin).y;
        internal float Radius(int side, Pin pin) => (1 - 2 * Get(side, pin).x) * side;
        internal float Seat => Y(1, Pin.Hip);
        internal float Shoulders => (Y(1, Pin.Shoulder) + Y(-1, Pin.Shoulder)) * .5f;
        internal void Set(int side, Pin pin, Vector2 value)
        {
            points[side < 0 ? 0 : 1, (int)pin] = value;
            if (pin == Pin.Hip) points[side < 0 ? 1 : 0, (int)pin].y = value.y;
        }

        internal JObject Describe()
        {
            var result = new JObject();
            foreach (int s in Sides)
            for (int i = 0; i < PinCount; ++i)
            {
                var p = Get(s, (Pin)i);
                result[Key(s, (Pin)i)] = new JArray(p.x, p.y);
            }
            return result;
        }

        internal void Apply(JObject overrides)
        {
            if (overrides == null) return;
            var keys = Describe();
            foreach (var field in overrides.Properties())
                if (keys[field.Name] == null) throw new ArgumentException("Unknown joint " + field.Name);
            float? seat = null;
            foreach (int s in Sides)
            for (int i = 0; i < PinCount; ++i)
            {
                var pin = (Pin)i;
                if (!overrides.TryGetValue(Key(s, pin), out var value)) continue;
                if (value is not JArray xy || xy.Count != 2 ||
                    xy.Any(t => t.Type != JTokenType.Float && t.Type != JTokenType.Integer))
                    throw new ArgumentException("Expected [x,y] for " + Key(s, pin));
                var point = new Vector2((float)xy[0], (float)xy[1]);
                if (pin == Pin.Hip)
                {
                    if (seat.HasValue && !Mathf.Approximately(seat.Value, point.y))
                        throw new ArgumentException("The two hip pins must share a height.");
                    seat = point.y;
                }
                Set(s, pin, point);
            }
        }

        internal void Validate()
        {
            foreach (int s in Sides)
            {
                for (int i = 0; i < PinCount; ++i)
                {
                    var p = (Pin)i;
                    if (!(Radius(s, p) > .005f && Radius(s, p) <= 1 && Y(s, p) >= 0 && Y(s, p) <= 1))
                        throw new ArgumentException(Key(s, p) + " 위치를 확인하세요. 앞면 그림에서 오른쪽이 캐릭터의 왼쪽입니다.");
                }
                if (!(Y(s, Pin.Shoulder) < .93f && Y(s, Pin.Shoulder) > Seat + .09f &&
                    Y(s, Pin.Elbow) < Y(s, Pin.Shoulder) - .025f && Y(s, Pin.Wrist) < Y(s, Pin.Elbow) - .025f &&
                    Y(s, Pin.Tip) < Y(s, Pin.Wrist) - .015f && Y(s, Pin.Tip) > Y(s, Pin.Knee) &&
                    Y(s, Pin.Knee) < Seat - .055f && Y(s, Pin.Ankle) < Y(s, Pin.Knee) - .055f && Y(s, Pin.Ankle) > .005f))
                    throw new ArgumentException("어깨 → 팔꿈치 → 손목 → 손끝, 엉덩이 → 무릎 → 발목 순으로 아래에 점을 놓으세요.");
            }
        }

        internal StandeeLayout(StandeeMask mask)
        {
            // A narrow row above the torso is usually the neck. Use silhouette gaps for
            // independent wrist/hand positions instead of assuming a particular drawing.
            float neck = .82f, best = float.MaxValue;
            for (int i = 72; i <= 89; ++i)
            {
                float y = i / 100f;
                float width = mask.Range(1, y).y + mask.Range(-1, y).y;
                float score = width + Mathf.Abs(y - .82f) * 3;
                if (width > .05f && score < best) { neck = y; best = score; }
            }
            float shoulder = neck - .05f;
            float seat = Mathf.Clamp(.54f + (neck - .82f) * .55f, .46f, .59f);
            foreach (int side in Sides)
            {
                void Put(Pin p, float radius, float y) =>
                    Set(side, p, new Vector2(.5f - side * .5f * Mathf.Clamp(radius, .04f, .99f), y));
                float tip = seat - .12f;
                for (int row = Mathf.RoundToInt((seat - .205f) * 300); row < (seat + .015f) * 300; ++row)
                {
                    float y = row / 300f;
                    if (mask.Gap(side, y, .65f) < 0 || mask.Gap(side, y + .012f, .65f) < 0) continue;
                    tip = y - .004f;
                    break;
                }
                float wrist = Mathf.Min(tip + .085f, shoulder - .11f);
                float elbow = (shoulder + wrist) * .5f;
                float shoulderX = Mathf.Clamp(mask.Range(side, shoulder).y * .78f, .23f, .83f);
                float gap = mask.Gap(side, wrist, .66f);
                float wristX = mask.Center(side, wrist, gap > 0 ? gap : .68f, 1, .83f);
                Put(Pin.Shoulder, shoulderX, shoulder);
                Put(Pin.Elbow, (mask.Range(side, elbow).y + shoulderX * .79f) * .5f, elbow);
                Put(Pin.Wrist, wristX, wrist);
                Put(Pin.Tip, mask.Center(side, tip + .02f, Mathf.Max(.42f, wristX - .19f), 1, wristX), tip);
                float knee = seat * .60f;
                float kneeX = mask.Center(side, knee, .01f, 1, .32f);
                Put(Pin.Hip, Mathf.Min(kneeX * .85f, shoulderX * .80f), seat);
                Put(Pin.Knee, kneeX, knee);
                Put(Pin.Ankle, mask.Center(side, .092f, .01f, 1, kneeX), .092f);
            }
        }
    }

    // Scan each half from the centre outwards. A mirrored rear view uses the same
    // anatomical side index. All widths returned here are fractions of the half-width.
    internal sealed class StandeeMask
    {
        readonly Color32[] pixels;
        readonly RectInt crop;
        readonly int width, mirror;
        internal int Rows => crop.height;
        internal StandeeMask(Texture2D image, RectInt rect, bool rear)
        {
            pixels = image.GetPixels32();
            crop = rect;
            width = image.width;
            mirror = rear ? -1 : 1;
        }

        bool Solid(int side, int x, float y)
        {
            int px = crop.x + (side * mirror > 0 ? (crop.width - 1) / 2 - x : crop.width / 2 + x);
            int py = crop.y + Mathf.Clamp((int)(y * crop.height), 0, crop.height - 1);
            return pixels[py * width + px].a >= 128;
        }

        internal Vector2 Range(int side, float y, float from = 0, float to = 1)
        {
            int half = (crop.width + 1) / 2;
            int l = Mathf.Clamp(Mathf.RoundToInt(from * half), 0, half);
            int r = Mathf.Clamp(Mathf.RoundToInt(to * half), 0, half);
            while (l < r && !Solid(side, l, y)) ++l;
            while (r > l && !Solid(side, r - 1, y)) --r;
            return new Vector2(l, r) / half;
        }

        // The centre of the crop can fall a few pixels inside one trouser leg.
        // Skip that sliver on the opposite side before looking up its contour.
        internal float Inseam(int side, float y)
        {
            int half = (crop.width + 1) / 2;
            int inner = 0;
            for (int i = 0; i < half * .04f; ++i)
                if (!Solid(side, i, y)) inner = i + 1;
            while (inner < half && !Solid(side, inner, y)) inner++;
            return inner / (float)half;
        }

        internal float Center(int side, float y, float from, float to, float fallback)
        {
            Vector2 span = Range(side, y, from, to);
            return span.y > span.x ? (span.y + span.x) * .5f : fallback;
        }

        // Take a small opaque sample inset from the edge. Do not bleed the transparent
        // background or outlines of individual fingers across the entire cut surface.
        internal Color EdgeColor(float x, float toward, float y)
        {
            int col(float t) => Mathf.Clamp((int)((1 - t * mirror) * .5f * crop.width), 0, crop.width - 1);
            int start = col(x), end = col(toward);
            int row = crop.y + Mathf.Clamp((int)(y * crop.height), 0, crop.height - 1);
            int length = Math.Abs(end - start);
            int inset = Mathf.Clamp(length / 5, 3, 14);
            Color sum = Color.clear;
            int samples = 0;
            for (int i = 0; i <= length && samples < inset; ++i)
            {
                var px = pixels[row * width + crop.x + start + Math.Sign(end - start) * i];
                if (px.a < 128) continue;
                if (samples >= 2 || length < 5) sum += (Color)px;
                ++samples;
            }
            if (length >= 5) samples -= 2;
            return samples > 0 ? sum / samples : Color.clear;
        }

        // The shoe wall spans much more than a cut edge. Sample the original
        // panel from this edge inward, staying inside this view of the atlas.
        internal Color SidePixel(Vector2 span, float y, float inset)
        {
            float x = Mathf.Lerp(span.x, span.y, inset);
            float u = Mathf.Clamp((1 - x * mirror) * .5f * crop.width - .5f, 0, crop.width - 1);
            float v = Mathf.Clamp(y * crop.height - .5f, 0, crop.height - 1);
            int i = (int)u, j = (int)v, pos = (crop.y + j) * width + crop.x + i;
            int right = i + 1 < crop.width ? 1 : 0;
            int up = j + 1 < crop.height ? width : 0;
            return Color.Lerp(Color.Lerp(pixels[pos], pixels[pos + right], u - i),
                Color.Lerp(pixels[pos + up], pixels[pos + up + right], u - i), v - j);
        }

        internal float Gap(int side, float y, float hint, bool sleeve = false)
        {
            int half = (crop.width + 1) / 2;
            int last = -1, count = 0;
            // With confirmed arm pins, narrow gaps and a fitted jacket are
            // useful evidence too. Keep automatic joint inference conservative.
            float best = -1, score = sleeve ? 0 : .015f;
            float penalty = sleeve ? .028f : .12f;
            for (int i = 0; i < half; ++i)
            {
                if (!Solid(side, i, y)) continue;
                float middle = (i + last + 1) * .5f / half;
                float gap = (i - last - 1f) / half;
                float confidence = gap - Mathf.Abs(middle - hint) * penalty;
                if (count >= .055f * half && i > (sleeve ? .32f : .48f) * half && middle > .29f &&
                    Mathf.Abs(middle - hint) < .32f && confidence > score &&
                    Range(side, y, (float)i / half).y * half - i >= Mathf.Max(2, .012f * half))
                {
                    best = middle;
                    score = confidence;
                }
                last = i;
                count++;
            }
            return best;
        }
    }
}
