using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

/// <summary>
/// Self-contained analytical 3D model of the glabrous (palmar) surface of an adult human right hand.
/// Coordinate system (mm):
///   Origin (0, 0, 0) = Center of wrist crease
///   +X = Radial (toward Thumb / right side when viewing palmar face of right hand)
///   +Y = Distal (toward Fingertips)
///   +Z = Palmar / Volar (out of the palm toward viewer)
/// </summary>
public class ParametricHandSurface : IHandSurface
{
    private readonly List<PalmarSegment> _segments = new();

    private sealed class PalmarSegment
    {
        public HandZone Zone;
        public Vector3 Start;
        public Vector3 End;
        public float RadiusStart;
        public float RadiusEnd;
        public float PalmarArcHalfAngleRad;
        public bool IsFlatPalmarPatch;
        public float WidthX;
        public float LengthY;
        public Vector3 Center;
    }

    public ParametricHandSurface()
    {
        BuildRightHandSegments();
    }

    private void BuildRightHandSegments()
    {
        // 1. PALM REGIONS (Adult right hand: ~82 mm wide x ~98 mm long)
        _segments.Add(new PalmarSegment
        {
            Zone = HandZone.PalmCentral,
            IsFlatPalmarPatch = true,
            Center = new Vector3(-2f, 48f, 4f),
            WidthX = 44f,
            LengthY = 46f
        });

        _segments.Add(new PalmarSegment
        {
            Zone = HandZone.PalmDistal,
            IsFlatPalmarPatch = true,
            Center = new Vector3(-3f, 83f, 7f),
            WidthX = 76f,
            LengthY = 22f
        });

        _segments.Add(new PalmarSegment
        {
            Zone = HandZone.PalmThenar,
            IsFlatPalmarPatch = true,
            Center = new Vector3(24f, 34f, 9f),
            WidthX = 28f,
            LengthY = 44f
        });

        _segments.Add(new PalmarSegment
        {
            Zone = HandZone.PalmHypothenar,
            IsFlatPalmarPatch = true,
            Center = new Vector3(-29f, 36f, 8f),
            WidthX = 22f,
            LengthY = 50f
        });

        // 2. FOUR FINGERS (Index, Middle, Ring, Pinky) - 3 Phalanges each separated by joint creases
        AddFingerChain(
            baseStart: new Vector3(26f, 95f, 6f),
            dir: Vector3.Normalize(new Vector3(0.04f, 1.0f, 0.0f)),
            lengths: new[] { 26f, 22f, 19f },
            radii: new[] { 9.5f, 8.6f, 7.8f, 7.0f },
            zones: new[] { HandZone.IndexProximal, HandZone.IndexMiddle, HandZone.IndexDistalPad }
        );

        AddFingerChain(
            baseStart: new Vector3(7f, 97f, 7f),
            dir: new Vector3(0f, 1f, 0f),
            lengths: new[] { 29f, 25f, 20f },
            radii: new[] { 9.8f, 8.9f, 8.0f, 7.2f },
            zones: new[] { HandZone.MiddleProximal, HandZone.MiddleMiddle, HandZone.MiddleDistalPad }
        );

        AddFingerChain(
            baseStart: new Vector3(-12f, 95f, 6f),
            dir: Vector3.Normalize(new Vector3(-0.03f, 1.0f, 0.0f)),
            lengths: new[] { 27f, 23f, 19f },
            radii: new[] { 9.2f, 8.3f, 7.5f, 6.7f },
            zones: new[] { HandZone.RingProximal, HandZone.RingMiddle, HandZone.RingDistalPad }
        );

        AddFingerChain(
            baseStart: new Vector3(-30f, 89f, 5f),
            dir: Vector3.Normalize(new Vector3(-0.08f, 1.0f, 0.0f)),
            lengths: new[] { 21f, 17f, 16f },
            radii: new[] { 8.0f, 7.2f, 6.5f, 5.8f },
            zones: new[] { HandZone.PinkyProximal, HandZone.PinkyMiddle, HandZone.PinkyDistalPad }
        );

        // 3. THUMB (+X radial side, angled outward & slightly rotated palmarly)
        AddFingerChain(
            baseStart: new Vector3(39f, 46f, 8f),
            dir: Vector3.Normalize(new Vector3(0.55f, 0.82f, 0.14f)),
            lengths: new[] { 26f, 23f },
            radii: new[] { 11.0f, 10.0f, 8.8f },
            zones: new[] { HandZone.ThumbProximal, HandZone.ThumbDistalPad }
        );
    }

    private void AddFingerChain(Vector3 baseStart, Vector3 dir, float[] lengths, float[] radii, HandZone[] zones)
    {
        Vector3 current = baseStart;
        for (int i = 0; i < lengths.Length; i++)
        {
            Vector3 next = current + dir * lengths[i];
            _segments.Add(new PalmarSegment
            {
                Zone = zones[i],
                Start = current,
                End = next,
                RadiusStart = radii[i],
                RadiusEnd = radii[i + 1],
                PalmarArcHalfAngleRad = MathF.PI * 0.58f,
                IsFlatPalmarPatch = false
            });
            current = next + dir * 1.2f;
        }
    }

    public List<NeuronSeed> SampleNeuronSeeds(Random rng, float densityScale = 1.0f)
    {
        var seeds = new List<NeuronSeed>();

        foreach (var seg in _segments)
        {
            var param = PhysiologicalHandProfiles.GetParameters(seg.Zone);
            float targetDensityMm2 = (param.DensityUnitsPerCm2 / 100.0f) * densityScale;

            if (seg.IsFlatPalmarPatch)
            {
                float areaMm2 = seg.WidthX * seg.LengthY;
                int targetCount = Math.Max(1, (int)MathF.Round(areaMm2 * targetDensityMm2));
                var localPoints = GeneratePoisson2D(rng, seg.WidthX, seg.LengthY, targetCount);

                foreach (var pt2d in localPoints)
                {
                    float wx = seg.Center.X + (pt2d.X - seg.WidthX * 0.5f);
                    float wy = seg.Center.Y + (pt2d.Y - seg.LengthY * 0.5f);
                    float domeZ = seg.Center.Z + 1.5f * MathF.Cos((pt2d.X / seg.WidthX - 0.5f) * MathF.PI);
                    Vector3 pos = new(wx, wy, domeZ);
                    Vector3 normal = Vector3.Normalize(new Vector3((wx - seg.Center.X) * 0.01f, 0f, 1f));
                    seeds.Add(new NeuronSeed(pos, normal, param));
                }
            }
            else
            {
                float segLen = Vector3.Distance(seg.Start, seg.End);
                float avgRadius = 0.5f * (seg.RadiusStart + seg.RadiusEnd);
                float arcWidth = avgRadius * (2f * seg.PalmarArcHalfAngleRad);
                float areaMm2 = segLen * arcWidth;
                int targetCount = Math.Max(1, (int)MathF.Round(areaMm2 * targetDensityMm2));

                var uvPoints = GeneratePoisson2D(rng, segLen, 2f * seg.PalmarArcHalfAngleRad, targetCount);

                Vector3 axis = Vector3.Normalize(seg.End - seg.Start);
                Vector3 upPalmar = new(0f, 0f, 1f);
                Vector3 side = Vector3.Normalize(Vector3.Cross(upPalmar, axis));
                Vector3 palmarOrtho = Vector3.Normalize(Vector3.Cross(axis, side));

                foreach (var uv in uvPoints)
                {
                    float t = uv.X / segLen;
                    float theta = uv.Y - seg.PalmarArcHalfAngleRad;
                    float r = seg.RadiusStart + (seg.RadiusEnd - seg.RadiusStart) * t;

                    if (seg.Zone.ToString().EndsWith("DistalPad") && t > 0.72f)
                    {
                        float tipT = (t - 0.72f) / 0.28f;
                        r *= MathF.Sqrt(MathF.Max(0.08f, 1f - tipT * tipT * 0.85f));
                    }

                    Vector3 spinePt = Vector3.Lerp(seg.Start, seg.End, t);
                    Vector3 normal = Vector3.Normalize(palmarOrtho * MathF.Cos(theta) + side * MathF.Sin(theta));
                    Vector3 pos = spinePt + normal * r;

                    seeds.Add(new NeuronSeed(pos, normal, param));
                }
            }
        }

        return seeds;
    }

    public (Vector3 Position, Vector3 Normal) ProjectToSurface(Vector3 point, Vector3 hintNormal)
    {
        Vector3 bestPos = point;
        Vector3 bestNormal = Vector3.Normalize(hintNormal);
        float minDistSq = float.MaxValue;

        foreach (var seg in _segments)
        {
            if (seg.IsFlatPalmarPatch)
            {
                float halfW = seg.WidthX * 0.5f;
                float halfL = seg.LengthY * 0.5f;
                float cx = Math.Clamp(point.X, seg.Center.X - halfW, seg.Center.X + halfW);
                float cy = Math.Clamp(point.Y, seg.Center.Y - halfL, seg.Center.Y + halfL);
                float domeZ = seg.Center.Z + 1.5f * MathF.Cos(((cx - seg.Center.X) / seg.WidthX) * MathF.PI);
                Vector3 candidate = new(cx, cy, domeZ);
                float dSq = Vector3.DistanceSquared(point, candidate);
                if (dSq < minDistSq)
                {
                    minDistSq = dSq;
                    bestPos = candidate;
                    bestNormal = Vector3.Normalize(new Vector3((cx - seg.Center.X) * 0.01f, 0f, 1f));
                }
            }
            else
            {
                Vector3 ab = seg.End - seg.Start;
                float lenSq = ab.LengthSquared();
                float t = Math.Clamp(Vector3.Dot(point - seg.Start, ab) / lenSq, 0f, 1f);
                Vector3 spinePt = seg.Start + ab * t;
                float r = seg.RadiusStart + (seg.RadiusEnd - seg.RadiusStart) * t;
                if (seg.Zone.ToString().EndsWith("DistalPad") && t > 0.72f)
                {
                    float tipT = (t - 0.72f) / 0.28f;
                    r *= MathF.Sqrt(MathF.Max(0.08f, 1f - tipT * tipT * 0.85f));
                }

                Vector3 radial = point - spinePt;
                Vector3 n = radial.LengthSquared() > 1e-6f ? Vector3.Normalize(radial) : Vector3.Normalize(hintNormal);
                Vector3 candidate = spinePt + n * r;
                float dSq = Vector3.DistanceSquared(point, candidate);
                if (dSq < minDistSq)
                {
                    minDistSq = dSq;
                    bestPos = candidate;
                    bestNormal = n;
                }
            }
        }

        return (bestPos, bestNormal);
    }

    private static List<Vector2> GeneratePoisson2D(Random rng, float width, float height, int targetCount)
    {
        var points = new List<Vector2>(targetCount);
        float cellArea = (width * height) / targetCount;
        float minDist = MathF.Sqrt(cellArea) * 0.72f;
        float minDistSq = minDist * minDist;

        int maxAttempts = targetCount * 25;
        int attempts = 0;

        while (points.Count < targetCount && attempts < maxAttempts)
        {
            attempts++;
            var candidate = new Vector2((float)rng.NextDouble() * width, (float)rng.NextDouble() * height);
            bool valid = true;

            for (int i = 0; i < points.Count; i++)
            {
                if (Vector2.DistanceSquared(candidate, points[i]) < minDistSq)
                {
                    valid = false;
                    break;
                }
            }

            if (valid)
                points.Add(candidate);
        }

        return points;
    }
}
