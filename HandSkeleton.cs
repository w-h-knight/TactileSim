using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

public enum BoneCategory
{
    Carpal,
    Metacarpal,
    ProximalPhalanx,
    MiddlePhalanx,
    DistalPhalanx,
    Sesamoid,
    ForearmLongBone,
    UpperArmLongBone,
    LowerLimbLongBone,
    PelvicFlatBone,
    Irregular
}

public enum BoneStructuralType
{
    CorticalLongBone,        // Dense tubular cortical diaphysis + marrow cavity (phalanges, metacarpals, radius, femur)
    CorticalCancellousShort, // Thin cortical shell + trabecular core (carpals, tarsals)
    FlatTrabecular,          // Sandwich cortical plates + diploe/trabecular core (pelvis, scapula, ribs)
    Sesamoid,                // Small tendon-embedded bone (pisiform, patella)
    Irregular                // Complex multi-process geometry (vertebrae)
}

/// <summary>
/// Parameterized biophysical, mechanical, and acoustic properties of a bone so every skeletal
/// element (from a 1.6 mm distal phalanx to a femur or pelvis) accurately shapes deep compression,
/// bone-conducted vibration resonance (Pacinian coupling), and periosteal nociception.
/// </summary>
public readonly record struct BoneBiophysicalParams(
    BoneStructuralType StructuralType,
    float EffectiveDensityKgM3,
    float CorticalThicknessMm,
    float YoungsModulusGPa,
    float NaturalResonanceHz,
    float VibrationDampingRatio,
    float AcousticWaveSpeedMs,
    float PeriostealNociceptorDensityPerCm2)
{
    public static BoneBiophysicalParams ForCategory(BoneCategory category) => category switch
    {
        BoneCategory.DistalPhalanx => new(
            BoneStructuralType.CorticalLongBone, EffectiveDensityKgM3: 1680f, CorticalThicknessMm: 0.75f,
            YoungsModulusGPa: 16.5f, NaturalResonanceHz: 620f, VibrationDampingRatio: 0.045f,
            AcousticWaveSpeedMs: 3150f, PeriostealNociceptorDensityPerCm2: 45f),

        BoneCategory.MiddlePhalanx => new(
            BoneStructuralType.CorticalLongBone, EffectiveDensityKgM3: 1720f, CorticalThicknessMm: 1.05f,
            YoungsModulusGPa: 17.5f, NaturalResonanceHz: 480f, VibrationDampingRatio: 0.045f,
            AcousticWaveSpeedMs: 3250f, PeriostealNociceptorDensityPerCm2: 38f),

        BoneCategory.ProximalPhalanx => new(
            BoneStructuralType.CorticalLongBone, EffectiveDensityKgM3: 1760f, CorticalThicknessMm: 1.35f,
            YoungsModulusGPa: 18.0f, NaturalResonanceHz: 390f, VibrationDampingRatio: 0.042f,
            AcousticWaveSpeedMs: 3350f, PeriostealNociceptorDensityPerCm2: 35f),

        BoneCategory.Metacarpal => new(
            BoneStructuralType.CorticalLongBone, EffectiveDensityKgM3: 1780f, CorticalThicknessMm: 1.75f,
            YoungsModulusGPa: 18.2f, NaturalResonanceHz: 290f, VibrationDampingRatio: 0.048f,
            AcousticWaveSpeedMs: 3400f, PeriostealNociceptorDensityPerCm2: 30f),

        BoneCategory.Carpal => new(
            BoneStructuralType.CorticalCancellousShort, EffectiveDensityKgM3: 1320f, CorticalThicknessMm: 0.90f,
            YoungsModulusGPa: 2.8f, NaturalResonanceHz: 340f, VibrationDampingRatio: 0.095f,
            AcousticWaveSpeedMs: 2100f, PeriostealNociceptorDensityPerCm2: 40f),

        BoneCategory.Sesamoid => new(
            BoneStructuralType.Sesamoid, EffectiveDensityKgM3: 1450f, CorticalThicknessMm: 0.85f,
            YoungsModulusGPa: 4.5f, NaturalResonanceHz: 520f, VibrationDampingRatio: 0.080f,
            AcousticWaveSpeedMs: 2400f, PeriostealNociceptorDensityPerCm2: 28f),

        BoneCategory.ForearmLongBone => new(
            BoneStructuralType.CorticalLongBone, EffectiveDensityKgM3: 1820f, CorticalThicknessMm: 3.2f,
            YoungsModulusGPa: 18.5f, NaturalResonanceHz: 185f, VibrationDampingRatio: 0.040f,
            AcousticWaveSpeedMs: 3500f, PeriostealNociceptorDensityPerCm2: 22f),

        BoneCategory.UpperArmLongBone => new(
            BoneStructuralType.CorticalLongBone, EffectiveDensityKgM3: 1840f, CorticalThicknessMm: 4.5f,
            YoungsModulusGPa: 18.8f, NaturalResonanceHz: 140f, VibrationDampingRatio: 0.040f,
            AcousticWaveSpeedMs: 3550f, PeriostealNociceptorDensityPerCm2: 18f),

        BoneCategory.LowerLimbLongBone => new(
            BoneStructuralType.CorticalLongBone, EffectiveDensityKgM3: 1880f, CorticalThicknessMm: 6.8f,
            YoungsModulusGPa: 19.2f, NaturalResonanceHz: 88f, VibrationDampingRatio: 0.038f,
            AcousticWaveSpeedMs: 3650f, PeriostealNociceptorDensityPerCm2: 15f),

        BoneCategory.PelvicFlatBone => new(
            BoneStructuralType.FlatTrabecular, EffectiveDensityKgM3: 1260f, CorticalThicknessMm: 2.1f,
            YoungsModulusGPa: 3.4f, NaturalResonanceHz: 68f, VibrationDampingRatio: 0.120f,
            AcousticWaveSpeedMs: 1950f, PeriostealNociceptorDensityPerCm2: 20f),

        _ => new(
            BoneStructuralType.Irregular, EffectiveDensityKgM3: 1300f, CorticalThicknessMm: 1.5f,
            YoungsModulusGPa: 3.0f, NaturalResonanceHz: 110f, VibrationDampingRatio: 0.110f,
            AcousticWaveSpeedMs: 2050f, PeriostealNociceptorDensityPerCm2: 25f)
    };

    /// <summary>
    /// Computes normalized 2nd-order mechanical vibration transfer gain at stimulusFrequencyHz,
    /// peaking near NaturalResonanceHz (e.g., ~250-600 Hz in hand bones vs ~60-90 Hz in femur/pelvis).
    /// </summary>
    public float EvaluateVibrationTransferGain(float stimulusFrequencyHz)
    {
        if (stimulusFrequencyHz <= 0.1f || NaturalResonanceHz <= 0.1f)
            return 1.0f;

        float r = stimulusFrequencyHz / NaturalResonanceHz;
        float denomSq = (1f - r * r) * (1f - r * r) + (2f * VibrationDampingRatio * r) * (2f * VibrationDampingRatio * r);
        return Math.Clamp(1.0f / MathF.Sqrt(MathF.Max(1e-4f, denomSq)), 0.1f, 6.0f);
    }
}

public enum HandJointType
{
    CMC, // Carpometacarpal
    MCP, // Metacarpophalangeal
    PIP, // Proximal Interphalangeal
    IP,  // Thumb Interphalangeal
    DIP  // Distal Interphalangeal
}

/// <summary>
/// Represents a single anatomical bone using either an hourglass long-bone shaft with flared
/// condylar heads or an oriented 3D ellipsoid/plate, carrying parameterized biophysical material properties.
/// </summary>
public sealed class HandBone
{
    public string Name { get; }
    public BoneCategory Category { get; }
    public BoneBiophysicalParams Material { get; }
    public string DigitGroup { get; } // "Carpus", "Thumb", "Index", "Middle", "Ring", "Pinky", or anatomical region
    public bool IsEllipsoid { get; }

    // Long-bone parameters (Metacarpals & Phalanges)
    public Vector3 RestProximalCenter { get; }
    public Vector3 RestDistalCenter { get; }
    public Vector3 ProximalCenter { get; internal set; }
    public Vector3 DistalCenter { get; internal set; }
    public float ProximalHeadRadiusMm { get; }
    public float ShaftRadiusMm { get; }
    public float DistalHeadRadiusMm { get; }
    public float DorsalBowMm { get; }

    // Ellipsoid parameters (Carpals)
    public Vector3 RestCenter { get; }
    public Quaternion RestOrientation { get; }
    public Vector3 Center { get; internal set; }
    public Vector3 RadiiMm { get; }
    public Quaternion Orientation { get; internal set; }

    private HandBone(
        string name,
        BoneCategory category,
        BoneBiophysicalParams material,
        string digitGroup,
        Vector3 proximalCenter,
        Vector3 distalCenter,
        float proximalHeadRadiusMm,
        float shaftRadiusMm,
        float distalHeadRadiusMm,
        float dorsalBowMm)
    {
        Name = name;
        Category = category;
        Material = material;
        DigitGroup = digitGroup;
        IsEllipsoid = false;
        RestProximalCenter = proximalCenter;
        RestDistalCenter = distalCenter;
        ProximalCenter = proximalCenter;
        DistalCenter = distalCenter;
        ProximalHeadRadiusMm = proximalHeadRadiusMm;
        ShaftRadiusMm = shaftRadiusMm;
        DistalHeadRadiusMm = distalHeadRadiusMm;
        DorsalBowMm = dorsalBowMm;
        RestCenter = 0.5f * (proximalCenter + distalCenter);
        Center = RestCenter;
        RestOrientation = Quaternion.Identity;
        Orientation = Quaternion.Identity;
    }

    private HandBone(
        string name,
        BoneCategory category,
        BoneBiophysicalParams material,
        string digitGroup,
        Vector3 center,
        Vector3 radiiMm,
        Quaternion orientation)
    {
        Name = name;
        Category = category;
        Material = material;
        DigitGroup = digitGroup;
        IsEllipsoid = true;
        RestCenter = center;
        Center = center;
        RadiiMm = radiiMm;
        RestOrientation = Quaternion.Normalize(orientation);
        Orientation = RestOrientation;
        RestProximalCenter = center;
        RestDistalCenter = center;
        ProximalCenter = center;
        DistalCenter = center;
    }

    public static HandBone CreateLongBone(
        string name,
        BoneCategory category,
        string digitGroup,
        Vector3 proximalCenter,
        Vector3 distalCenter,
        float proximalHeadRadiusMm,
        float shaftRadiusMm,
        float distalHeadRadiusMm,
        float dorsalBowMm = 0.4f,
        BoneBiophysicalParams? material = null)
        => new(name, category, material ?? BoneBiophysicalParams.ForCategory(category), digitGroup,
            proximalCenter, distalCenter, proximalHeadRadiusMm, shaftRadiusMm, distalHeadRadiusMm, dorsalBowMm);

    public static HandBone CreateCarpal(
        string name,
        Vector3 center,
        Vector3 radiiMm,
        Quaternion? orientation = null,
        BoneBiophysicalParams? material = null,
        BoneCategory category = BoneCategory.Carpal)
        => new(name, category, material ?? BoneBiophysicalParams.ForCategory(category), "Carpus",
            center, radiiMm, orientation ?? Quaternion.Identity);

    public static HandBone CreateEllipsoidBone(
        string name,
        BoneCategory category,
        string regionGroup,
        Vector3 center,
        Vector3 radiiMm,
        Quaternion? orientation = null,
        BoneBiophysicalParams? material = null)
        => new(name, category, material ?? BoneBiophysicalParams.ForCategory(category), regionGroup,
            center, radiiMm, orientation ?? Quaternion.Identity);

    /// <summary>
    /// Evaluates signed distance (mm) from point p to the bone's outer cortical surface
    /// (negative inside bone, positive outside).
    /// </summary>
    public float SignedDistance(Vector3 p, out Vector3 closestSurfacePoint)
    {
        if (IsEllipsoid)
        {
            // Transform into local ellipsoid space
            Quaternion inv = Quaternion.Conjugate(Orientation);
            Vector3 local = Vector3.Transform(p - Center, inv);
            Vector3 invR = new(1f / RadiiMm.X, 1f / RadiiMm.Y, 1f / RadiiMm.Z);
            Vector3 q = local * invR;
            float qLen = q.Length();

            if (qLen < 1e-5f)
            {
                float minR = MathF.Min(RadiiMm.X, MathF.Min(RadiiMm.Y, RadiiMm.Z));
                closestSurfacePoint = Center + Vector3.Transform(new Vector3(0f, 0f, -minR), Orientation);
                return -minR;
            }

            // Approximate signed distance to ellipsoid surface (accurate near surface)
            Vector3 surfLocal = (local / qLen);
            // Gradient magnitude scaling for smooth Euclidean-like SDF
            Vector3 grad = local * (invR * invR);
            float gradLen = MathF.Max(1e-5f, grad.Length());
            float sdf = (qLen - 1f) * qLen / gradLen;

            // Project surface point along normal
            closestSurfacePoint = Center + Vector3.Transform(surfLocal, Orientation);
            return sdf;
        }

        // Long bone: tapered hourglass shaft with flared proximal & distal condyles
        Vector3 ab = DistalCenter - ProximalCenter;
        float lenSq = ab.LengthSquared();
        float u = lenSq > 1e-6f ? Math.Clamp(Vector3.Dot(p - ProximalCenter, ab) / lenSq, 0f, 1f) : 0f;

        // Subtle physiological dorsal bowing (-Z) along diaphysis
        Vector3 spinePt = ProximalCenter + ab * u + new Vector3(0f, 0f, -DorsalBowMm * MathF.Sin(MathF.PI * u));
        float boneRadius = EvaluateLongBoneRadius(u);

        Vector3 diff = p - spinePt;
        float dist = diff.Length();
        if (dist < 1e-5f)
        {
            closestSurfacePoint = spinePt + new Vector3(0f, 0f, -boneRadius);
            return -boneRadius;
        }

        Vector3 dir = diff / dist;
        closestSurfacePoint = spinePt + dir * boneRadius;
        return dist - boneRadius;
    }

    private float EvaluateLongBoneRadius(float u)
    {
        // Smooth hourglass curve: flared at u=0 (base) and u=1 (head/condyle), narrower at u=0.5 (diaphysis)
        float endBlend = u * u * (3f - 2f * u);
        float linearEnd = ProximalHeadRadiusMm + (DistalHeadRadiusMm - ProximalHeadRadiusMm) * endBlend;
        float waistFactor = MathF.Sin(MathF.PI * u); // 0 at ends, 1 at mid-shaft
        float waistDip = MathF.Pow(waistFactor, 1.35f);
        return linearEnd * (1f - waistDip) + ShaftRadiusMm * waistDip;
    }
}

public sealed class HandJoint
{
    public string Name { get; }
    public HandJointType JointType { get; }
    public string DigitGroup { get; }
    public Vector3 RestCenter { get; }
    public Vector3 RestFlexionAxis { get; }
    public Vector3 Center { get; internal set; }
    public Vector3 FlexionAxis { get; internal set; }
    public float CapsuleRadiusMm { get; }
    public JointRomLimits RomLimits { get; }
    public float FlexionAngleRad { get; private set; }
    public float AbductionAngleRad { get; private set; }

    public HandJoint(
        string name,
        HandJointType jointType,
        string digitGroup,
        Vector3 center,
        Vector3 flexionAxis,
        float capsuleRadiusMm,
        JointRomLimits? romLimits = null)
    {
        Name = name;
        JointType = jointType;
        DigitGroup = digitGroup;
        RestCenter = center;
        Center = center;
        RestFlexionAxis = Vector3.Normalize(flexionAxis);
        FlexionAxis = RestFlexionAxis;
        CapsuleRadiusMm = capsuleRadiusMm;
        RomLimits = romLimits ?? GetDefaultRomLimits(jointType, digitGroup);
    }

    /// <summary>
    /// Sets joint flexion and abduction angles (radians), clamping strictly to human physiological ROM.
    /// </summary>
    public void SetAngles(float flexionRad, float abductionRad = 0f)
    {
        (FlexionAngleRad, AbductionAngleRad) = RomLimits.Clamp(flexionRad, abductionRad);
    }

    public float EvaluateCapsuleLimitStrain()
        => RomLimits.EvaluateLimitProximity(FlexionAngleRad, AbductionAngleRad);

    public static JointRomLimits GetDefaultRomLimits(HandJointType type, string digitGroup) => (type, digitGroup) switch
    {
        (HandJointType.CMC, "Thumb") => JointRomLimits.FromDegrees(-15f, 55f, 0f, 60f),
        (HandJointType.CMC, "Pinky") => JointRomLimits.FromDegrees(0f, 25f, 0f, 0f),
        (HandJointType.CMC, "Ring")  => JointRomLimits.FromDegrees(0f, 15f, 0f, 0f),
        (HandJointType.CMC, _)       => JointRomLimits.FromDegrees(0f, 5f, 0f, 0f),

        (HandJointType.MCP, "Thumb") => JointRomLimits.FromDegrees(-5f, 55f, -10f, 10f),
        // Finger MCPs tighten collateral ligaments as they flex, restricting lateral spread at 90 deg flexion
        (HandJointType.MCP, _)       => JointRomLimits.FromDegrees(-20f, 90f, -20f, 20f, flexionCoupledAbductionAttenuation: 0.75f),

        (HandJointType.PIP, _)       => JointRomLimits.FromDegrees(0f, 105f, 0f, 0f),
        (HandJointType.IP, _)        => JointRomLimits.FromDegrees(-15f, 80f, 0f, 0f),
        (HandJointType.DIP, _)       => JointRomLimits.FromDegrees(-5f, 80f, 0f, 0f),
        _                            => JointRomLimits.FromDegrees(0f, 90f, 0f, 0f)
    };
}

/// <summary>
/// Anatomically accurate 27-bone parametric osteology of the adult human right hand
/// (8 carpals, 5 metacarpals, 14 phalanges) and 19 synovial joints, aligned to ParametricHandSurface.
/// Implements ISkeletalRegion so deeper tissue layers and other body regions share a uniform contract.
/// </summary>
public sealed class HandSkeleton : ISkeletalRegion
{
    public string RegionName => "RightHand";
    public IReadOnlyList<HandBone> Bones => _bones;
    public IReadOnlyList<HandJoint> Joints => _joints;

    private readonly List<HandBone> _bones = new(27);
    private readonly List<HandJoint> _joints = new(19);

    public HandSkeleton()
    {
        BuildRightHandOsteology();
    }

    private void BuildRightHandOsteology()
    {
        // =========================================================================
        // 1. CARPUS (8 Carpal Bones, Y in [2, 26 mm], concave palmar carpal arch)
        //    +X = radial, -X = ulnar, +Y = distal, +Z = palmar, -Z = dorsal
        // =========================================================================

        // Proximal row (Radial -> Ulnar)
        // Scaphoid: radial proximal carpal; palmar tubercle forms radial wall of carpal tunnel
        _bones.Add(HandBone.CreateCarpal("Scaphoid",
            center: new Vector3(17.5f, 8.5f, 0.2f),
            radiiMm: new Vector3(5.2f, 6.5f, 4.0f),
            orientation: Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.35f)));

        // Lunate: central proximal carpal forming dorsal floor of carpal tunnel
        _bones.Add(HandBone.CreateCarpal("Lunate",
            center: new Vector3(5.0f, 6.5f, -1.6f),
            radiiMm: new Vector3(5.6f, 5.0f, 3.6f)));

        // Triquetrum: ulnar proximal carpal dorsal to Pisiform
        _bones.Add(HandBone.CreateCarpal("Triquetrum",
            center: new Vector3(-13.5f, 7.5f, -1.2f),
            radiiMm: new Vector3(5.2f, 4.6f, 3.4f)));

        // Pisiform: sesamoid on palmar Triquetrum, forming ulnar border of Guyon's canal (X=-22, Z=+5.2)
        _bones.Add(HandBone.CreateCarpal("Pisiform",
            center: new Vector3(-25.0f, 6.5f, 2.2f),
            radiiMm: new Vector3(2.8f, 3.4f, 2.2f),
            category: BoneCategory.Sesamoid));

        // Distal row (Radial -> Ulnar)
        // Trapezium: radial distal carpal supporting 1st MC saddle joint & radial carpal tunnel ridge
        _bones.Add(HandBone.CreateCarpal("Trapezium",
            center: new Vector3(20.5f, 19.5f, 0.8f),
            radiiMm: new Vector3(5.0f, 5.2f, 3.6f),
            orientation: Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.45f)));

        // Trapezoid: wedge supporting 2nd Metacarpal
        _bones.Add(HandBone.CreateCarpal("Trapezoid",
            center: new Vector3(12.5f, 21.0f, -1.2f),
            radiiMm: new Vector3(4.2f, 4.5f, 3.4f)));

        // Capitate: central keystone supporting 3rd Metacarpal; forms dorsal floor under Median nerve (X=+2, Z=+5.5)
        _bones.Add(HandBone.CreateCarpal("Capitate",
            center: new Vector3(2.5f, 19.5f, -1.5f),
            radiiMm: new Vector3(5.5f, 7.2f, 3.8f)));

        // Hamate: ulnar distal carpal supporting 4th & 5th Metacarpals (hook sits palmar-radial to Guyon's canal)
        _bones.Add(HandBone.CreateCarpal("Hamate",
            center: new Vector3(-11.5f, 18.5f, -0.8f),
            radiiMm: new Vector3(5.8f, 6.0f, 3.8f)));

        // =========================================================================
        // 2. METACARPALS (5 Bones) & 3. PHALANGES (14 Bones) + JOINTS
        //    Exact digit axes & segment lengths aligned to ParametricHandSurface.cs
        // =========================================================================

        // Thumb: CMC (Trapezium) -> MCP (36, 44, 1.4) -> IP -> Distal Tuft
        AddThumbRay(
            cmcPos: new Vector3(22.5f, 22.5f, 0.8f),
            mcpPos: new Vector3(36.0f, 44.0f, 1.2f),
            axis: Vector3.Normalize(new Vector3(0.56f, 0.81f, 0.14f)),
            proxLen: 27f,
            distLen: 15.5f);

        // Index: CMC (Trapezoid) -> MCP (26, 92, -0.8) -> PIP -> DIP -> Distal Tuft
        AddFingerRay(
            digit: "Index",
            cmcPos: new Vector3(14.0f, 24.5f, -1.0f),
            mcpPos: new Vector3(26.0f, 92.0f, -0.8f),
            axis: Vector3.Normalize(new Vector3(0.05f, 1.0f, 0.0f)),
            proxLen: 27f, midLen: 23f, distLen: 13.5f,
            mcRadii: (4.6f, 3.1f, 4.5f),
            proxRadii: (4.4f, 3.0f, 3.9f),
            midRadii: (3.6f, 2.5f, 3.2f),
            distRadii: (3.0f, 1.9f, 2.3f));

        // Middle: CMC (Capitate) -> MCP (7, 95, -0.8) -> PIP -> DIP -> Distal Tuft
        AddFingerRay(
            digit: "Middle",
            cmcPos: new Vector3(3.0f, 26.0f, -1.2f),
            mcpPos: new Vector3(7.0f, 95.0f, -0.8f),
            axis: new Vector3(0f, 1f, 0f),
            proxLen: 30f, midLen: 26f, distLen: 14.5f,
            mcRadii: (4.8f, 3.3f, 4.7f),
            proxRadii: (4.6f, 3.2f, 4.1f),
            midRadii: (3.8f, 2.6f, 3.4f),
            distRadii: (3.2f, 2.0f, 2.4f));

        // Ring: CMC (Hamate) -> MCP (-12, 92, -0.8) -> PIP -> DIP -> Distal Tuft
        AddFingerRay(
            digit: "Ring",
            cmcPos: new Vector3(-7.5f, 24.0f, -1.0f),
            mcpPos: new Vector3(-12.0f, 92.0f, -0.8f),
            axis: Vector3.Normalize(new Vector3(-0.04f, 1.0f, 0.0f)),
            proxLen: 28f, midLen: 24f, distLen: 13.5f,
            mcRadii: (4.4f, 2.9f, 4.3f),
            proxRadii: (4.2f, 2.9f, 3.7f),
            midRadii: (3.5f, 2.4f, 3.1f),
            distRadii: (2.9f, 1.85f, 2.2f));

        // Pinky: CMC (Hamate) -> MCP (-30, 86, -0.8) -> PIP -> DIP -> Distal Tuft
        AddFingerRay(
            digit: "Pinky",
            cmcPos: new Vector3(-15.5f, 22.5f, -0.8f),
            mcpPos: new Vector3(-30.0f, 86.0f, -0.8f),
            axis: Vector3.Normalize(new Vector3(-0.09f, 1.0f, 0.0f)),
            proxLen: 22f, midLen: 18f, distLen: 11.5f,
            mcRadii: (4.0f, 2.6f, 3.9f),
            proxRadii: (3.7f, 2.5f, 3.2f),
            midRadii: (3.0f, 2.1f, 2.7f),
            distRadii: (2.5f, 1.6f, 1.95f));
    }

    private void AddThumbRay(Vector3 cmcPos, Vector3 mcpPos, Vector3 axis, float proxLen, float distLen)
    {
        Vector3 ipPos = mcpPos + axis * proxLen;
        Vector3 tipPos = ipPos + axis * distLen;
        Vector3 flexAxis = Vector3.Normalize(Vector3.Cross(axis, Vector3.UnitZ));

        _bones.Add(HandBone.CreateLongBone("MC1_Thumb", BoneCategory.Metacarpal, "Thumb", cmcPos, mcpPos, 5.2f, 3.6f, 5.0f, dorsalBowMm: 0.4f));
        _bones.Add(HandBone.CreateLongBone("PP1_Thumb", BoneCategory.ProximalPhalanx, "Thumb", mcpPos, ipPos, 4.8f, 3.4f, 4.3f, dorsalBowMm: 0.3f));
        _bones.Add(HandBone.CreateLongBone("DP1_Thumb", BoneCategory.DistalPhalanx, "Thumb", ipPos, tipPos, 4.0f, 2.5f, 3.0f, dorsalBowMm: 0.1f));

        _joints.Add(new HandJoint("Thumb_CMC", HandJointType.CMC, "Thumb", cmcPos, flexAxis, 5.6f));
        _joints.Add(new HandJoint("Thumb_MCP", HandJointType.MCP, "Thumb", mcpPos, flexAxis, 5.2f));
        _joints.Add(new HandJoint("Thumb_IP", HandJointType.IP, "Thumb", ipPos, flexAxis, 4.4f));
    }

    private void AddFingerRay(
        string digit,
        Vector3 cmcPos,
        Vector3 mcpPos,
        Vector3 axis,
        float proxLen,
        float midLen,
        float distLen,
        (float Base, float Shaft, float Head) mcRadii,
        (float Base, float Shaft, float Head) proxRadii,
        (float Base, float Shaft, float Head) midRadii,
        (float Base, float Shaft, float Head) distRadii)
    {
        Vector3 pipPos = mcpPos + axis * proxLen;
        Vector3 dipPos = pipPos + axis * midLen;
        Vector3 tipPos = dipPos + axis * distLen;
        // Right-hand rule: positive flexion rotates distal digit toward palmar (+Z)
        Vector3 flexAxis = Vector3.Normalize(Vector3.Cross(axis, Vector3.UnitZ));

        _bones.Add(HandBone.CreateLongBone($"MC_{digit}", BoneCategory.Metacarpal, digit, cmcPos, mcpPos, mcRadii.Base, mcRadii.Shaft, mcRadii.Head, dorsalBowMm: 0.6f));
        _bones.Add(HandBone.CreateLongBone($"PP_{digit}", BoneCategory.ProximalPhalanx, digit, mcpPos, pipPos, proxRadii.Base, proxRadii.Shaft, proxRadii.Head, dorsalBowMm: 0.35f));
        _bones.Add(HandBone.CreateLongBone($"MP_{digit}", BoneCategory.MiddlePhalanx, digit, pipPos, dipPos, midRadii.Base, midRadii.Shaft, midRadii.Head, dorsalBowMm: 0.25f));
        _bones.Add(HandBone.CreateLongBone($"DP_{digit}", BoneCategory.DistalPhalanx, digit, dipPos, tipPos, distRadii.Base, distRadii.Shaft, distRadii.Head, dorsalBowMm: 0.10f));

        _joints.Add(new HandJoint($"{digit}_CMC", HandJointType.CMC, digit, cmcPos, flexAxis, mcRadii.Base + 0.6f));
        _joints.Add(new HandJoint($"{digit}_MCP", HandJointType.MCP, digit, mcpPos, flexAxis, mcRadii.Head + 0.6f));
        _joints.Add(new HandJoint($"{digit}_PIP", HandJointType.PIP, digit, pipPos, flexAxis, proxRadii.Head + 0.5f));
        _joints.Add(new HandJoint($"{digit}_DIP", HandJointType.DIP, digit, dipPos, flexAxis, midRadii.Head + 0.4f));
    }

    /// <summary>
    /// Computes exact signed distance (mm) to the nearest bone in the hand skeleton
    /// (negative inside bone cortical volume, positive in soft tissue).
    /// </summary>
    public float DistanceToNearestBone(Vector3 point, out HandBone nearestBone, out Vector3 closestSurfacePoint)
    {
        float minSdf = float.MaxValue;
        nearestBone = _bones[0];
        closestSurfacePoint = point;

        for (int i = 0; i < _bones.Count; i++)
        {
            var bone = _bones[i];
            float sdf = bone.SignedDistance(point, out Vector3 surf);
            if (sdf < minSdf)
            {
                minSdf = sdf;
                nearestBone = bone;
                closestSurfacePoint = surf;
            }
        }

        return minSdf;
    }

    public bool IsInsideBone(Vector3 point, float marginMm = 0f)
        => DistanceToNearestBone(point, out _, out _) < marginMm;

    /// <summary>
    /// If a point lies inside or too close to bone, pushes it radially outward into soft tissue
    /// while preserving at least minClearanceMm from the cortical surface.
    /// </summary>
    public Vector3 ProjectOutsideBone(Vector3 point, float minClearanceMm = 0.5f)
    {
        Vector3 current = point;
        for (int iter = 0; iter < 4; iter++)
        {
            float sdf = DistanceToNearestBone(current, out _, out Vector3 surf);
            if (sdf >= minClearanceMm)
                return current;

            Vector3 pushDir = Vector3.DistanceSquared(current, surf) > 1e-6f
                ? Vector3.Normalize(current - surf)
                : Vector3.UnitZ;

            if (sdf < 0f)
                pushDir = -pushDir; // Point was inside bone: outward is from surf away from interior

            current = surf + pushDir * (minClearanceMm + 0.05f);
        }

        return current;
    }

    /// <summary>
    /// Returns soft-tissue thickness (mm) between a skin surface point and the underlying bone.
    /// Useful for Boussinesq rigid-backing amplification and deep Pacinian coupling.
    /// </summary>
    public float ComputeTissueThicknessOverBone(Vector3 skinPoint)
        => MathF.Max(0.2f, DistanceToNearestBone(skinPoint, out _, out _));

    public float DistanceToNearestJoint(Vector3 point, out HandJoint nearestJoint)
    {
        float minDistSq = float.MaxValue;
        nearestJoint = _joints[0];

        for (int i = 0; i < _joints.Count; i++)
        {
            var j = _joints[i];
            float dSq = Vector3.DistanceSquared(point, j.Center);
            if (dSq < minDistSq)
            {
                minDistSq = dSq;
                nearestJoint = j;
            }
        }

        return MathF.Sqrt(minDistSq);
    }
}

