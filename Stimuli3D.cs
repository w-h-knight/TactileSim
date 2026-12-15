using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

/// <summary>
/// Pluggable 3D physical stimulus and contact engine for TactileSim.
/// Evaluates normal indentation, tangential shear, hair deflection, temperature, and distress,
/// incorporating regional SkinBlurSigmaMm mechanical low-pass filtering so thicker palmar
/// and dorsal skin naturally spreads localized forces across neighboring receptors.
/// </summary>
public interface IStimulus3D
{
    string Name { get; }
    SkinStimulusSample Sample(Vector3 position, Vector3 normal, float skinBlurSigmaMm, float timeMs);

    /// <summary>
    /// Fast broad-phase bounding check allowing the simulator to skip untouched neurons.
    /// </summary>
    bool IsNeuronPotentiallyAffected(ISensoryAfferent neuron, float timeMs);
}

/// <summary>
/// 1. Multi-Point S-Curve Ramp-and-Hold 3D Probe (supports testing fingertips, palm, or dorsal skin).
/// </summary>
public sealed class MultiProbeStimulus3D : IStimulus3D
{
    public string Name { get; }
    private readonly List<Vector3> _probeCenters;
    private readonly float _probeRadiusMm;
    private readonly float _maxDepthMm;
    private readonly float _rampOnStartMs;
    private readonly float _rampOnDurationMs;
    private readonly float _holdDurationMs;
    private readonly float _rampOffDurationMs;

    public MultiProbeStimulus3D(
        string name,
        IEnumerable<Vector3> probeCenters,
        float probeRadiusMm = 2.0f,
        float maxDepthMm = 1.2f,
        float rampOnStartMs = 50f,
        float rampOnDurationMs = 100f,
        float holdDurationMs = 250f,
        float rampOffDurationMs = 80f)
    {
        Name = name;
        _probeCenters = new List<Vector3>(probeCenters);
        _probeRadiusMm = probeRadiusMm;
        _maxDepthMm = maxDepthMm;
        _rampOnStartMs = rampOnStartMs;
        _rampOnDurationMs = rampOnDurationMs;
        _holdDurationMs = holdDurationMs;
        _rampOffDurationMs = rampOffDurationMs;
    }

    private float EvaluateDepthEnvelope(float timeMs)
    {
        float holdStart = _rampOnStartMs + _rampOnDurationMs;
        float rampOffStart = holdStart + _holdDurationMs;
        float endMs = rampOffStart + _rampOffDurationMs;

        if (timeMs < _rampOnStartMs || timeMs >= endMs)
            return 0f;

        if (timeMs < holdStart)
        {
            float phase = (timeMs - _rampOnStartMs) / _rampOnDurationMs;
            return _maxDepthMm * 0.5f * (1f - MathF.Cos(MathF.PI * phase));
        }

        if (timeMs < rampOffStart)
            return _maxDepthMm;

        float offPhase = (timeMs - rampOffStart) / _rampOffDurationMs;
        return _maxDepthMm * 0.5f * (1f + MathF.Cos(MathF.PI * offPhase));
    }

    public bool IsNeuronPotentiallyAffected(ISensoryAfferent neuron, float timeMs)
    {
        float endMs = _rampOnStartMs + _rampOnDurationMs + _holdDurationMs + _rampOffDurationMs + 10f;
        if (timeMs < _rampOnStartMs || timeMs > endMs)
            return false;

        float effectiveSigma = MathF.Sqrt(_probeRadiusMm * _probeRadiusMm + neuron.SkinBlurSigmaMm * neuron.SkinBlurSigmaMm);
        float cutoff = neuron.BoundingRadiusMm + effectiveSigma * 3.2f;
        float cutoffSq = cutoff * cutoff;

        for (int i = 0; i < _probeCenters.Count; i++)
        {
            if (Vector3.DistanceSquared(neuron.Center, _probeCenters[i]) <= cutoffSq)
                return true;
        }
        return false;
    }

    public SkinStimulusSample Sample(Vector3 position, Vector3 normal, float skinBlurSigmaMm, float timeMs)
    {
        float depth = EvaluateDepthEnvelope(timeMs);
        if (depth <= 0f)
            return new SkinStimulusSample(0f, Vector3.Zero, Vector3.Zero, 33.0f, 0f);

        // Convolve physical probe radius with regional skin mechanical blur (SkinBlurSigmaMm)
        float effectiveSigma = MathF.Sqrt(_probeRadiusMm * _probeRadiusMm + skinBlurSigmaMm * skinBlurSigmaMm);
        float twoSigmaSq = 2f * effectiveSigma * effectiveSigma;

        float totalIndentation = 0f;
        for (int i = 0; i < _probeCenters.Count; i++)
        {
            float dSq = Vector3.DistanceSquared(position, _probeCenters[i]);
            if (dSq < twoSigmaSq * 6f)
            {
                totalIndentation += depth * MathF.Exp(-dSq / twoSigmaSq);
            }
        }

        return new SkinStimulusSample(
            IndentationMm: totalIndentation,
            TangentialShear: Vector3.Zero,
            HairDeflection: Vector3.Zero,
            TemperatureCelsius: 33.0f,
            ChemicalDistress: 0f);
    }
}

/// <summary>
/// 2. 3D Cylinder Grasp Stimulus: Simulates wrapping the fingers and palm around a vertical
/// or angled 3D cylinder (e.g., holding a bottle or handle), generating normal indentation
/// and downward gravitational tangential shear across palmar pads.
/// </summary>
public sealed class CylinderGraspStimulus3D : IStimulus3D
{
    public string Name => $"3D Cylinder Grasp (R={_cylinderRadiusMm:F1} mm)";
    private readonly Vector3 _axisOrigin;
    private readonly Vector3 _axisDir;
    private readonly float _cylinderRadiusMm;
    private readonly float _maxPenetrationMm;
    private readonly float _graspStartMs;
    private readonly float _graspEndMs;

    public CylinderGraspStimulus3D(
        Vector3 axisOrigin,
        Vector3 axisDir,
        float cylinderRadiusMm = 26.0f,
        float maxPenetrationMm = 1.1f,
        float graspStartMs = 40f,
        float graspEndMs = 460f)
    {
        _axisOrigin = axisOrigin;
        _axisDir = Vector3.Normalize(axisDir);
        _cylinderRadiusMm = cylinderRadiusMm;
        _maxPenetrationMm = maxPenetrationMm;
        _graspStartMs = graspStartMs;
        _graspEndMs = graspEndMs;
    }

    public bool IsNeuronPotentiallyAffected(ISensoryAfferent neuron, float timeMs)
    {
        if (timeMs < _graspStartMs || timeMs > _graspEndMs + 10f)
            return false;

        // Only palmar-facing surfaces contact the grasped cylinder
        if (neuron.Normal.Z < -0.15f)
            return false;

        Vector3 toNeuron = neuron.Center - _axisOrigin;
        Vector3 closestOnAxis = _axisOrigin + _axisDir * Vector3.Dot(toNeuron, _axisDir);
        float radialDist = Vector3.Distance(neuron.Center, closestOnAxis);

        return MathF.Abs(radialDist - _cylinderRadiusMm) <= (neuron.BoundingRadiusMm + 12.0f);
    }

    public SkinStimulusSample Sample(Vector3 position, Vector3 normal, float skinBlurSigmaMm, float timeMs)
    {
        if (timeMs < _graspStartMs || timeMs > _graspEndMs || normal.Z < -0.15f)
            return new SkinStimulusSample(0f, Vector3.Zero, Vector3.Zero, 33.0f, 0f);

        // Smooth ramp-in (60 ms) and ramp-out (60 ms)
        float env = 1f;
        if (timeMs < _graspStartMs + 60f)
            env = 0.5f * (1f - MathF.Cos(MathF.PI * (timeMs - _graspStartMs) / 60f));
        else if (timeMs > _graspEndMs - 60f)
            env = 0.5f * (1f + MathF.Cos(MathF.PI * (timeMs - (_graspEndMs - 60f)) / 60f));

        Vector3 toPt = position - _axisOrigin;
        Vector3 closestOnAxis = _axisOrigin + _axisDir * Vector3.Dot(toPt, _axisDir);
        Vector3 radialOut = position - closestOnAxis;
        float dist = radialOut.Length();

        float signedGap = dist - _cylinderRadiusMm;
        float sigma = MathF.Max(1.5f, skinBlurSigmaMm * 1.4f);
        float contactWeight = MathF.Exp(-(signedGap * signedGap) / (2f * sigma * sigma));

        float indentation = _maxPenetrationMm * env * contactWeight;
        // Gravity pulls gripped cylinder downward (-Y), creating tangential skin shear
        Vector3 gravityShear = new Vector3(0f, -0.35f * indentation, 0f);

        return new SkinStimulusSample(
            IndentationMm: indentation,
            TangentialShear: gravityShear,
            HairDeflection: Vector3.Zero,
            TemperatureCelsius: 29.5f, // Slightly cool object surface
            ChemicalDistress: 0f);
    }
}

/// <summary>
/// 3. Moving 3D Sweep / Brush Stimulus: Sweeps a smooth contact wave across palmar or dorsal skin
/// (incorporating regional SkinBlurSigmaMm so dorsal touch domes respond continuously to moving brushes).
/// </summary>
public sealed class MovingSweepStimulus3D : IStimulus3D
{
    public string Name { get; }
    private readonly Vector3 _startPos;
    private readonly Vector3 _endPos;
    private readonly float _startMs;
    private readonly float _durationMs;
    private readonly float _brushRadiusMm;
    private readonly float _peakDepthMm;
    private readonly bool _dorsalOnly;

    public MovingSweepStimulus3D(
        string name,
        Vector3 startPos,
        Vector3 endPos,
        float startMs = 30f,
        float durationMs = 420f,
        float brushRadiusMm = 4.5f,
        float peakDepthMm = 0.85f,
        bool dorsalOnly = false)
    {
        Name = name;
        _startPos = startPos;
        _endPos = endPos;
        _startMs = startMs;
        _durationMs = durationMs;
        _brushRadiusMm = brushRadiusMm;
        _peakDepthMm = peakDepthMm;
        _dorsalOnly = dorsalOnly;
    }

    private Vector3 GetCurrentSweepCenter(float timeMs)
    {
        float t = Math.Clamp((timeMs - _startMs) / _durationMs, 0f, 1f);
        return Vector3.Lerp(_startPos, _endPos, t);
    }

    public bool IsNeuronPotentiallyAffected(ISensoryAfferent neuron, float timeMs)
    {
        if (timeMs < _startMs || timeMs > _startMs + _durationMs + 10f)
            return false;

        if (_dorsalOnly && neuron.Normal.Z > 0.1f)
            return false;

        Vector3 center = GetCurrentSweepCenter(timeMs);
        float effectiveSigma = MathF.Sqrt(_brushRadiusMm * _brushRadiusMm + neuron.SkinBlurSigmaMm * neuron.SkinBlurSigmaMm);
        float cutoff = neuron.BoundingRadiusMm + effectiveSigma * 3.2f;
        return Vector3.DistanceSquared(neuron.Center, center) <= cutoff * cutoff;
    }

    public SkinStimulusSample Sample(Vector3 position, Vector3 normal, float skinBlurSigmaMm, float timeMs)
    {
        if (timeMs < _startMs || timeMs > _startMs + _durationMs)
            return new SkinStimulusSample(0f, Vector3.Zero, Vector3.Zero, 33.0f, 0f);

        if (_dorsalOnly && normal.Z > 0.1f)
            return new SkinStimulusSample(0f, Vector3.Zero, Vector3.Zero, 33.0f, 0f);

        Vector3 sweepCenter = GetCurrentSweepCenter(timeMs);
        Vector3 sweepDir = Vector3.Normalize(_endPos - _startPos);

        // Convolve brush width with regional SkinBlurSigmaMm (creates continuous dorsal touch-dome activation)
        float effectiveSigma = MathF.Sqrt(_brushRadiusMm * _brushRadiusMm + skinBlurSigmaMm * skinBlurSigmaMm);
        float dSq = Vector3.DistanceSquared(position, sweepCenter);
        float indentation = _peakDepthMm * MathF.Exp(-dSq / (2f * effectiveSigma * effectiveSigma));

        Vector3 tangential = sweepDir * (indentation * 0.5f);
        Vector3 hairDeflect = normal.Z < -0.2f ? sweepDir * (indentation * 1.2f) : Vector3.Zero;

        return new SkinStimulusSample(
            IndentationMm: indentation,
            TangentialShear: tangential,
            HairDeflection: hairDeflect,
            TemperatureCelsius: 33.0f,
            ChemicalDistress: 0f);
    }
}
