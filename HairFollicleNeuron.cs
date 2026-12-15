using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

public enum HairReceptorSubtype
{
    AbetaRaLanceolate,  // Fast A-beta vertical palisades on terminal/intermediate/vellus hairs
    AdeltaDHair,        // Thinly myelinated A-delta hemicircular cuffs (directional against grain)
    CLtmr,              // Unmyelinated C-tactile fibers on vellus/intermediate hairs (slow gentle brush)
    AbetaFieldLtmr      // Wide-field A-beta circumferential rings spanning 30-150+ follicles
}

public readonly record struct FollicleInnervationLink(
    int FollicleIndex,
    float CouplingWeight,
    float CableAttenuation
);

/// <summary>
/// Models sensory neurons innervating dorsal hair follicles (lanceolate and circumferential Field-LTMR endings).
/// </summary>
public class HairFollicleNeuron : ISensoryAfferent
{
    public int Id { get; }
    public HandZone Zone { get; }
    public HairReceptorSubtype Subtype { get; }
    public SensoryModality Modality => SensoryModality.HairFollicle;
    public AxonFiberType FiberType { get; }
    public Vector3 Center { get; }
    public Vector3 Normal { get; }
    public float BoundingRadiusMm { get; }
    public float SkinBlurSigmaMm { get; }

    public FollicleInnervationLink[] InnervatedFollicles { get; }
    public Vector3[] MainAxonTrunkPath { get; }

    public List<float> PeripheralSpikeTimes { get; } = new();
    public List<float> CentralSpikeTimes { get; } = new();

    private readonly float[] _piezoState;
    private float _voltage = -70.0f;
    private float _refractoryTimer = 0f;
    private float _slowAdaptation = 0f;

    private const float VRest = -70.0f;
    private const float VReset = -75.0f;
    private const float VThreshold = -55.0f;

    public HairFollicleNeuron(
        int id,
        HandZone zone,
        HairReceptorSubtype subtype,
        Vector3 center,
        Vector3 normal,
        float boundingRadiusMm,
        float skinBlurSigmaMm,
        FollicleInnervationLink[] innervatedFollicles,
        Vector3[] mainAxonTrunkPath)
    {
        Id = id;
        Zone = zone;
        Subtype = subtype;
        Center = center;
        Normal = normal;
        BoundingRadiusMm = boundingRadiusMm;
        SkinBlurSigmaMm = skinBlurSigmaMm;
        InnervatedFollicles = innervatedFollicles;
        MainAxonTrunkPath = mainAxonTrunkPath;
        _piezoState = new float[innervatedFollicles.Length];

        FiberType = subtype switch
        {
            HairReceptorSubtype.AbetaRaLanceolate => AxonFiberType.ABeta,
            HairReceptorSubtype.AbetaFieldLtmr => AxonFiberType.ABeta,
            HairReceptorSubtype.AdeltaDHair => AxonFiberType.ADelta,
            HairReceptorSubtype.CLtmr => AxonFiberType.C,
            _ => AxonFiberType.ABeta
        };
    }

    public void Step(float timeMs, float dt, HairFollicle[] follicles)
        => StepFromFollicles(timeMs, dt, follicles.AsSpan());

    public void StepFromFollicles(float timeMs, float dt, ReadOnlySpan<HairFollicle> follicles)
    {
        if (_refractoryTimer > 0f)
        {
            _refractoryTimer -= dt;
            _voltage = VReset;
            return;
        }

        float tauInact = Subtype switch
        {
            HairReceptorSubtype.AbetaRaLanceolate => 6.0f,
            HairReceptorSubtype.AbetaFieldLtmr => 10.0f,
            HairReceptorSubtype.AdeltaDHair => 14.0f,
            HairReceptorSubtype.CLtmr => 45.0f,
            _ => 8.0f
        };

        // Per-follicle transduction gain (pA per unit open channel state) calibrated to LIF threshold (7.5 pA)
        float currentGain = Subtype switch
        {
            HairReceptorSubtype.AbetaRaLanceolate => 6.8f,
            HairReceptorSubtype.AdeltaDHair => 4.0f,
            HairReceptorSubtype.CLtmr => 4.2f,
            HairReceptorSubtype.AbetaFieldLtmr => 1.85f,
            _ => 3.0f
        };

        float totalCurrent = 0f;

        for (int i = 0; i < InnervatedFollicles.Length; i++)
        {
            var link = InnervatedFollicles[i];
            ref readonly var f = ref follicles[link.FollicleIndex];

            // C-LTMR fibers do not innervate coarse terminal hairs
            if (Subtype == HairReceptorSubtype.CLtmr && f.FollicleType == HairFollicleType.Terminal)
                continue;

            float drive = ComputeSubtypeDrive(in f);
            _piezoState[i] += (drive - _piezoState[i] / tauInact) * dt;
            _piezoState[i] = Math.Clamp(_piezoState[i], 0f, 1.5f);

            totalCurrent += _piezoState[i] * link.CouplingWeight * link.CableAttenuation * currentGain;
        }

        // Field-LTMR requires multi-follicle spatial summation (subtractive gating floor)
        if (Subtype == HairReceptorSubtype.AbetaFieldLtmr)
        {
            totalCurrent = MathF.Max(0f, totalCurrent - 14.0f);
        }

        // Update membrane voltage (LIF)
        float leak = 0.5f;
        float cap = FiberType == AxonFiberType.C ? 18.0f : 10.0f;
        float dv = (-leak * (_voltage - VRest) + totalCurrent - _slowAdaptation) / cap;
        _voltage += dv * dt;
        _slowAdaptation *= MathF.Exp(-dt / 80.0f);

        if (_voltage >= VThreshold)
        {
            _voltage = VReset;
            _refractoryTimer = FiberType == AxonFiberType.C ? 6.0f : 2.0f;
            _slowAdaptation += Subtype == HairReceptorSubtype.CLtmr ? 1.5f : 3.5f;
            PeripheralSpikeTimes.Add(timeMs + 0.35f);
        }
    }

    private float ComputeSubtypeDrive(in HairFollicle f)
    {
        float torqueSpeed = f.DeflectionSpeed * f.ShaftLeverStiffness;

        return Subtype switch
        {
            // A-beta RA: high-gain velocity response to hair shaft lever torque + skin dimple
            HairReceptorSubtype.AbetaRaLanceolate =>
                (torqueSpeed * 1.15f + f.SkinDimpleIndentation * 0.11f),

            // A-delta D-Hair: ultra-sensitive when brushed against the natural hair grain
            HairReceptorSubtype.AdeltaDHair =>
                (torqueSpeed * 0.90f + f.SkinDimpleIndentation * 0.09f) * MathF.Max(0.15f, 0.5f + 0.5f * f.DirectionalAlignment),

            // C-LTMR: bell-curve velocity tuning peaking at gentle slow stroking (~0.02 - 0.10 rad/ms)
            HairReceptorSubtype.CLtmr =>
                ComputeCTactileTuning(f.DeflectionSpeed) * 0.075f,

            // A-beta Field-LTMR: circumferential ring summing dimpling and deflection across wide arbor
            HairReceptorSubtype.AbetaFieldLtmr =>
                (torqueSpeed * 1.2f + f.SkinDimpleIndentation * 0.45f),

            _ => 0f
        };
    }

    private static float ComputeCTactileTuning(float speed)
    {
        if (speed <= 0.0005f) return 0f;
        const float optimalSpeed = 0.035f;
        float ratio = MathF.Log(speed / optimalSpeed);
        return MathF.Exp(-0.5f * ratio * ratio);
    }

    void ISensoryAfferent.Step(float timeMs, float dt, Func<Vector3, Vector3, float, SkinStimulusSample> sampleStimulus3D)
    {
        // HairFollicleNeurons are stepped via Step(timeMs, dt, HairFollicle[]) after UpdateFollicleMechanics
    }
}
