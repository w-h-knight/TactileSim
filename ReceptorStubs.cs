using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

/// <summary>
/// Rapidly Adapting Type I (FAI / Meissner's Corpuscle) afferent.
/// Found exclusively in glabrous (palmar) skin. Responds to dynamic skin velocity (10-50 Hz) and micro-slip.
/// </summary>
public class FaiMeissnerNeuron : ISensoryAfferent
{
    public int Id { get; }
    public HandZone Zone { get; }
    public SensoryModality Modality => SensoryModality.FaiMeissner;
    public AxonFiberType FiberType => AxonFiberType.ABeta;
    public Vector3 Center { get; }
    public Vector3 Normal { get; }
    public float BoundingRadiusMm { get; }

    public List<float> PeripheralSpikeTimes { get; } = new();
    public List<float> CentralSpikeTimes { get; } = new();

    private DrgTJunction _drg;
    private float _lastIndentation;
    private float _voltage = -70f;

    public FaiMeissnerNeuron(int id, HandZone zone, Vector3 center, Vector3 normal, float boundingRadiusMm)
    {
        Id = id;
        Zone = zone;
        Center = center;
        Normal = normal;
        BoundingRadiusMm = boundingRadiusMm;
        _drg = DrgTJunction.CreateDefault(FiberType);
    }

    public void Step(float timeMs, float dt, Func<Vector3, Vector3, float, SkinStimulusSample> sampleStimulus3D)
    {
        // TODO: Implement lamellar capsule band-pass velocity filter (10-50 Hz) & multi-corpuscle summation
        var stim = sampleStimulus3D(Center, Normal, timeMs);
        float velocity = MathF.Abs(stim.IndentationMm - _lastIndentation) / dt;
        _lastIndentation = stim.IndentationMm;

        // Placeholder rapid-adapting response
        _voltage += ((-0.6f * (_voltage + 70f)) + velocity * 35f) / 8f * dt;
        if (_voltage >= -55f)
        {
            _voltage = -75f;
            PeripheralSpikeTimes.Add(timeMs);
            var centralTime = _drg.ProcessPeripheralSpike(timeMs);
            if (centralTime.HasValue) CentralSpikeTimes.Add(centralTime.Value);
        }
    }
}

/// <summary>
/// Rapidly Adapting Type II (FAII / Pacinian Corpuscle) afferent.
/// Deep lamellar onion-like capsule tuned to high-frequency vibrations (100-400+ Hz) over wide receptive fields.
/// </summary>
public class FaiiPacinianNeuron : ISensoryAfferent
{
    public int Id { get; }
    public HandZone Zone { get; }
    public SensoryModality Modality => SensoryModality.FaiiPacinian;
    public AxonFiberType FiberType => AxonFiberType.ABeta;
    public Vector3 Center { get; }
    public Vector3 Normal { get; }
    public float BoundingRadiusMm { get; }

    public List<float> PeripheralSpikeTimes { get; } = new();
    public List<float> CentralSpikeTimes { get; } = new();

    private DrgTJunction _drg;

    public FaiiPacinianNeuron(int id, HandZone zone, Vector3 center, Vector3 normal, float boundingRadiusMm = 15.0f)
    {
        Id = id;
        Zone = zone;
        Center = center;
        Normal = normal;
        BoundingRadiusMm = boundingRadiusMm;
        _drg = DrgTJunction.CreateDefault(FiberType);
    }

    public void Step(float timeMs, float dt, Func<Vector3, Vector3, float, SkinStimulusSample> sampleStimulus3D)
    {
        // TODO: Implement fluid-lamellar high-pass acceleration filter (d2P/dt2) and single-heminode LIF
    }
}

/// <summary>
/// Slowly Adapting Type II (SAII / Ruffini Ending) afferent.
/// Spindle-shaped collagen receptor measuring lateral skin stretch and tangential shear vectors.
/// </summary>
public class SaiiRuffiniNeuron : ISensoryAfferent
{
    public int Id { get; }
    public HandZone Zone { get; }
    public SensoryModality Modality => SensoryModality.SaiiRuffini;
    public AxonFiberType FiberType => AxonFiberType.ABeta;
    public Vector3 Center { get; }
    public Vector3 Normal { get; }
    public float BoundingRadiusMm { get; }
    public Vector3 PreferredStretchAxis { get; }

    public List<float> PeripheralSpikeTimes { get; } = new();
    public List<float> CentralSpikeTimes { get; } = new();

    private DrgTJunction _drg;

    public SaiiRuffiniNeuron(int id, HandZone zone, Vector3 center, Vector3 normal, Vector3 preferredStretchAxis, float boundingRadiusMm = 8.0f)
    {
        Id = id;
        Zone = zone;
        Center = center;
        Normal = normal;
        PreferredStretchAxis = Vector3.Normalize(preferredStretchAxis);
        BoundingRadiusMm = boundingRadiusMm;
        _drg = DrgTJunction.CreateDefault(FiberType);
    }

    public void Step(float timeMs, float dt, Func<Vector3, Vector3, float, SkinStimulusSample> sampleStimulus3D)
    {
        // TODO: Project stim.TangentialShearMm onto PreferredStretchAxis for directional tonic firing
    }
}

/// <summary>
/// Hairy-skin Hair Follicle afferent (Lanceolate or Circumferential endings).
/// Supports A-beta RA, A-delta D-Hair, and unmyelinated C-LTMR fibers on dorsal skin.
/// </summary>
public class HairFollicleNeuron : ISensoryAfferent
{
    public int Id { get; }
    public HandZone Zone { get; }
    public SensoryModality Modality => SensoryModality.HairFollicle;
    public AxonFiberType FiberType { get; }
    public Vector3 Center { get; }
    public Vector3 Normal { get; }
    public float BoundingRadiusMm { get; }

    public List<float> PeripheralSpikeTimes { get; } = new();
    public List<float> CentralSpikeTimes { get; } = new();

    private DrgTJunction _drg;

    public HairFollicleNeuron(int id, HandZone zone, AxonFiberType fiberType, Vector3 center, Vector3 normal, float boundingRadiusMm = 4.0f)
    {
        Id = id;
        Zone = zone;
        FiberType = fiberType;
        Center = center;
        Normal = normal;
        BoundingRadiusMm = boundingRadiusMm;
        _drg = DrgTJunction.CreateDefault(fiberType);
    }

    public void Step(float timeMs, float dt, Func<Vector3, Vector3, float, SkinStimulusSample> sampleStimulus3D)
    {
        // TODO: Detect HairDeflectionVec angular velocity; C-LTMRs tune to slow stroking (1-10 cm/s) at ~32-34 C
    }
}

/// <summary>
/// Free nerve ending Thermoreceptor (A-delta Cold / TRPM8 or C-fiber Warmth / TRPV1-4).
/// </summary>
public class ThermoreceptorNeuron : ISensoryAfferent
{
    public int Id { get; }
    public HandZone Zone { get; }
    public SensoryModality Modality => SensoryModality.Thermoreceptor;
    public AxonFiberType FiberType { get; }
    public bool IsColdSensor { get; }
    public Vector3 Center { get; }
    public Vector3 Normal { get; }
    public float BoundingRadiusMm { get; }

    public List<float> PeripheralSpikeTimes { get; } = new();
    public List<float> CentralSpikeTimes { get; } = new();

    private DrgTJunction _drg;

    public ThermoreceptorNeuron(int id, HandZone zone, bool isColdSensor, Vector3 center, Vector3 normal, float boundingRadiusMm = 3.0f)
    {
        Id = id;
        Zone = zone;
        IsColdSensor = isColdSensor;
        FiberType = isColdSensor ? AxonFiberType.ADelta : AxonFiberType.C;
        Center = center;
        Normal = normal;
        BoundingRadiusMm = boundingRadiusMm;
        _drg = DrgTJunction.CreateDefault(FiberType);
    }

    public void Step(float timeMs, float dt, Func<Vector3, Vector3, float, SkinStimulusSample> sampleStimulus3D)
    {
        // TODO: Implement TRP channel gating (TRPM8 < 28 C for cold; TRPV3/4 > 34 C for warmth)
    }
}

/// <summary>
/// High-threshold Nociceptor (A-delta fast sharp pain vs. C-fiber slow polymodal/inflammatory pain).
/// </summary>
public class NociceptorNeuron : ISensoryAfferent
{
    public int Id { get; }
    public HandZone Zone { get; }
    public SensoryModality Modality => SensoryModality.Nociceptor;
    public AxonFiberType FiberType { get; }
    public Vector3 Center { get; }
    public Vector3 Normal { get; }
    public float BoundingRadiusMm { get; }
    public float InflammationSensitization { get; set; } // 0.0 (healthy) -> 1.0 (disables T-junction low-pass filter)

    public List<float> PeripheralSpikeTimes { get; } = new();
    public List<float> CentralSpikeTimes { get; } = new();

    private DrgTJunction _drg;

    public NociceptorNeuron(int id, HandZone zone, AxonFiberType fiberType, Vector3 center, Vector3 normal, float boundingRadiusMm = 3.5f)
    {
        Id = id;
        Zone = zone;
        FiberType = fiberType;
        Center = center;
        Normal = normal;
        BoundingRadiusMm = boundingRadiusMm;
        _drg = DrgTJunction.CreateDefault(fiberType);
    }

    public void Step(float timeMs, float dt, Func<Vector3, Vector3, float, SkinStimulusSample> sampleStimulus3D)
    {
        // TODO: Trigger only above high mechanical indentation (> 3.0 mm), extreme temp (< 15 C or > 43 C), or ChemicalDamageSignal > 0.2
    }
}
