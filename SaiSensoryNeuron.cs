using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

/// <summary>
/// Multi-heminode Slowly Adapting Type I (SAI / Merkel cell-neurite) tactile afferent mapped in 3D space.
/// Implements ISensoryAfferent and routes peripheral trunk spikes through its DRG T-junction into the CNS.
/// </summary>
public class SaiSensoryNeuron : ISensoryAfferent
{
    public int Id { get; }
    public HandZone Zone { get; }
    public SensoryModality Modality => SensoryModality.SaiMerkel;
    public AxonFiberType FiberType => AxonFiberType.ABeta;

    public Vector3 Center { get; }
    public Vector3 Normal { get; }
    public float BoundingRadiusMm { get; }
    public float SkinBlurSigmaMm { get; }

    public MerkelComplex[] Complexes;
    public Heminode[] Heminodes;

    public List<float> PeripheralSpikeTimes { get; } = new();
    public List<float> CentralSpikeTimes { get; } = new();

    // Alias kept for backward compatibility with existing test scripts
    public List<float> TrunkSpikeTimes => PeripheralSpikeTimes;

    private DrgTJunction _drg;
    private readonly Random _rng;

    // Calibrated biophysical constants
    private const float VRest = -70.0f;
    private const float VReset = -75.0f;
    private const float TauPiezoInact = 8.0f;    // ms
    private const float TauCalcium = 35.0f;      // ms
    private const float TauSynapse = 18.0f;      // ms
    private const float MembraneCap = 10.0f;     // pF
    private const float LeakCond = 0.5f;         // nS
    private const float RefractoryPeriod = 1.8f; // ms

    public SaiSensoryNeuron(
        int id,
        HandZone zone,
        Vector3 center,
        Vector3 normal,
        float boundingRadiusMm,
        float skinBlurSigmaMm,
        MerkelComplex[] complexes,
        Heminode[] heminodes,
        int seed)
    {
        Id = id;
        Zone = zone;
        Center = center;
        Normal = normal;
        BoundingRadiusMm = boundingRadiusMm;
        SkinBlurSigmaMm = skinBlurSigmaMm;
        Complexes = complexes;
        Heminodes = heminodes;
        _drg = DrgTJunction.CreateDefault(AxonFiberType.ABeta);
        _rng = new Random(seed);
    }

    /// <summary>
    /// Advances the neuron using the unified multi-modal SkinStimulusSample contract.
    /// </summary>
    public void Step(float timeMs, float dt, Func<Vector3, Vector3, float, SkinStimulusSample> sampleStimulus3D)
    {
        Step(timeMs, dt, (pos, norm, t) => sampleStimulus3D(pos, norm, t).IndentationMm);
    }

    /// <summary>
    /// Advances the neuron using a scalar indentation depth function (mm).
    /// </summary>
    public void Step(float timeMs, float dt, Func<Vector3, Vector3, float, float> samplePressure3D)
    {
        for (int h = 0; h < Heminodes.Length; h++)
        {
            Heminodes[h].AccumulatedCurrent = 0f;
        }

        for (int i = 0; i < Complexes.Length; i++)
        {
            ref var c = ref Complexes[i];
            float p = samplePressure3D(c.Position, c.Normal, timeMs);
            float velocity = MathF.Max(0f, (p - c.LastPressure) / dt);
            c.LastPressure = p;

            // A. Dynamic Neurite Piezo2 current
            c.PiezoOpenFraction += (velocity * 14.0f - c.PiezoOpenFraction / TauPiezoInact) * dt;
            c.PiezoOpenFraction = Math.Clamp(c.PiezoOpenFraction, 0f, 1f);
            float iDynamic = c.PiezoOpenFraction * 22.0f;

            // B. Static Merkel Cell depolarization & Calcium plateau
            float targetMcVoltage = VRest + MathF.Min(50f, p * 45f);
            c.MerkelVoltage += ((targetMcVoltage - c.MerkelVoltage) / 15.0f) * dt;

            float caInflux = c.MerkelVoltage > -55f ? (c.MerkelVoltage + 55f) * 0.0021f : 0f;
            c.Calcium += (caInflux - c.Calcium / TauCalcium) * dt;

            // C. Stochastic Poisson Vesicle Release
            float releaseRatePerMs = MathF.Pow(c.Calcium, 2f) * 0.004f * c.VesiclePool;
            if (_rng.NextSingle() < releaseRatePerMs * dt && c.VesiclePool > 0.05f)
            {
                c.SynapticConductance += 0.045f;
                c.VesiclePool -= 0.04f;
            }
            c.VesiclePool = MathF.Min(1.0f, c.VesiclePool + 0.0015f * dt);
            c.SynapticConductance -= (c.SynapticConductance / TauSynapse) * dt;

            float iStatic = c.SynapticConductance * (0f - VRest);

            // D. Passive cable attenuation to parent Heminode
            Heminodes[c.HeminodeIndex].AccumulatedCurrent += (iDynamic + iStatic) * c.Attenuation;
        }

        int firingHeminode = -1;
        for (int h = 0; h < Heminodes.Length; h++)
        {
            ref var hn = ref Heminodes[h];

            if (hn.PendingResetDelay >= 0f)
            {
                hn.PendingResetDelay -= dt;
                if (hn.PendingResetDelay <= 0f)
                {
                    hn.Voltage = VReset;
                    hn.RefractoryTimer = RefractoryPeriod;
                    hn.PendingResetDelay = -1f;
                    continue;
                }
            }

            if (hn.RefractoryTimer > 0f)
            {
                hn.RefractoryTimer -= dt;
                hn.Voltage = VReset;
                continue;
            }

            float dv = (-LeakCond * (hn.Voltage - VRest) + hn.AccumulatedCurrent) / MembraneCap;
            hn.Voltage += dv * dt;

            if (hn.Voltage >= hn.Threshold && firingHeminode == -1)
            {
                firingHeminode = h;
                hn.Voltage = VReset;
                hn.RefractoryTimer = RefractoryPeriod;

                float peripheralTime = timeMs + hn.BranchDelayToTrunk;
                PeripheralSpikeTimes.Add(peripheralTime);

                // Route through DRG T-junction into the Central Nervous System
                float? centralArrival = _drg.ProcessPeripheralSpike(peripheralTime);
                if (centralArrival.HasValue)
                {
                    CentralSpikeTimes.Add(centralArrival.Value);
                }
            }
        }

        if (firingHeminode != -1)
        {
            for (int h = 0; h < Heminodes.Length; h++)
            {
                if (h != firingHeminode && Heminodes[h].PendingResetDelay < 0f)
                {
                    Heminodes[h].PendingResetDelay = 0.2f;
                }
            }
        }
    }
}
