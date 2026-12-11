using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

/// <summary>
/// Procedurally constructs 3D SAI sensory neuron populations across an IHandSurface,
/// building explicit 3D unmyelinated terminal neurites (MerkelComplex -> Heminode),
/// myelinated sub-branches (Heminode -> MainAxonMergePoint), and anatomically routed
/// A-beta axon trunks traveling through the Median, Ulnar, and Radial digital nerve highways.
/// </summary>
public static class ArborFactory
{
    public static List<SaiSensoryNeuron> BuildHandPopulation(
        IHandSurface surface,
        float densityScale = 1.0f,
        int masterSeed = 42)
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
                seed: masterSeed + id * 31));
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
        int seed)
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

        Vector3 proximalDir = Vector3.Normalize(
            new Vector3(-center.X * 0.15f, -1.0f, 0f) - n * Vector3.Dot(new Vector3(-center.X * 0.15f, -1.0f, 0f), n));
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

        // Build anatomically realistic nerve trunk routing:
        // Wrist Portal (Carpal Tunnel / Guyon's Canal / Radial) -> Palmar Common Digital Nerve ->
        // Bilateral Proper Digital Nerve along finger border -> Terminal Peel-Off -> TrunkMergePoint
        var mainTrunkPath = BuildAnatomicalNerveTrunkPath(zone, trunkMergePoint, n, rng);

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

    private static Vector3[] BuildAnatomicalNerveTrunkPath(
        HandZone zone,
        Vector3 trunkMergePoint,
        Vector3 surfaceNormal,
        Random rng)
    {
        var (nerveType, _) = PeripheralNerve.MapAnatomyToNerveAndDrg(zone, trunkMergePoint);

        // Tight bundle jitter (~0.35 mm) so parallel axons form visible anatomical nerve trunks
        float jx = ((float)rng.NextDouble() - 0.5f) * 0.7f;
        float jz = ((float)rng.NextDouble() - 0.5f) * 0.7f;

        // 1. Wrist entry portal coordinates (Y = 0)
        Vector3 wristPortal = nerveType switch
        {
            PeripheralNerveType.Median => new Vector3(2.0f + jx, 0f, 3.2f + jz),   // Carpal tunnel
            PeripheralNerveType.Ulnar  => new Vector3(-22.0f + jx, 0f, 3.0f + jz), // Guyon's canal
            PeripheralNerveType.Radial => new Vector3(24.0f + jx, 0f, -4.5f + jz), // Dorsal-radial wrist
            _ => new Vector3(jx, 0f, 2.0f + jz)
        };

        // 2. Digit-specific routing along bilateral proper digital nerves
        if (TryGetDigitAxis(zone, trunkMergePoint, out Vector3 baseStart, out Vector3 axis, out float halfWidth))
        {
            Vector3 upPalmar = Vector3.UnitZ;
            Vector3 radialSide = Vector3.Normalize(Vector3.Cross(upPalmar, axis)); // +X radial border of finger

            // Choose radial (+1) or ulnar (-1) proper digital nerve running along the side of the finger
            float sideSign = Vector3.Dot(trunkMergePoint - baseStart, radialSide) >= 0f ? 1f : -1f;
            float zOffset = (nerveType == PeripheralNerveType.Radial) ? -2.8f : 2.6f;

            // Base of finger (MCP web space) and terminal peel-off point along the digital nerve
            Vector3 mcpNode = baseStart + radialSide * (sideSign * halfWidth) + new Vector3(jx, -5f, zOffset + jz);
            float distAlong = Math.Clamp(Vector3.Dot(trunkMergePoint - baseStart, axis), 2f, 68f);

            // Mid-digit waypoint + terminal peel-off point ~4 mm proximal to the neuron's merge point
            float peelOffDist = MathF.Max(0f, distAlong - 4.0f);
            Vector3 peelOffNode = baseStart + axis * peelOffDist + radialSide * (sideSign * (halfWidth * 0.85f)) + new Vector3(jx * 0.5f, 0f, zOffset * 0.85f + jz * 0.5f);
            Vector3 midDigitNode = Vector3.Lerp(mcpNode, peelOffNode, 0.5f);

            // Common palmar digital nerve waypoint in mid-palm
            Vector3 midPalmNode = Vector3.Lerp(wristPortal, mcpNode, 0.48f);

            // Return ordered distally from TrunkMergePoint -> PeelOff -> MidDigit -> MCP -> MidPalm -> Wrist
            return new[]
            {
                trunkMergePoint,
                peelOffNode,
                midDigitNode,
                mcpNode,
                midPalmNode,
                wristPortal
            };
        }

        // 3. Palmar & Dorsal Hand territories (branch directly off superficial palmar/dorsal arches)
        Vector3 palmarBranchRoot = nerveType switch
        {
            PeripheralNerveType.Median => new Vector3(4.0f + jx, 34f, 4.0f + jz),
            PeripheralNerveType.Ulnar  => new Vector3(-20.0f + jx, 32f, 3.8f + jz),
            PeripheralNerveType.Radial => new Vector3(12.0f + jx, 36f, -5.5f + jz),
            _ => new Vector3(jx, 34f, 3.0f + jz)
        };

        Vector3 terminalApproach = Vector3.Lerp(palmarBranchRoot, trunkMergePoint, 0.72f);
        return new[]
        {
            trunkMergePoint,
            terminalApproach,
            palmarBranchRoot,
            wristPortal
        };
    }

    private static bool TryGetDigitAxis(
        HandZone zone,
        Vector3 pos,
        out Vector3 baseStart,
        out Vector3 axis,
        out float lateralOffsetMm)
    {
        switch (zone)
        {
            case HandZone.ThumbDistalPad:
            case HandZone.ThumbProximal:
                baseStart = new Vector3(36f, 44f, 2f);
                axis = Vector3.Normalize(new Vector3(0.56f, 0.81f, 0.14f));
                lateralOffsetMm = 7.2f;
                return true;

            case HandZone.IndexDistalPad:
            case HandZone.IndexMiddle:
            case HandZone.IndexProximal:
                baseStart = new Vector3(26f, 92f, 0f);
                axis = Vector3.Normalize(new Vector3(0.05f, 1.0f, 0.0f));
                lateralOffsetMm = 6.4f;
                return true;

            case HandZone.MiddleDistalPad:
            case HandZone.MiddleMiddle:
            case HandZone.MiddleProximal:
                baseStart = new Vector3(7f, 95f, 0f);
                axis = new Vector3(0f, 1f, 0f);
                lateralOffsetMm = 6.6f;
                return true;

            case HandZone.RingDistalPad:
            case HandZone.RingMiddle:
            case HandZone.RingProximal:
                baseStart = new Vector3(-12f, 92f, 0f);
                axis = Vector3.Normalize(new Vector3(-0.04f, 1.0f, 0.0f));
                lateralOffsetMm = 6.2f;
                return true;

            case HandZone.PinkyDistalPad:
            case HandZone.PinkyMiddle:
            case HandZone.PinkyProximal:
                baseStart = new Vector3(-30f, 86f, 0f);
                axis = Vector3.Normalize(new Vector3(-0.09f, 1.0f, 0.0f));
                lateralOffsetMm = 5.4f;
                return true;

            case HandZone.DorsalFingers:
                // Match dorsal finger point to nearest digit axis
                if (pos.X > 34f && pos.Y < 85f)
                {
                    baseStart = new Vector3(36f, 44f, 2f);
                    axis = Vector3.Normalize(new Vector3(0.56f, 0.81f, 0.14f));
                    lateralOffsetMm = 7.0f;
                    return true;
                }
                if (pos.X > 16f)
                {
                    baseStart = new Vector3(26f, 92f, 0f);
                    axis = Vector3.Normalize(new Vector3(0.05f, 1.0f, 0.0f));
                    lateralOffsetMm = 6.2f;
                    return true;
                }
                if (pos.X > -3f)
                {
                    baseStart = new Vector3(7f, 95f, 0f);
                    axis = new Vector3(0f, 1f, 0f);
                    lateralOffsetMm = 6.4f;
                    return true;
                }
                if (pos.X > -21f)
                {
                    baseStart = new Vector3(-12f, 92f, 0f);
                    axis = Vector3.Normalize(new Vector3(-0.04f, 1.0f, 0.0f));
                    lateralOffsetMm = 6.0f;
                    return true;
                }
                baseStart = new Vector3(-30f, 86f, 0f);
                axis = Vector3.Normalize(new Vector3(-0.09f, 1.0f, 0.0f));
                lateralOffsetMm = 5.2f;
                return true;

            default:
                baseStart = Vector3.Zero;
                axis = Vector3.UnitY;
                lateralOffsetMm = 0f;
                return false;
        }
    }
}
