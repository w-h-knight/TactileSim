using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

/// <summary>
/// Procedurally constructs 3D SAI sensory neuron populations across an IHandSurface,
/// building explicit 3D unmyelinated terminal neurites (MerkelComplex -> Heminode),
/// myelinated sub-branches (Heminode -> MainAxonMergePoint), and anatomically accurate
/// extra-osseous A-beta axon splines routing through subcutaneous soft-tissue planes
/// (Median, Ulnar, and Radial trunks -> bilateral digital neurovascular bundles).
/// </summary>
public static class ArborFactory
{
    public static List<SaiSensoryNeuron> BuildHandPopulation(
        IHandSurface surface,
        float densityScale = 1.0f,
        int masterSeed = 42,
        HandSkeleton? skeleton = null)
    {
        var rng = new Random(masterSeed);
        var seeds = surface.SampleNeuronSeeds(rng, densityScale);
        var neurons = new List<SaiSensoryNeuron>(seeds.Count);

        for (int id = 0; id < seeds.Count; id++)
        {
            var seed = seeds[id];
            var p = seed.Params;

            float arborRadius = p.MeanArborRadiusMm * (0.85f + 0.30f * (float)rng.NextDouble());
            int totalComplexes = rng.Next(p.MinComplexesPerNeuron, p.MaxComplexesPerNeuron + 1);
            int[] clusterSizes = PartitionIntoAsymmetricClusters(totalComplexes, p.IsTouchDome, rng);

            neurons.Add(CreateSurfaceNeuron(
                id: id,
                surface: surface,
                center: seed.Position,
                normal: seed.Normal,
                arborRadiusMm: arborRadius,
                skinBlurSigmaMm: p.SkinBlurSigmaMm,
                zone: p.Zone,
                isTouchDome: p.IsTouchDome,
                heminodeClusterSizes: clusterSizes,
                seed: masterSeed + id * 31,
                skeleton: skeleton));
        }

        return neurons;
    }

    private static int[] PartitionIntoAsymmetricClusters(int totalComplexes, bool isTouchDome, Random rng)
    {
        int heminodeCount = isTouchDome
            ? Math.Clamp(totalComplexes / 12, 2, 3)
            : Math.Clamp(totalComplexes / 6, 3, 6);

        var weights = new float[heminodeCount];
        float weightSum = 0f;
        for (int h = 0; h < heminodeCount; h++)
        {
            weights[h] = MathF.Pow(0.62f, h) * (0.85f + 0.3f * (float)rng.NextDouble());
            weightSum += weights[h];
        }

        var sizes = new int[heminodeCount];
        int assigned = 0;
        for (int h = 0; h < heminodeCount; h++)
        {
            int count = (h == heminodeCount - 1)
                ? Math.Max(1, totalComplexes - assigned)
                : Math.Max(1, (int)MathF.Round(totalComplexes * (weights[h] / weightSum)));
            sizes[h] = count;
            assigned += count;
        }
        return sizes;
    }

    public static SaiSensoryNeuron CreateSurfaceNeuron(
        int id,
        IHandSurface surface,
        Vector3 center,
        Vector3 normal,
        float arborRadiusMm,
        float skinBlurSigmaMm,
        HandZone zone,
        bool isTouchDome,
        int[] heminodeClusterSizes,
        int seed,
        HandSkeleton? skeleton = null)
    {
        var rng = new Random(seed);
        Vector3 n = Vector3.Normalize(normal);

        Vector3 refAxis = MathF.Abs(n.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        Vector3 tangentU = Vector3.Normalize(Vector3.Cross(refAxis, n));
        Vector3 tangentV = Vector3.Normalize(Vector3.Cross(n, tangentU));

        var heminodes = new Heminode[heminodeClusterSizes.Length];
        var complexes = new List<MerkelComplex>();
        var unmyelinatedPaths = new List<Vector3[]>();
        var myelinatedSubBranches = new List<Vector3[]>();
        float maxRadiusFromCenter = 0.25f;

        Vector3 rawProx = new Vector3(-center.X * 0.15f, -1.0f, 0f);
        Vector3 proximalDir = Vector3.Normalize(rawProx - n * Vector3.Dot(rawProx, n));
        Vector3 trunkMergePoint = center - n * 1.45f + proximalDir * MathF.Min(1.2f, arborRadiusMm * 0.5f);

        const float MyelinatedConductionVelocityMmPerMs = 55.0f;
        const float UnmyelinatedSpaceConstantMm = 1.6f;

        for (int h = 0; h < heminodeClusterSizes.Length; h++)
        {
            float angle = (float)(h * (2.0 * Math.PI / heminodeClusterSizes.Length) + (rng.NextDouble() - 0.5) * 0.5);
            float clusterOffset = isTouchDome
                ? arborRadiusMm * (0.15f + 0.25f * (float)rng.NextDouble())
                : arborRadiusMm * (0.28f + 0.42f * (float)rng.NextDouble());

            Vector3 rawClusterCenter = center + (tangentU * MathF.Cos(angle) + tangentV * MathF.Sin(angle)) * clusterOffset;
            var (surfClusterPos, surfClusterNorm) = surface.ProjectToSurface(rawClusterCenter, n);

            Vector3 heminodePos = surfClusterPos - surfClusterNorm * 0.35f;

            Vector3 midMyelin = Vector3.Lerp(heminodePos, trunkMergePoint, 0.5f) - surfClusterNorm * 0.45f;
            var myelinPath = new[] { heminodePos, midMyelin, trunkMergePoint };
            myelinatedSubBranches.Add(myelinPath);

            float myelinPathLengthMm = Vector3.Distance(heminodePos, midMyelin) + Vector3.Distance(midMyelin, trunkMergePoint);
            float branchDelayMs = myelinPathLengthMm / MyelinatedConductionVelocityMmPerMs;

            heminodes[h] = new Heminode
            {
                Position = heminodePos,
                Voltage = -70.0f,
                Threshold = -55.0f,
                RefractoryTimer = 0f,
                PendingResetDelay = -1f,
                AccumulatedCurrent = 0f,
                BranchDelayToTrunk = branchDelayMs
            };

            int count = heminodeClusterSizes[h];
            float localScatterRadius = isTouchDome ? arborRadiusMm * 0.55f : MathF.Max(0.25f, arborRadiusMm * 0.36f);

            for (int c = 0; c < count; c++)
            {
                float cAngle = (float)(rng.NextDouble() * 2.0 * Math.PI);
                float cDist = localScatterRadius * MathF.Sqrt((float)rng.NextDouble());

                Vector3 cRef = MathF.Abs(surfClusterNorm.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
                Vector3 cU = Vector3.Normalize(Vector3.Cross(cRef, surfClusterNorm));
                Vector3 cV = Vector3.Normalize(Vector3.Cross(surfClusterNorm, cU));

                Vector3 rawComplexPos = surfClusterPos + (cU * MathF.Cos(cAngle) + cV * MathF.Sin(cAngle)) * cDist;
                var (projectedPos, projectedNorm) = surface.ProjectToSurface(rawComplexPos, surfClusterNorm);

                float distFromNeuronCenter = Vector3.Distance(center, projectedPos);
                if (distFromNeuronCenter > maxRadiusFromCenter)
                    maxRadiusFromCenter = distFromNeuronCenter;

                Vector3 subEpidermalBend = Vector3.Lerp(projectedPos, heminodePos, 0.55f) - projectedNorm * 0.18f;
                var neuritePath = new[] { projectedPos, subEpidermalBend, heminodePos };
                unmyelinatedPaths.Add(neuritePath);

                float unmyelinatedLengthMm = Vector3.Distance(projectedPos, subEpidermalBend)
                                           + Vector3.Distance(subEpidermalBend, heminodePos);

                complexes.Add(new MerkelComplex
                {
                    HeminodeIndex = h,
                    Position = projectedPos,
                    Normal = projectedNorm,
                    Attenuation = MathF.Exp(-unmyelinatedLengthMm / UnmyelinatedSpaceConstantMm),
                    PiezoOpenFraction = 0f,
                    MerkelVoltage = -70.0f,
                    Calcium = 0f,
                    VesiclePool = 1.0f,
                    SynapticConductance = 0f,
                    LastPressure = 0f
                });
            }
        }

        // Build multi-segment extra-osseous soft-tissue nerve splines
        var mainTrunkPath = BuildExtraOsseousNerveSpline(zone, trunkMergePoint, n, rng, skeleton);

        return new SaiSensoryNeuron(
            id: id,
            zone: zone,
            center: center,
            normal: n,
            boundingRadiusMm: maxRadiusFromCenter + 0.25f,
            skinBlurSigmaMm: skinBlurSigmaMm,
            complexes: complexes.ToArray(),
            heminodes: heminodes,
            unmyelinatedPaths: unmyelinatedPaths.ToArray(),
            myelinatedSubBranches: myelinatedSubBranches.ToArray(),
            mainAxonTrunkPath: mainTrunkPath,
            seed: seed);
    }

    /// <summary>
    /// Evaluates the subcutaneous soft-tissue Z coordinate at palmar or dorsal (x, y)
    /// so nerves stay strictly superficial to the carpal and metacarpal bones (never intersecting Z ~ 0 bone core).
    /// </summary>
    private static float GetSubcutaneousPalmZ(float x, float y, bool isPalmar)
    {
        float t = Math.Clamp(y / 96f, 0f, 1f);
        float palmarCup = -2.0f * MathF.Exp(-(MathF.Pow((x + 2f) / 18f, 2f) + MathF.Pow((y - 48f) / 20f, 2f)));
        float thenarPad = 4.2f * MathF.Exp(-(MathF.Pow((x - 24f) / 14f, 2f) + MathF.Pow((y - 34f) / 20f, 2f)));
        float hypothenarPad = 3.2f * MathF.Exp(-(MathF.Pow((x + 28f) / 11f, 2f) + MathF.Pow((y - 36f) / 22f, 2f)));
        float distalRidge = 2.8f * MathF.Exp(-MathF.Pow((y - 84f) / 10f, 2f));
        float halfThick = (11.2f - 2.4f * t);

        if (isPalmar)
        {
            float surfaceZ = halfThick + palmarCup + thenarPad + hypothenarPad + distalRidge;
            return MathF.Max(4.2f, surfaceZ - 2.4f); // ~2.4 mm beneath palmar skin, strictly above bone plane
        }
        else
        {
            float dorsalArch = 2.4f * MathF.Cos(Math.Clamp(x / 45f, -1f, 1f) * MathF.PI * 0.5f);
            float surfaceZ = -halfThick - dorsalArch;
            return MathF.Min(-4.2f, surfaceZ + 2.0f); // ~2.0 mm beneath dorsal skin, strictly dorsal to metacarpals
        }
    }

    private static bool IsDorsalCutaneousBranch(HandZone zone, Vector3 pos, PeripheralNerveType nerveType)
    {
        if (nerveType == PeripheralNerveType.Radial)
            return true;

        if (nerveType == PeripheralNerveType.Ulnar)
        {
            if (zone == HandZone.DorsalHand)
                return true;

            if (zone == HandZone.DorsalFingers)
            {
                // Dorsal ulnar cutaneous nerve supplies dorsal Pinky & ulnar Ring proximal/middle phalanges;
                // dorsal distal phalanges wrap from palmar proper digital ulnar nerves (via Guyon's canal).
                return pos.X <= -21f ? pos.Y <= 126f : pos.Y <= 144f;
            }
        }

        return false;
    }

    internal static Vector3[] BuildExtraOsseousNerveSpline(
        HandZone zone,
        Vector3 trunkMergePoint,
        Vector3 surfaceNormal,
        Random rng,
        HandSkeleton? skeleton = null)
    {
        var (nerveType, _) = PeripheralNerve.MapAnatomyToNerveAndDrg(zone, trunkMergePoint);
        bool isDorsalCutaneous = IsDorsalCutaneousBranch(zone, trunkMergePoint, nerveType);

        // Tight bundle jitter (~0.30 mm) so axons form cohesive anatomical trunks
        float jx = ((float)rng.NextDouble() - 0.5f) * 0.6f;
        float jz = ((float)rng.NextDouble() - 0.5f) * 0.6f;

        // 1. Extra-osseous wrist entry portals (Y = 0)
        // Median: Carpal tunnel (palmar to carpal bones, Z ~ +5.5 mm)
        // Ulnar (palmar/distal-digital): Guyon's canal (palmar-ulnar to hamate, Z ~ +5.2 mm)
        // Ulnar (dorsal cutaneous branch): Dorsal-ulnar wrist over ulnar styloid (Z ~ -5.2 mm, bypasses Guyon's canal)
        // Radial (superficial branch): Dorsal-radial wrist over anatomical snuffbox (Z ~ -5.5 mm)
        Vector3 wristPortal = nerveType switch
        {
            PeripheralNerveType.Median => new Vector3(2.0f + jx, 0f, 5.5f + jz),
            PeripheralNerveType.Ulnar  => isDorsalCutaneous
                ? new Vector3(-25.0f + jx, 0f, -5.2f + jz)
                : new Vector3(-22.0f + jx, 0f, 5.2f + jz),
            PeripheralNerveType.Radial => new Vector3(25.0f + jx, 0f, -5.5f + jz),
            _ => new Vector3(jx, 0f, 5.0f + jz)
        };

        // 2. Digit-specific routing: Circumferential neurovascular bundle + Inter-metacarpal web channel
        if (TryGetDigitSpecs(zone, trunkMergePoint, out Vector3 baseStart, out Vector3 axis, out float baseR, out float tipR, out float totalLen, out float webSpaceX))
        {
            Vector3 upPalmar = Vector3.UnitZ;
            Vector3 radialSide = Vector3.Normalize(Vector3.Cross(upPalmar, axis));
            Vector3 palmarOrtho = Vector3.Normalize(Vector3.Cross(axis, radialSide));

            Vector3 rel = trunkMergePoint - baseStart;
            float sideSign = Vector3.Dot(rel, radialSide) >= 0f ? 1f : -1f;
            bool isDorsalFiber = isDorsalCutaneous;

            // Neurovascular bundle angular position around the phalanx bone:
            // Palmar proper digital nerves sit at ~4 o'clock / 8 o'clock (58 deg from palmar midline)
            // Dorsal digital nerves sit at ~2 o'clock / 10 o'clock (128 deg from palmar midline)
            float bundleAngle = isDorsalFiber ? sideSign * 2.23f : sideSign * 1.02f;
            Vector3 radialDir = Vector3.Normalize(palmarOrtho * MathF.Cos(bundleAngle) + radialSide * MathF.Sin(bundleAngle));

            float distAlong = Math.Clamp(Vector3.Dot(rel, axis), 1.5f, totalLen);
            float peelOffDist = MathF.Max(0.5f, distAlong - 3.5f);

            var path = new List<Vector3>(14) { trunkMergePoint };

            // A. Wrap around the finger circumference first so terminal peel-off hugs the dermis rather than cutting through bone
            float localRAtPeel = (baseR + (tipR - baseR) * Math.Clamp(peelOffDist / totalLen, 0f, 1f)) - 1.5f;
            Vector3 peelSpine = baseStart + axis * peelOffDist;
            Vector3 currentRadial = Vector3.Normalize(trunkMergePoint - peelSpine);
            if (currentRadial.LengthSquared() < 1e-4f) currentRadial = radialDir;

            for (int arcStep = 1; arcStep <= 2; arcStep++)
            {
                float frac = arcStep / 3f;
                Vector3 interpDir = Vector3.Normalize(Vector3.Lerp(currentRadial, radialDir, frac));
                path.Add(peelSpine + interpDir * localRAtPeel + new Vector3(jx * 0.4f, 0f, jz * 0.4f));
            }

            // B. Multi-segment longitudinal digital nerve spline along the side of the finger down to MCP web space
            int digitSegments = Math.Max(2, (int)MathF.Ceiling(peelOffDist / 12f));
            for (int s = 0; s <= digitSegments; s++)
            {
                float d = peelOffDist * (1f - (float)s / digitSegments);
                float rHere = (baseR + (tipR - baseR) * Math.Clamp(d / totalLen, 0f, 1f)) - 1.5f;
                Vector3 spinePt = baseStart + axis * d;
                path.Add(spinePt + radialDir * rHere + new Vector3(jx * 0.5f, 0f, jz * 0.5f));
            }

            // C. Inter-metacarpal palmar or dorsal soft-tissue spline from MCP web space to Wrist Portal
            bool isPalmarPlane = !isDorsalFiber;
            if (zone == HandZone.ThumbDistalPad || zone == HandZone.ThumbProximal)
            {
                // Princeps pollicis / thenar curve around the 1st metacarpal
                Vector3 mcpThumb = new Vector3(33f + jx, 42f, GetSubcutaneousPalmZ(33f, 42f, true) + jz);
                Vector3 midThenar = new Vector3(20f + jx, 26f, GetSubcutaneousPalmZ(20f, 26f, true) + jz);
                Vector3 carpalExit = new Vector3(8f + jx, 12f, GetSubcutaneousPalmZ(8f, 12f, true) + jz);
                path.Add(mcpThumb);
                path.Add(midThenar);
                path.Add(carpalExit);
            }
            else if (zone == HandZone.DorsalFingers && trunkMergePoint.X > 34f && trunkMergePoint.Y < 85f)
            {
                // Dorsal thumb radial branch over anatomical snuffbox
                Vector3 dorsalThumbBase = new Vector3(34f + jx, 42f, GetSubcutaneousPalmZ(34f, 42f, false) + jz);
                Vector3 snuffbox = new Vector3(30f + jx, 20f, GetSubcutaneousPalmZ(30f, 20f, false) + jz);
                path.Add(dorsalThumbBase);
                path.Add(snuffbox);
            }
            else
            {
                // Route through inter-metacarpal web channel (between bones) down to wrist portal
                int palmSteps = 4;
                Vector3 webEntry = new Vector3(webSpaceX + jx, 82f, GetSubcutaneousPalmZ(webSpaceX, 82f, isPalmarPlane) + jz);
                path.Add(webEntry);

                for (int p = 1; p < palmSteps; p++)
                {
                    float t = (float)p / palmSteps;
                    // Smooth S-curve from web space to wrist portal
                    float smoothT = t * t * (3f - 2f * t);
                    float px = webSpaceX + (wristPortal.X - webSpaceX) * smoothT + jx;
                    float py = 82f * (1f - t);
                    float pz = GetSubcutaneousPalmZ(px, py, isPalmarPlane) + jz;
                    path.Add(new Vector3(px, py, pz));
                }
            }

            path.Add(wristPortal);
            return ProjectPathOutsideBones(path, skeleton);
        }

        // 3. Palmar & Dorsal Hand territories (superficial subcutaneous arches above/below metacarpals)
        bool isPalmar = !isDorsalCutaneous;
        var palmPath = new List<Vector3>(6) { trunkMergePoint };

        // Step straight inward into the superficial subcutaneous plane before turning proximally
        Vector3 subqEntry = new Vector3(
            trunkMergePoint.X,
            trunkMergePoint.Y,
            GetSubcutaneousPalmZ(trunkMergePoint.X, trunkMergePoint.Y, isPalmar) + jz);
        palmPath.Add(subqEntry);

        int archSteps = 3;
        for (int s = 1; s < archSteps; s++)
        {
            float t = (float)s / archSteps;
            float smoothT = t * t * (3f - 2f * t);
            float px = subqEntry.X + (wristPortal.X - subqEntry.X) * smoothT + jx;
            float py = subqEntry.Y * (1f - t);
            float pz = GetSubcutaneousPalmZ(px, py, isPalmar) + jz;
            palmPath.Add(new Vector3(px, py, pz));
        }

        palmPath.Add(wristPortal);
        return ProjectPathOutsideBones(palmPath, skeleton);
    }

    private static Vector3[] ProjectPathOutsideBones(List<Vector3> path, HandSkeleton? skeleton)
    {
        if (skeleton != null)
        {
            for (int i = 0; i < path.Count; i++)
                path[i] = skeleton.ProjectOutsideBone(path[i], minClearanceMm: 0.75f);
        }
        return path.ToArray();
    }

    private static bool TryGetDigitSpecs(
        HandZone zone,
        Vector3 pos,
        out Vector3 baseStart,
        out Vector3 axis,
        out float baseRadius,
        out float tipRadius,
        out float totalLength,
        out float webSpaceX)
    {
        switch (zone)
        {
            case HandZone.ThumbDistalPad:
            case HandZone.ThumbProximal:
                baseStart = new Vector3(36f, 44f, 2f);
                axis = Vector3.Normalize(new Vector3(0.56f, 0.81f, 0.14f));
                baseRadius = 11.2f; tipRadius = 8.6f; totalLength = 43f; webSpaceX = 32f;
                return true;

            case HandZone.IndexDistalPad:
            case HandZone.IndexMiddle:
            case HandZone.IndexProximal:
                baseStart = new Vector3(26f, 92f, 0f);
                axis = Vector3.Normalize(new Vector3(0.05f, 1.0f, 0.0f));
                baseRadius = 9.5f; tipRadius = 6.8f; totalLength = 64f;
                webSpaceX = pos.X >= 26f ? 30f : 17f; // Radial border or 2nd web space
                return true;

            case HandZone.MiddleDistalPad:
            case HandZone.MiddleMiddle:
            case HandZone.MiddleProximal:
                baseStart = new Vector3(7f, 95f, 0f);
                axis = new Vector3(0f, 1f, 0f);
                baseRadius = 9.8f; tipRadius = 7.0f; totalLength = 71f;
                webSpaceX = pos.X >= 7f ? 17f : -2.5f; // 2nd or 3rd web space
                return true;

            case HandZone.RingDistalPad:
            case HandZone.RingMiddle:
            case HandZone.RingProximal:
                baseStart = new Vector3(-12f, 92f, 0f);
                axis = Vector3.Normalize(new Vector3(-0.04f, 1.0f, 0.0f));
                baseRadius = 9.2f; tipRadius = 6.5f; totalLength = 66f;
                webSpaceX = pos.X >= -12f ? -2.5f : -21f; // 3rd or 4th web space
                return true;

            case HandZone.PinkyDistalPad:
            case HandZone.PinkyMiddle:
            case HandZone.PinkyProximal:
                baseStart = new Vector3(-30f, 86f, 0f);
                axis = Vector3.Normalize(new Vector3(-0.09f, 1.0f, 0.0f));
                baseRadius = 8.0f; tipRadius = 5.6f; totalLength = 52f;
                webSpaceX = pos.X >= -30f ? -21f : -33f; // 4th web space or ulnar border
                return true;

            case HandZone.DorsalFingers:
                if (pos.X > 34f && pos.Y < 85f)
                {
                    baseStart = new Vector3(36f, 44f, 2f);
                    axis = Vector3.Normalize(new Vector3(0.56f, 0.81f, 0.14f));
                    baseRadius = 11.2f; tipRadius = 8.6f; totalLength = 43f; webSpaceX = 32f;
                    return true;
                }
                if (pos.X > 16f)
                {
                    baseStart = new Vector3(26f, 92f, 0f);
                    axis = Vector3.Normalize(new Vector3(0.05f, 1.0f, 0.0f));
                    baseRadius = 9.5f; tipRadius = 6.8f; totalLength = 64f; webSpaceX = pos.X >= 26f ? 30f : 17f;
                    return true;
                }
                if (pos.X > -3f)
                {
                    baseStart = new Vector3(7f, 95f, 0f);
                    axis = new Vector3(0f, 1f, 0f);
                    baseRadius = 9.8f; tipRadius = 7.0f; totalLength = 71f; webSpaceX = pos.X >= 7f ? 17f : -2.5f;
                    return true;
                }
                if (pos.X > -21f)
                {
                    baseStart = new Vector3(-12f, 92f, 0f);
                    axis = Vector3.Normalize(new Vector3(-0.04f, 1.0f, 0.0f));
                    baseRadius = 9.2f; tipRadius = 6.5f; totalLength = 66f; webSpaceX = pos.X >= -12f ? -2.5f : -21f;
                    return true;
                }
                baseStart = new Vector3(-30f, 86f, 0f);
                axis = Vector3.Normalize(new Vector3(-0.09f, 1.0f, 0.0f));
                baseRadius = 8.0f; tipRadius = 5.6f; totalLength = 52f; webSpaceX = pos.X >= -30f ? -21f : -33f;
                return true;

            default:
                baseStart = Vector3.Zero;
                axis = Vector3.UnitY;
                baseRadius = tipRadius = totalLength = webSpaceX = 0f;
                return false;
        }
    }
}
