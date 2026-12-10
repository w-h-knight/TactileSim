using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

/// <summary>
/// Builds 3D SAI sensory neurons mapped onto any IHandSurface implementation.
/// </summary>
public static class ArborFactory
{
    public static List<SaiSensoryNeuron> BuildHandPopulation(
        IHandSurface surface, int masterSeed = 42, float densityScale = 1.0f)
    {
        var rng = new Random(masterSeed);
        var seeds = surface.SampleNeuronSeeds(rng, densityScale);
        var neurons = new List<SaiSensoryNeuron>(seeds.Count);

        for (int n = 0; n < seeds.Count; n++)
        {
            neurons.Add(CreateSurfaceNeuron(n, seeds[n], surface, masterSeed + n * 17));
        }

        return neurons;
    }

    public static SaiSensoryNeuron CreateSurfaceNeuron(
        int id, NeuronSeed seedInfo, IHandSurface surface, int seed)
    {
        var rng = new Random(seed);
        var param = seedInfo.Parameters;
        int[] clusterSizes = param.HeminodeClusterSizes;

        var heminodes = new Heminode[clusterSizes.Length];
        var complexes = new List<MerkelComplex>();

        Vector3 n = Vector3.Normalize(seedInfo.Normal);
        Vector3 refVec = MathF.Abs(n.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        Vector3 tangentU = Vector3.Normalize(Vector3.Cross(refVec, n));
        Vector3 tangentV = Vector3.Normalize(Vector3.Cross(n, tangentU));

        float maxRadiusFromCenter = 0f;

        for (int h = 0; h < clusterSizes.Length; h++)
        {
            float angle = (float)(h * (2.0 * Math.PI / clusterSizes.Length) + rng.NextDouble() * 0.4);
            float clusterOffset = param.ArborRadiusMm * (0.35f + (float)rng.NextDouble() * 0.35f);

            Vector3 clusterTangentPos = seedInfo.Position
                + tangentU * (MathF.Cos(angle) * clusterOffset)
                + tangentV * (MathF.Sin(angle) * clusterOffset);

            heminodes[h] = new Heminode
            {
                Voltage = -70.0f,
                Threshold = -55.0f,
                RefractoryTimer = 0f,
                PendingResetDelay = -1f,
                AccumulatedCurrent = 0f,
                BranchDelayToTrunk = 0.1f + h * 0.05f
            };

            int count = clusterSizes[h];
            for (int c = 0; c < count; c++)
            {
                float cAngle = (float)(rng.NextDouble() * 2.0 * Math.PI);
                float cDist = param.ArborRadiusMm * (0.08f + (float)rng.NextDouble() * 0.25f);

                Vector3 unprojectedPos = clusterTangentPos
                    + tangentU * (MathF.Cos(cAngle) * cDist)
                    + tangentV * (MathF.Sin(cAngle) * cDist);

                var (snappedPos, snappedNormal) = surface.ProjectToSurface(unprojectedPos, n);

                float distFromCenter = Vector3.Distance(seedInfo.Position, snappedPos);
                if (distFromCenter > maxRadiusFromCenter)
                    maxRadiusFromCenter = distFromCenter;

                float totalBranchLen = clusterOffset + cDist;
                float attenuation = MathF.Exp(-totalBranchLen / 4.5f);

                complexes.Add(new MerkelComplex
                {
                    HeminodeIndex = h,
                    Position = snappedPos,
                    Normal = snappedNormal,
                    Attenuation = attenuation,
                    PiezoOpenFraction = 0f,
                    MerkelVoltage = -70.0f,
                    Calcium = 0f,
                    VesiclePool = 1.0f,
                    SynapticConductance = 0f,
                    LastPressure = 0f
                });
            }
        }

        return new SaiSensoryNeuron(
            id: id,
            zone: param.Zone,
            center: seedInfo.Position,
            normal: n,
            boundingRadiusMm: maxRadiusFromCenter + 0.5f,
            skinBlurSigmaMm: param.SkinBlurSigmaMm,
            complexes: complexes.ToArray(),
            heminodes: heminodes,
            seed: seed
        );
    }
}
