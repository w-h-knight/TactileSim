using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

/// <summary>
/// Wires overlapping A-beta RA lanceolate, A-delta D-hair, C-LTMR, and wide-field A-beta Field-LTMR
/// arbors onto shared dorsal HairFollicles, and updates follicle deflection mechanics during stimuli.
/// </summary>
public static class HairFollicleArborFactory
{
    public static List<HairFollicleNeuron> BuildDorsalHairNeurons(
        HairFollicle[] follicles,
        int startingNeuronId,
        int seed = 515)
    {
        var rng = new Random(seed);
        var neurons = new List<HairFollicleNeuron>();
        if (follicles.Length == 0) return neurons;

        int nextId = startingNeuronId;

        // 1. A-beta RA Lanceolate arbors (3-12 follicles per neuron, ~5 mm radius)
        BuildSubtypePopulation(
            follicles, neurons, ref nextId, rng,
            HairReceptorSubtype.AbetaRaLanceolate,
            seedStride: 4,
            searchRadiusMm: 5.0f,
            minFollicles: 3,
            maxFollicles: 12,
            skipTerminal: false);

        // 2. A-delta D-Hair directional arbors (5-20 vellus/intermediate follicles, ~7 mm radius)
        BuildSubtypePopulation(
            follicles, neurons, ref nextId, rng,
            HairReceptorSubtype.AdeltaDHair,
            seedStride: 6,
            searchRadiusMm: 7.0f,
            minFollicles: 5,
            maxFollicles: 20,
            skipTerminal: true);

        // 3. C-LTMR affective touch arbors (3-10 vellus/intermediate follicles, ~4.5 mm radius)
        BuildSubtypePopulation(
            follicles, neurons, ref nextId, rng,
            HairReceptorSubtype.CLtmr,
            seedStride: 7,
            searchRadiusMm: 4.5f,
            minFollicles: 3,
            maxFollicles: 10,
            skipTerminal: true);

        // 4. A-beta Field-LTMR wide circumferential nets (25-90 follicles, ~14 mm radius)
        BuildSubtypePopulation(
            follicles, neurons, ref nextId, rng,
            HairReceptorSubtype.AbetaFieldLtmr,
            seedStride: 14,
            searchRadiusMm: 14.0f,
            minFollicles: 25,
            maxFollicles: 90,
            skipTerminal: false);

        return neurons;
    }

    private static void BuildSubtypePopulation(
        HairFollicle[] follicles,
        List<HairFollicleNeuron> neurons,
        ref int nextId,
        Random rng,
        HairReceptorSubtype subtype,
        int seedStride,
        float searchRadiusMm,
        int minFollicles,
        int maxFollicles,
        bool skipTerminal)
    {
        float radiusSq = searchRadiusMm * searchRadiusMm;

        for (int i = 0; i < follicles.Length; i += seedStride)
        {
            var anchor = follicles[i];
            if (skipTerminal && anchor.FollicleType == HairFollicleType.Terminal)
                continue;

            var links = new List<FollicleInnervationLink>();
            float maxDist = 0.5f;

            for (int j = 0; j < follicles.Length; j++)
            {
                var target = follicles[j];
                if (skipTerminal && target.FollicleType == HairFollicleType.Terminal)
                    continue;

                // Keep dorsal hand and dorsal finger arbors anatomically separated
                if (anchor.Zone != target.Zone)
                    continue;

                float distSq = Vector3.DistanceSquared(anchor.SurfaceExitPosition, target.SurfaceExitPosition);
                if (distSq <= radiusSq)
                {
                    float dist = MathF.Sqrt(distSq);
                    if (dist > maxDist) maxDist = dist;

                    float weight = MathF.Exp(-distSq / (2f * (searchRadiusMm * 0.55f) * (searchRadiusMm * 0.55f)));
                    links.Add(new FollicleInnervationLink
                    {
                        FollicleIndex = j,
                        SensitivityWeight = Math.Clamp(weight, 0.25f, 1.0f)
                    });

                    if (links.Count >= maxFollicles)
                        break;
                }
            }

            if (links.Count >= minFollicles)
            {
                neurons.Add(new HairFollicleNeuron(
                    id: nextId++,
                    zone: anchor.Zone,
                    subtype: subtype,
                    center: anchor.SurfaceExitPosition,
                    normal: anchor.SurfaceNormal,
                    boundingRadiusMm: maxDist + 1.0f,
                    links: links.ToArray(),
                    seed: rng.Next()));
            }
        }
    }

    /// <summary>
    /// Updates shared HairFollicle deflection angles, angular velocity, and grain alignment
    /// from a moving 3D brush/contact stimulus before stepping HairFollicleNeurons.
    /// </summary>
    public static void UpdateFollicleMechanics(
        HairFollicle[] follicles,
        float timeMs,
        float dt,
        IStimulus3D stimulus,
        Vector3 brushVelocityMmPerMs)
    {
        float speed = brushVelocityMmPerMs.Length();
        Vector3 brushDir = speed > 1e-5f ? Vector3.Normalize(brushVelocityMmPerMs) : Vector3.Zero;

        for (int i = 0; i < follicles.Length; i++)
        {
            ref var f = ref follicles[i];
            float blurSigma = TissueMechanics.ComputeEffectiveBlurSigmaMm(2.5f, f.BulgeDepthMm);
            float rawIndent = stimulus.Sample(f.SurfaceExitPosition, f.SurfaceNormal, timeMs, blurSigma);
            float localIndent = TissueMechanics.AttenuateStaticIndentation(rawIndent, f.BulgeDepthMm);

            float prevIndent = f.SkinDimpleIndentation;
            f.SkinDimpleIndentation = localIndent;
            float indentRate = MathF.Abs(localIndent - prevIndent) / dt;

            // Hair deflection driven by tangential brush velocity + local skin dimpling
            float contactCoupling = Math.Clamp(localIndent * 1.4f, 0f, 1.5f);
            float targetSpeed = (speed * 2.2f * contactCoupling + indentRate * 1.8f) * f.ShaftLeverStiffness;

            f.DeflectionSpeed += (targetSpeed - f.DeflectionSpeed) * Math.Clamp(dt / 4.0f, 0f, 1f);

            // Directional alignment: +1.0 when brushed against natural hair grain, -1.0 with grain
            if (speed > 1e-5f && contactCoupling > 0.01f)
            {
                float dotGrain = Vector3.Dot(brushDir, f.HairGrainDirection);
                f.DirectionalAlignment = -dotGrain;
            }
            else
            {
                f.DirectionalAlignment *= MathF.Exp(-dt / 12.0f);
            }
        }
    }
}
