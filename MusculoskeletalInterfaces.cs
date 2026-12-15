using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

/// <summary>
/// Physiological angular range-of-motion bounds (radians) for an anatomical joint,
/// including optional flexion-coupled abduction narrowing (e.g. MCP collateral ligament tightening).
/// </summary>
public readonly record struct JointRomLimits(
    float MinFlexionRad,
    float MaxFlexionRad,
    float MinAbductionRad,
    float MaxAbductionRad,
    float FlexionCoupledAbductionAttenuation = 0.0f)
{
    private const float DegToRad = MathF.PI / 180f;

    public static JointRomLimits FromDegrees(
        float minFlexDeg,
        float maxFlexDeg,
        float minAbdDeg = 0f,
        float maxAbdDeg = 0f,
        float flexionCoupledAbductionAttenuation = 0f)
        => new(
            minFlexDeg * DegToRad,
            maxFlexDeg * DegToRad,
            minAbdDeg * DegToRad,
            maxAbdDeg * DegToRad,
            Math.Clamp(flexionCoupledAbductionAttenuation, 0f, 0.95f));

    /// <summary>
    /// Clamps requested flexion and abduction angles to strict human physiological bounds.
    /// </summary>
    public (float FlexionRad, float AbductionRad) Clamp(float flexionRad, float abductionRad)
    {
        float clampedFlex = Math.Clamp(flexionRad, MinFlexionRad, MaxFlexionRad);

        float abdScale = 1.0f;
        if (FlexionCoupledAbductionAttenuation > 0f && MaxFlexionRad > 1e-4f && clampedFlex > 0f)
        {
            float flexFrac = Math.Clamp(clampedFlex / MaxFlexionRad, 0f, 1f);
            abdScale = 1.0f - FlexionCoupledAbductionAttenuation * flexFrac;
        }

        float clampedAbd = Math.Clamp(abductionRad, MinAbductionRad * abdScale, MaxAbductionRad * abdScale);
        return (clampedFlex, clampedAbd);
    }

    /// <summary>
    /// Normalized proximity [0..1] to the nearest joint limit (drives capsule/ligament passive torque & joint receptors).
    /// </summary>
    public float EvaluateLimitProximity(float flexionRad, float abductionRad)
    {
        float flexSpan = MathF.Max(1e-4f, MaxFlexionRad - MinFlexionRad);
        float flexLow = (flexionRad - MinFlexionRad) / flexSpan;
        float flexHigh = (MaxFlexionRad - flexionRad) / flexSpan;
        float minEdge = MathF.Min(flexLow, flexHigh);

        float abdSpan = MaxAbductionRad - MinAbductionRad;
        if (abdSpan > 1e-4f)
        {
            float abdLow = (abductionRad - MinAbductionRad) / abdSpan;
            float abdHigh = (MaxAbductionRad - abductionRad) / abdSpan;
            minEdge = MathF.Min(minEdge, MathF.Min(abdLow, abdHigh));
        }

        // Ramp sharply in the outer 15% of physiological ROM
        return Math.Clamp(1.0f - (minEdge / 0.15f), 0f, 1f);
    }
}

/// <summary>
/// Body-agnostic contract for any skeletal region (RightHand, Forearm, Foot, LowerLimb, Pelvis),
/// exposing bones, joints, and fast O(1)-per-bone spatial clearance queries.
/// </summary>
public interface ISkeletalRegion
{
    string RegionName { get; }
    IReadOnlyList<HandBone> Bones { get; }
    IReadOnlyList<HandJoint> Joints { get; }

    float DistanceToNearestBone(Vector3 point, out HandBone nearestBone, out Vector3 closestSurfacePoint);
    bool IsInsideBone(Vector3 point, float marginMm = 0f);
    Vector3 ProjectOutsideBone(Vector3 point, float minClearanceMm = 0.5f);
    float ComputeTissueThicknessOverBone(Vector3 skinPoint);
    float DistanceToNearestJoint(Vector3 point, out HandJoint nearestJoint);
}

public interface IMuscleUnit
{
    string Name { get; }
    MuscleGroup Group { get; }
    MuscleBiophysicalParams Params { get; }
    Vector3 Origin { get; }
    Vector3 Insertion { get; }
    Vector3 BellyCenter { get; }
    Vector3 EffectiveBellyRadiiMm { get; }
    float Activation { get; set; }
    float StretchRatio { get; set; }
    float StretchVelocityPerMs { get; set; }
    float CurrentForceNewtons { get; }
    float SignedDistance(Vector3 p);
    void UpdateHillMechanics(float dtMs, float stretchRatio, float stretchVelocityPerMs);
}

public interface ITendonUnit
{
    string Name { get; }
    string RegionGroup { get; }
    TendonOriginType OriginType { get; }
    TendonBiophysicalParams Params { get; }
    Vector3[] Path { get; }
    Vector3 GtoSitePosition { get; }
    float ExcursionMm { get; }
    float SlidingSpeedMmPerMs { get; }
    float TensionNewtons { get; }
    float SignedDistance(Vector3 p);
}

public interface ILigamentUnit
{
    string Name { get; }
    LigamentCategory Category { get; }
    Vector3 Start { get; }
    Vector3 End { get; }
    float ThicknessRadiusMm { get; }
    float StiffnessMPa { get; }
    float PassiveTensionNewtons { get; }
    float SignedDistance(Vector3 p);
}

/// <summary>
/// Body-agnostic contract for soft-tissue musculature, tendons, and ligaments of any anatomical region
/// (hand, forearm, foot, leg), enabling shared Hill-type biomechanics and tissue-field queries.
/// </summary>
public interface IMusculatureRegion
{
    string RegionName { get; }
    IReadOnlyList<IMuscleUnit> Muscles { get; }
    IReadOnlyList<ITendonUnit> Tendons { get; }
    IReadOnlyList<ILigamentUnit> Ligaments { get; }

    MusculoskeletalSample QueryStructureAt(Vector3 p, ISkeletalRegion skeleton);
}

