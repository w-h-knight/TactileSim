using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

/// <summary>
/// Continuous 360-degree 3D model of an adult human right hand with true hemispherical
/// fingertip/thumb caps (eliminating polar bald spots) and O(1) spatial hash saturation.
/// </summary>
public class ParametricHandSurface : IHandSurface
{
    private readonly List<DigitCapsule> _digits = new();

    private sealed class DigitCapsule
    {
        public string Name = "";
        public Vector3 BaseStart;
        public Vector3 Direction;
        public float[] SegmentLengths = Array.Empty<float>();
        public float[] Radii = Array.Empty<float>();
        public HandZone[] PalmarZones = Array.Empty<HandZone>();
        public float TotalCylinderLength;
    }

    public ParametricHandSurface()
    {
        BuildRightHandGeometry();
    }

    private void BuildRightHandGeometry()
    {
        AddDigit("Index", new Vector3(26f, 92f, 0f), Vector3.Normalize(new Vector3(0.05f, 1.0f, 0.0f)),
            new[] { 27f, 23f, 14f }, new[] { 9.5f, 8.6f, 7.8f, 6.8f },
            new[] { HandZone.IndexProximal, HandZone.IndexMiddle, HandZone.IndexDistalPad });

        AddDigit("Middle", new Vector3(7f, 95f, 0f), new Vector3(0f, 1f, 0f),
            new[] { 30f, 26f, 15f }, new[] { 9.8f, 8.9f, 8.0f, 7.0f },
            new[] { HandZone.MiddleProximal, HandZone.MiddleMiddle, HandZone.MiddleDistalPad });

        AddDigit("Ring", new Vector3(-12f, 92f, 0f), Vector3.Normalize(new Vector3(-0.04f, 1.0f, 0.0f)),
            new[] { 28f, 24f, 14f }, new[] { 9.2f, 8.3f, 7.5f, 6.5f },
            new[] { HandZone.RingProximal, HandZone.RingMiddle, HandZone.RingDistalPad });

        AddDigit("Pinky", new Vector3(-30f, 86f, 0f), Vector3.Normalize(new Vector3(-0.09f, 1.0f, 0.0f)),
            new[] { 22f, 18f, 12f }, new[] { 8.0f, 7.2f, 6.5f, 5.6f },
            new[] { HandZone.PinkyProximal, HandZone.PinkyMiddle, HandZone.PinkyDistalPad });

        AddDigit("Thumb", new Vector3(36f, 44f, 2f), Vector3.Normalize(new Vector3(0.56f, 0.81f, 0.14f)),
            new[] { 27f, 16f }, new[] { 11.2f, 10.0f, 8.6f },
            new[] { HandZone.ThumbProximal, HandZone.ThumbDistalPad });
    }

    private void AddDigit(string name, Vector3 start, Vector3 dir, float[] lengths, float[] radii, HandZone[] zones)
    {
        float total = 0f;
        foreach (var l in lengths) total += l;
        _digits.Add(new DigitCapsule
        {
            Name = name,
            BaseStart = start,
            Direction = dir,
            SegmentLengths = lengths,
            Radii = radii,
            PalmarZones = zones,
            TotalCylinderLength = total
        });
    }

    private static bool IsInsidePalmSilhouette(float x, float y, out float edgeNormalizedDist)
    {
        edgeNormalizedDist = 1f;
        if (y < 0f || y > 96f) return false;

        float t = y / 96f;
        float halfWidthRadial = 26f + 16f * MathF.Sin(t * MathF.PI * 0.65f) + 7f * MathF.Exp(-MathF.Pow((t - 0.45f) / 0.22f, 2f));
        float halfWidthUlnar = 26f + 15f * MathF.Pow(t, 0.75f);

        float maxYAtX = 96f - 0.0055f * MathF.Pow(x - 6f, 2f);
        if (y > maxYAtX) return false;

        float minYAtX = 0.004f * x * x;
        if (y < minYAtX) return false;

        if (x > halfWidthRadial || x < -halfWidthUlnar) return false;

        float normX = x >= 0 ? x / halfWidthRadial : -x / halfWidthUlnar;
        float normY = (y - minYAtX) / (maxYAtX - minYAtX);
        edgeNormalizedDist = MathF.Max(normX, MathF.Abs(normY - 0.5f) * 2f);
        return true;
    }

    private static (Vector3 Pos, Vector3 Normal) EvalPalmSurface(float x, float y, bool isPalmar)
    {
        float t = Math.Clamp(y / 96f, 0f, 1f);
        float palmarCup = -2.2f * MathF.Exp(-(MathF.Pow((x + 2f) / 18f, 2f) + MathF.Pow((y - 48f) / 20f, 2f)));
        float thenarPad = 4.5f * MathF.Exp(-(MathF.Pow((x - 24f) / 14f, 2f) + MathF.Pow((y - 34f) / 20f, 2f)));
        float hypothenarPad = 3.5f * MathF.Exp(-(MathF.Pow((x + 28f) / 11f, 2f) + MathF.Pow((y - 36f) / 22f, 2f)));
        float distalRidge = 3.0f * MathF.Exp(-MathF.Pow((y - 84f) / 10f, 2f));

        IsInsidePalmSilhouette(x, y, out float edgeNorm);
        float edgeRoll = MathF.Sqrt(MathF.Max(0.05f, 1f - MathF.Pow(Math.Clamp(edgeNorm, 0f, 1f), 4f)));

        float halfThick = (11.5f - 2.5f * t) * edgeRoll;

        if (isPalmar)
        {
            float z = halfThick + palmarCup + thenarPad + hypothenarPad + distalRidge;
            Vector3 normal = Vector3.Normalize(new Vector3(-x * 0.008f, (t - 0.5f) * 0.04f, 1f));
            return (new Vector3(x, y, z), normal);
        }
        else
        {
            float dorsalArch = 2.5f * MathF.Cos(Math.Clamp(x / 45f, -1f, 1f) * MathF.PI * 0.5f);
            float z = -halfThick - dorsalArch;
            Vector3 normal = Vector3.Normalize(new Vector3(-x * 0.012f, 0f, -1f));
            return (new Vector3(x, y, z), normal);
        }
    }

    private static HandZone ClassifyPalmarPalmZone(float x, float y)
    {
        if (y > 70f) return HandZone.PalmDistal;
        if (x > 11f && y < 65f) return HandZone.PalmThenar;
        if (x < -16f && y < 68f) return HandZone.PalmHypothenar;
        return HandZone.PalmCentral;
    }

    private sealed class SpatialHash3D
    {
        private readonly float _cellSize;
        private readonly Dictionary<(int, int, int), List<Vector3>> _buckets = new();

        public SpatialHash3D(float cellSize) => _cellSize = cellSize;

        public bool IsFarEnough(Vector3 pt, float minDist)
        {
            int gx = (int)MathF.Floor(pt.X / _cellSize);
            int gy = (int)MathF.Floor(pt.Y / _cellSize);
            int gz = (int)MathF.Floor(pt.Z / _cellSize);
            int r = (int)MathF.Ceiling(minDist / _cellSize);
            float minDistSq = minDist * minDist;

            for (int dx = -r; dx <= r; dx++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dz = -r; dz <= r; dz++)
                    {
                        if (_buckets.TryGetValue((gx + dx, gy + dy, gz + dz), out var list))
                        {
                            for (int i = 0; i < list.Count; i++)
                            {
                                if (Vector3.DistanceSquared(list[i], pt) < minDistSq)
                                    return false;
                            }
                        }
                    }
                }
            }
            return true;
        }

        public void Add(Vector3 pt)
        {
            var key = ((int)MathF.Floor(pt.X / _cellSize), (int)MathF.Floor(pt.Y / _cellSize), (int)MathF.Floor(pt.Z / _cellSize));
            if (!_buckets.TryGetValue(key, out var list))
            {
                list = new List<Vector3>(4);
                _buckets[key] = list;
            }
            list.Add(pt);
        }
    }

    public List<NeuronSeed> SampleNeuronSeeds(Random rng, float densityScale = 1.0f)
    {
        var seeds = new List<NeuronSeed>();

        // 1. CONTINUOUS PALMAR & DORSAL PALM SURFACES
        float minX = -42f, maxX = 50f, minY = 0f, maxY = 96f;
        float maxDensityMm2 = 0.16f * densityScale;
        int palmCandidates = (int)((maxX - minX) * (maxY - minY) * maxDensityMm2 * 6.0f);

        var palmarGrid = new SpatialHash3D(2.0f);
        var dorsalGrid = new SpatialHash3D(3.0f);

        for (int i = 0; i < palmCandidates; i++)
        {
            float cx = minX + (float)rng.NextDouble() * (maxX - minX);
            float cy = minY + (float)rng.NextDouble() * (maxY - minY);
            if (!IsInsidePalmSilhouette(cx, cy, out _)) continue;

            HandZone pZone = ClassifyPalmarPalmZone(cx, cy);
            var pParam = PhysiologicalHandProfiles.GetParameters(pZone);
            float pTargetMm2 = (pParam.DensityUnitsPerCm2 / 100f) * densityScale;
            float minSpacingPalmar = MathF.Sqrt(1f / pTargetMm2) * 0.90f;

            var (pPos, pNorm) = EvalPalmSurface(cx, cy, isPalmar: true);
            if (palmarGrid.IsFarEnough(pPos, minSpacingPalmar))
            {
                palmarGrid.Add(pPos);
                seeds.Add(new NeuronSeed(pPos, pNorm, pParam));
            }

            var dParam = PhysiologicalHandProfiles.GetParameters(HandZone.DorsalHand);
            float dTargetMm2 = (dParam.DensityUnitsPerCm2 / 100f) * densityScale;
            float minSpacingDorsal = MathF.Sqrt(1f / dTargetMm2) * 0.90f;

            var (dPos, dNorm) = EvalPalmSurface(cx, cy, isPalmar: false);
            if (dorsalGrid.IsFarEnough(dPos, minSpacingDorsal))
            {
                dorsalGrid.Add(dPos);
                seeds.Add(new NeuronSeed(dPos, dNorm, dParam));
            }
        }

        // 2. CONTINUOUS 360-DEGREE FINGERS & THUMB WITH TRUE HEMISPHERICAL END CAPS
        foreach (var digit in _digits)
        {
            Vector3 axis = digit.Direction;
            Vector3 upPalmar = new(0f, 0f, 1f);
            Vector3 side = Vector3.Normalize(Vector3.Cross(upPalmar, axis));
            Vector3 palmarOrtho = Vector3.Normalize(Vector3.Cross(axis, side));

            float avgR = 0.5f * (digit.Radii[0] + digit.Radii[^1]);
            float tipRadius = digit.Radii[^1];
            float cylinderArea = digit.TotalCylinderLength * (2f * MathF.PI * avgR);
            float hemisphereArea = 2f * MathF.PI * tipRadius * tipRadius;
            float totalArea = cylinderArea + hemisphereArea;

            float maxDigitDensityMm2 = 0.95f * densityScale;
            int digitCandidates = (int)(totalArea * maxDigitDensityMm2 * 6.5f);
            float hemisphereProb = hemisphereArea / totalArea;

            // 3D spatial hash handles both cylinder and hemispherical cap without polar distortion
            var digitGrid = new SpatialHash3D(1.1f);

            for (int i = 0; i < digitCandidates; i++)
            {
                Vector3 pos;
                Vector3 normal;
                HandZone zone;

                if (rng.NextDouble() < hemisphereProb)
                {
                    // Uniform area sampling on the distal hemispherical cap:
                    // phi = polar angle from distal tip axis (0 = apex, pi/2 = equator)
                    float cosPhi = (float)rng.NextDouble(); // uniform in [0, 1] -> uniform surface area on hemisphere
                    float sinPhi = MathF.Sqrt(MathF.Max(0f, 1f - cosPhi * cosPhi));
                    float theta = (float)(rng.NextDouble() * 2.0 * Math.PI - Math.PI);

                    bool isDorsal = MathF.Abs(theta) > (MathF.PI * 0.56f);
                    // Exclude fingernail plate on the dorsal proximal-to-mid part of the hemisphere
                    if (isDorsal && sinPhi > 0.45f && MathF.Abs(theta) > (MathF.PI * 0.68f))
                        continue;

                    zone = isDorsal ? HandZone.DorsalFingers : digit.PalmarZones[^1];
                    normal = Vector3.Normalize(
                        axis * cosPhi +
                        (palmarOrtho * MathF.Cos(theta) + side * MathF.Sin(theta)) * sinPhi);

                    Vector3 capCenter = digit.BaseStart + axis * digit.TotalCylinderLength;
                    pos = capCenter + normal * tipRadius;
                }
                else
                {
                    // Cylindrical shaft sampling across proximal, middle, and distal phalanx shafts
                    float distAlong = (float)rng.NextDouble() * digit.TotalCylinderLength;
                    float theta = (float)(rng.NextDouble() * 2.0 * Math.PI - Math.PI);

                    int segIdx = 0;
                    float accum = 0f;
                    for (int s = 0; s < digit.SegmentLengths.Length; s++)
                    {
                        if (distAlong <= accum + digit.SegmentLengths[s] || s == digit.SegmentLengths.Length - 1)
                        {
                            segIdx = s;
                            break;
                        }
                        accum += digit.SegmentLengths[s];
                    }

                    float localT = Math.Clamp((distAlong - accum) / digit.SegmentLengths[segIdx], 0f, 1f);
                    bool isDistalPhalanx = (segIdx == digit.SegmentLengths.Length - 1);
                    bool isDorsal = MathF.Abs(theta) > (MathF.PI * 0.56f);

                    if (isDistalPhalanx && localT > 0.25f && MathF.Abs(theta) > (MathF.PI * 0.68f))
                        continue;

                    zone = isDorsal ? HandZone.DorsalFingers : digit.PalmarZones[segIdx];
                    float r = digit.Radii[segIdx] + (digit.Radii[segIdx + 1] - digit.Radii[segIdx]) * localT;

                    Vector3 spinePt = digit.BaseStart + axis * distAlong;
                    normal = Vector3.Normalize(palmarOrtho * MathF.Cos(theta) + side * MathF.Sin(theta));
                    pos = spinePt + normal * r;
                }

                var param = PhysiologicalHandProfiles.GetParameters(zone);
                float targetMm2 = (param.DensityUnitsPerCm2 / 100f) * densityScale;
                float minSpacing = MathF.Sqrt(1f / targetMm2) * 0.88f;

                if (!digitGrid.IsFarEnough(pos, minSpacing))
                    continue;

                digitGrid.Add(pos);
                seeds.Add(new NeuronSeed(pos, normal, param));
            }
        }

        return seeds;
    }

    public (Vector3 Position, Vector3 Normal) ProjectToSurface(Vector3 point, Vector3 hintNormal)
    {
        Vector3 bestPos = point;
        Vector3 bestNormal = Vector3.Normalize(hintNormal);
        float minDistSq = float.MaxValue;

        foreach (var digit in _digits)
        {
            Vector3 rel = point - digit.BaseStart;
            float rawDistAlong = Vector3.Dot(rel, digit.Direction);

            if (rawDistAlong > digit.TotalCylinderLength)
            {
                // Project onto the distal hemispherical cap
                Vector3 capCenter = digit.BaseStart + digit.Direction * digit.TotalCylinderLength;
                Vector3 fromCap = point - capCenter;
                Vector3 n = fromCap.LengthSquared() > 1e-6f ? Vector3.Normalize(fromCap) : digit.Direction;
                if (Vector3.Dot(n, digit.Direction) < 0f)
                    n = Vector3.Normalize(n - digit.Direction * Vector3.Dot(n, digit.Direction));

                float tipR = digit.Radii[^1];
                Vector3 candidate = capCenter + n * tipR;
                float dSq = Vector3.DistanceSquared(point, candidate);
                if (dSq < minDistSq)
                {
                    minDistSq = dSq;
                    bestPos = candidate;
                    bestNormal = n;
                }
            }
            else
            {
                float distAlong = Math.Clamp(rawDistAlong, 0f, digit.TotalCylinderLength);
                int segIdx = 0;
                float accum = 0f;
                for (int s = 0; s < digit.SegmentLengths.Length; s++)
                {
                    if (distAlong <= accum + digit.SegmentLengths[s] || s == digit.SegmentLengths.Length - 1)
                    {
                        segIdx = s;
                        break;
                    }
                    accum += digit.SegmentLengths[s];
                }

                float localT = Math.Clamp((distAlong - accum) / digit.SegmentLengths[segIdx], 0f, 1f);
                float r = digit.Radii[segIdx] + (digit.Radii[segIdx + 1] - digit.Radii[segIdx]) * localT;

                Vector3 spinePt = digit.BaseStart + digit.Direction * distAlong;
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

        float cx = Math.Clamp(point.X, -40f, 48f);
        float cy = Math.Clamp(point.Y, 2f, 94f);
        if (IsInsidePalmSilhouette(cx, cy, out _))
        {
            bool isPalmar = hintNormal.Z >= 0f;
            var (palmPos, palmNorm) = EvalPalmSurface(cx, cy, isPalmar);
            float dSq = Vector3.DistanceSquared(point, palmPos);
            if (dSq < minDistSq)
            {
                bestPos = palmPos;
                bestNormal = palmNorm;
            }
        }

        return (bestPos, bestNormal);
    }
}
