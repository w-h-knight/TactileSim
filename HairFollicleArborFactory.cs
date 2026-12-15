using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

/// <summary>
/// Builds overlapping dorsal hair-follicle sensory arbors (Abeta RA Lanceolate, Adelta D-Hair,
/// C-LTMR affective touch, and wide-field Abeta Field-LTMR circumferential rings) and updates
/// shared hair-follicle mechanical deflection states during moving 3D stimuli.
/// </summary>
public static class HairFollicleArborFactory
{
    public static List<HairFollicleNeuron> BuildDorsalHairNeurons(
        HairFollicle[] follicles,
        int startingNeuronId,
        int seed = 515,
        HandSkeleton? skeleton = null)
    {
        var neurons = new List<HairFollicleNeuron>();
        if (follicles == null || follicles.Length == 0)
            return neurons;

        var rng = new Random(seed);
        int nextId = startingNeuronId;

        // 1. Abeta RA Lanceolate afferents (3-12 follicles per neuron, high shaft lever sensitivity)
        AddSubtypePopulation(
            neurons, follicles, rng, ref nextId,
            subtype: HairReceptorSubtype.AbetaRaLanceolate,
            count: Math.Max(1, follicles.Length / 4),
            maxRadiusMm: 4.5f, minFollicles: 3, maxFollicles: 12,
            boundingRadiusMm: 5.5f, allowTerminal: true, skipTerminalAnchors: false, skeleton: skeleton);

        // 2. Adelta D-Hair directional afferents (5-20 follicles, against-grain tuned)
        AddSubtypePopulation(
            neurons, follicles, rng, ref nextId,
            subtype: HairReceptorSubtype.AdeltaDHair,
            count: Math.Max(1, follicles.Length / 6),
            maxRadiusMm: 6.5f, minFollicles: 5, maxFollicles: 20,
            boundingRadiusMm: 7.5f, allowTerminal: true, skipTerminalAnchors: false, skeleton: skeleton);

        // 3. C-LTMR affective touch afferents (3-14 vellus/intermediate follicles; skips coarse terminal hairs)
        AddSubtypePopulation(
            neurons, follicles, rng, ref nextId,
            subtype: HairReceptorSubtype.CLtmr,
            count: Math.Max(1, follicles.Length / 5),
            maxRadiusMm: 5.0f, minFollicles: 3, maxFollicles: 14,
            boundingRadiusMm: 6.0f, allowTerminal: false, skipTerminalAnchors: true, skeleton: skeleton);

        // 4. Abeta Field-LTMR circumferential rings (20-80 follicles across a broad 14-15 mm net)
        AddSubtypePopulation(
            neurons, follicles, rng, ref nextId,
            subtype: HairReceptorSubtype.AbetaFieldLtmr,
            count: Math.Max(1, follicles.Length / 14),
            maxRadiusMm: 14.0f, minFollicles: 20, maxFollicles: 80,
            boundingRadiusMm: 15.0f, allowTerminal: true, skipTerminalAnchors: false, skeleton: skeleton);

        return neurons;
    }

    public static List<HairFollicleNeuron> BuildDorsalHairPopulation(
        HairFollicle[] follicles,
        int startingNeuronId,
        int masterSeed = 303,
        HandSkeleton? skeleton = null)
        => BuildDorsalHairNeurons(follicles, startingNeuronId, masterSeed, skeleton);

    private static void AddSubtypePopulation(
        List<HairFollicleNeuron> neurons,
        HairFollicle[] follicles,
        Random rng,
        ref int nextId,
        HairReceptorSubtype subtype,
        int count,
        float maxRadiusMm,
        int minFollicles,
        int maxFollicles,
        float boundingRadiusMm,
        bool allowTerminal,
        bool skipTerminalAnchors,
        HandSkeleton? skeleton)
    {
        for (int i = 0; i < count; i++)
        {
            int anchorIdx = rng.Next(follicles.Length);
            ref readonly var anchor = ref follicles[anchorIdx];
            if (skipTerminalAnchors && anchor.FollicleType == HairFollicleType.Terminal)
                continue;

            var links = GatherNearbyFollicles(follicles, anchorIdx, maxRadiusMm, minFollicles, maxFollicles, rng, allowTerminal);
            if (links.Length == 0)
                continue;

            var center = ComputeWeightedCenter(follicles, links);
            var normal = anchor.SurfaceNormal;
            var zone = anchor.Zone;
            float skinBlurSigmaMm = PhysiologicalHandProfiles.GetParameters(zone).SkinBlurSigmaMm;
            Vector3 trunkMergePoint = center - normal * 1.45f;
            var mainTrunkPath = ArborFactory.BuildExtraOsseousNerveSpline(zone, trunkMergePoint, normal, rng, skeleton);

            neurons.Add(new HairFollicleNeuron(
                id: nextId++,
                zone: zone,
                subtype: subtype,
                center: center,
                normal: normal,
                boundingRadiusMm: boundingRadiusMm,
                skinBlurSigmaMm: skinBlurSigmaMm,
                innervatedFollicles: links,
                mainAxonTrunkPath: mainTrunkPath));
        }
    }

    private static FollicleInnervationLink[] GatherNearbyFollicles(
        HairFollicle[] follicles,
        int anchorIdx,
        float maxRadiusMm,
        int minCount,
        int maxCount,
        Random rng,
        bool allowTerminal)
    {
        var anchorPos = follicles[anchorIdx].SurfaceExitPosition;
        float maxDistSq = maxRadiusMm * maxRadiusMm;
        var candidates = new List<(int Index, float DistSq)>();

        for (int i = 0; i < follicles.Length; i++)
        {
            if (!allowTerminal && follicles[i].FollicleType == HairFollicleType.Terminal)
                continue;

            float dSq = Vector3.DistanceSquared(anchorPos, follicles[i].SurfaceExitPosition);
            if (dSq <= maxDistSq)
                candidates.Add((i, dSq));
        }

        candidates.Sort((a, b) => a.DistSq.CompareTo(b.DistSq));
        int targetCount = Math.Min(candidates.Count, rng.Next(minCount, maxCount + 1));
        var links = new FollicleInnervationLink[targetCount];

        for (int k = 0; k < targetCount; k++)
        {
            float dist = MathF.Sqrt(candidates[k].DistSq);
            float radialWeight = MathF.Exp(-dist / Math.Max(0.5f, maxRadiusMm * 0.65f));
            float cableAttenuation = MathF.Exp(-dist / 25.0f);
            links[k] = new FollicleInnervationLink(candidates[k].Index, radialWeight, cableAttenuation);
        }

        return links;
    }

    private static Vector3 ComputeWeightedCenter(HairFollicle[] follicles, FollicleInnervationLink[] links)
    {
        if (links.Length == 0)
            return Vector3.Zero;

        Vector3 sum = Vector3.Zero;
        float wSum = 0f;
        for (int i = 0; i < links.Length; i++)
        {
            float w = links[i].CouplingWeight;
            sum += follicles[links[i].FollicleIndex].SurfaceExitPosition * w;
            wSum += w;
        }
        return wSum > 0f ? sum / wSum : follicles[links[0].FollicleIndex].SurfaceExitPosition;
    }

    /// <summary>
    /// Updates shared mechanical deflection speed, skin dimple depth, and hair-grain alignment
    /// across all dorsal hair follicles using stimulus-inferred sweep velocity.
    /// </summary>
    public static void UpdateFollicleMechanics(
        HairFollicle[] follicles,
        float timeMs,
        float dt,
        IStimulus3D stimulus)
        => UpdateFollicleMechanics(follicles, timeMs, dt, stimulus, default);

    /// <summary>
    /// Updates shared mechanical deflection speed, skin dimple depth, and hair-grain alignment
    /// across all dorsal hair follicles for the current simulation step.
    /// </summary>
    public static void UpdateFollicleMechanics(
        HairFollicle[] follicles,
        float timeMs,
        float dt,
        IStimulus3D stimulus,
        Vector3 brushVelocityMmPerMs)
    {
        if (follicles == null || follicles.Length == 0)
            return;

        Vector3 effectiveVelocity = brushVelocityMmPerMs;
        float sweepSpeed = effectiveVelocity.Length();
        if (sweepSpeed <= 0.0001f && stimulus is MovingSweepStimulus3D sweep && sweep.DurationMs > 0f)
        {
            effectiveVelocity = (sweep.EndPoint - sweep.StartPoint) / sweep.DurationMs;
            sweepSpeed = effectiveVelocity.Length();
        }
        Vector3 sweepDir = sweepSpeed > 0.0001f ? Vector3.Normalize(effectiveVelocity) : Vector3.Zero;

        for (int i = 0; i < follicles.Length; i++)
        {
            ref var f = ref follicles[i];

            if (!stimulus.IntersectsBoundingSphere(f.SurfaceExitPosition, 6.0f))
            {
                f.SkinDimpleIndentation = 0f;
                f.DeflectionSpeed *= MathF.Exp(-dt / 4.0f);
                f.LastSurfacePressure = 0f;
                f.DirectionalAlignment = 0f;
                continue;
            }

            // Sample indentation depth at the follicle's epidermal exit
            float pressure = stimulus.Sample(f.SurfaceExitPosition, f.SurfaceNormal, timeMs, skinBlurSigmaMm: 2.2f);
            float dPdt = MathF.Abs(pressure - f.LastSurfacePressure) / Math.Max(0.001f, dt);
            f.LastSurfacePressure = pressure;
            f.SkinDimpleIndentation = pressure;

            // Compute shaft deflection velocity from contact sweep or local indentation rate
            float rawSpeed = pressure > 0.001f
                ? (sweepSpeed > 0.0001f ? sweepSpeed * MathF.Min(1.5f, pressure * 1.4f) : dPdt * 1.2f)
                : 0f;

            // Smooth deflection velocity and scale by hair shaft lever stiffness (Terminal > Intermediate > Vellus)
            float targetSpeed = rawSpeed * f.ShaftLeverStiffness;
            f.DeflectionSpeed += (targetSpeed - f.DeflectionSpeed) * Math.Min(1f, dt / 1.5f);

            // Alignment relative to hair growth grain (+1.0 = brushing directly against the grain)
            f.DirectionalAlignment = sweepSpeed > 0.0001f
                ? Vector3.Dot(sweepDir, -f.HairGrainDirection)
                : 0f;
        }
    }
}
