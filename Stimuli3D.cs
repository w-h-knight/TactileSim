using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

public interface IStimulus3D
{
    bool IntersectsBoundingSphere(Vector3 center, float radiusMm);
    SkinStimulusSample Sample(Vector3 position, Vector3 surfaceNormal, float timeMs, float skinBlurSigmaMm);
}

public sealed class TouchProbe3D
{
    public Vector3 Center { get; init; }
    public float RadiusMm { get; init; } = 3.5f;
    public float PeakDepthMm { get; init; } = 1.2f;
    public float StartMs { get; init; } = 40f;
    public float RampMs { get; init; } = 60f;
    public float HoldMs { get; init; } = 250f;
    public float ReleaseMs { get; init; } = 60f;

    public float EvaluateTemporalDepth(float timeMs)
    {
        float endRamp = StartMs + RampMs;
        float endHold = endRamp + HoldMs;
        float endRelease = endHold + ReleaseMs;

        if (timeMs < StartMs || timeMs > endRelease)
            return 0f;

        if (timeMs < endRamp)
        {
            float phase = (timeMs - StartMs) / MathF.Max(0.001f, RampMs);
            return PeakDepthMm * 0.5f * (1f - MathF.Cos(MathF.PI * phase));
        }

        if (timeMs <= endHold)
            return PeakDepthMm;

        float relPhase = (timeMs - endHold) / MathF.Max(0.001f, ReleaseMs);
        return PeakDepthMm * 0.5f * (1f + MathF.Cos(MathF.PI * relPhase));
    }
}

public sealed class MultiProbeStimulus3D : IStimulus3D
{
    private readonly List<TouchProbe3D> _probes;

    public MultiProbeStimulus3D(List<TouchProbe3D> probes)
    {
        _probes = probes;
    }

    public bool IntersectsBoundingSphere(Vector3 center, float radiusMm)
    {
        for (int i = 0; i < _probes.Count; i++)
        {
            float reach = _probes[i].RadiusMm * 2.5f + radiusMm;
            if (Vector3.DistanceSquared(center, _probes[i].Center) <= reach * reach)
                return true;
        }
        return false;
    }

    public SkinStimulusSample Sample(Vector3 position, Vector3 surfaceNormal, float timeMs, float skinBlurSigmaMm)
    {
        float totalIndentation = 0f;

        for (int i = 0; i < _probes.Count; i++)
        {
            var p = _probes[i];
            float depth = p.EvaluateTemporalDepth(timeMs);
            if (depth <= 0.0001f) continue;

            float effSigma = MathF.Sqrt(p.RadiusMm * p.RadiusMm + skinBlurSigmaMm * skinBlurSigmaMm);
            float distSq = Vector3.DistanceSquared(position, p.Center);
            float falloff = MathF.Exp(-distSq / (2f * effSigma * effSigma));
            totalIndentation += depth * falloff;
        }

        return new SkinStimulusSample
        {
            IndentationMm = totalIndentation,
            TangentialShear = Vector3.Zero,
            HairDeflection = Vector3.Zero,
            SkinTemperatureC = 32.0f,
            ChemicalDistress = 0f
        };
    }
}

public sealed class MovingSweepStimulus3D : IStimulus3D
{
    public Vector3 StartPoint { get; init; }
    public Vector3 EndPoint { get; init; }
    public float ContactRadiusMm { get; init; } = 5.5f;
    public float PeakDepthMm { get; init; } = 0.9f;
    public float StartMs { get; init; } = 30f;
    public float DurationMs { get; init; } = 360f;
    public bool DorsalOnly { get; init; } = false;

    public bool IntersectsBoundingSphere(Vector3 center, float radiusMm)
    {
        Vector3 ab = EndPoint - StartPoint;
        float lenSq = ab.LengthSquared();
        float t = lenSq > 0.0001f ? Math.Clamp(Vector3.Dot(center - StartPoint, ab) / lenSq, 0f, 1f) : 0f;
        Vector3 closest = StartPoint + ab * t;
        float reach = ContactRadiusMm * 2.5f + radiusMm;
        return Vector3.DistanceSquared(center, closest) <= reach * reach;
    }

    public SkinStimulusSample Sample(Vector3 position, Vector3 surfaceNormal, float timeMs, float skinBlurSigmaMm)
    {
        if (timeMs < StartMs || timeMs > StartMs + DurationMs)
            return default;

        if (DorsalOnly && surfaceNormal.Z > 0.25f)
            return default;

        float u = (timeMs - StartMs) / MathF.Max(0.001f, DurationMs);
        Vector3 currentPos = Vector3.Lerp(StartPoint, EndPoint, u);
        Vector3 sweepDir = Vector3.Normalize(EndPoint - StartPoint);

        float envelope = MathF.Sin(MathF.PI * u);
        float effSigma = MathF.Sqrt(ContactRadiusMm * ContactRadiusMm + skinBlurSigmaMm * skinBlurSigmaMm);
        float distSq = Vector3.DistanceSquared(position, currentPos);
        float falloff = MathF.Exp(-distSq / (2f * effSigma * effSigma));
        float indentation = PeakDepthMm * envelope * falloff;

        return new SkinStimulusSample
        {
            IndentationMm = indentation,
            TangentialShear = sweepDir * (indentation * 0.35f),
            HairDeflection = DorsalOnly ? sweepDir * (indentation * 1.2f) : Vector3.Zero,
            SkinTemperatureC = 32.0f,
            ChemicalDistress = 0f
        };
    }
}
