using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

public enum MuscleGroup
{
    // Hand intrinsic groups
    Thenar,
    AdductorPollicis,
    Hypothenar,
    DorsalInterosseous,
    PalmarInterosseous,
    Lumbrical,

    // Body-wide extensible groups (Forearm, Foot, Lower Leg)
    ExtrinsicForearmFlexor,
    ExtrinsicForearmExtensor,
    IntrinsicFootPlantar,
    IntrinsicFootDorsal,
    LowerLegTricepsSurae,
    LowerLegDorsiflexor
}

public enum TendonOriginType
{
    ExtrinsicFlexor,   // Muscle belly in forearm (FPL, FDS, FDP); tendon traverses Carpal Tunnel
    ExtrinsicExtensor, // Muscle belly in forearm (EPL, EPB, EDC); tendon traverses Extensor Retinaculum
    Intrinsic          // Short intrinsic insertion tendon
}

public enum LigamentCategory
{
    Retinaculum,
    DeepTransverseMetacarpal,
    AnnularPulley
}

public enum AnatomicalTissueType
{
    SubcutaneousSoftTissue,
    Bone,
    Muscle,
    Tendon,
    Ligament
}

public readonly record struct MuscleBiophysicalParams(
    float PcsaMm2,
    float OptimalFiberLengthMm,
    float PennationAngleRad,
    float MaxIsometricForceN,
    float SpindleDensityPerGram,
    float PassiveStiffnessKPa)
{
    public static MuscleBiophysicalParams ForGroup(MuscleGroup group) => group switch
    {
        MuscleGroup.Thenar => new(PcsaMm2: 185f, OptimalFiberLengthMm: 34f, PennationAngleRad: 0.14f, MaxIsometricForceN: 55f, SpindleDensityPerGram: 16f, PassiveStiffnessKPa: 18f),
        MuscleGroup.AdductorPollicis => new(PcsaMm2: 210f, OptimalFiberLengthMm: 36f, PennationAngleRad: 0.18f, MaxIsometricForceN: 63f, SpindleDensityPerGram: 14f, PassiveStiffnessKPa: 20f),
        MuscleGroup.Hypothenar => new(PcsaMm2: 120f, OptimalFiberLengthMm: 32f, PennationAngleRad: 0.12f, MaxIsometricForceN: 36f, SpindleDensityPerGram: 15f, PassiveStiffnessKPa: 17f),
        MuscleGroup.DorsalInterosseous => new(PcsaMm2: 135f, OptimalFiberLengthMm: 24f, PennationAngleRad: 0.22f, MaxIsometricForceN: 40f, SpindleDensityPerGram: 20f, PassiveStiffnessKPa: 22f),
        MuscleGroup.PalmarInterosseous => new(PcsaMm2: 85f, OptimalFiberLengthMm: 22f, PennationAngleRad: 0.17f, MaxIsometricForceN: 25f, SpindleDensityPerGram: 19f, PassiveStiffnessKPa: 20f),
        MuscleGroup.Lumbrical => new(PcsaMm2: 24f, OptimalFiberLengthMm: 42f, PennationAngleRad: 0.04f, MaxIsometricForceN: 7.5f, SpindleDensityPerGram: 28f, PassiveStiffnessKPa: 12f),
        MuscleGroup.ExtrinsicForearmFlexor => new(PcsaMm2: 420f, OptimalFiberLengthMm: 62f, PennationAngleRad: 0.16f, MaxIsometricForceN: 130f, SpindleDensityPerGram: 9f, PassiveStiffnessKPa: 22f),
        MuscleGroup.ExtrinsicForearmExtensor => new(PcsaMm2: 240f, OptimalFiberLengthMm: 58f, PennationAngleRad: 0.12f, MaxIsometricForceN: 75f, SpindleDensityPerGram: 10f, PassiveStiffnessKPa: 20f),
        MuscleGroup.IntrinsicFootPlantar => new(PcsaMm2: 260f, OptimalFiberLengthMm: 38f, PennationAngleRad: 0.19f, MaxIsometricForceN: 82f, SpindleDensityPerGram: 15f, PassiveStiffnessKPa: 25f),
        MuscleGroup.IntrinsicFootDorsal => new(PcsaMm2: 95f, OptimalFiberLengthMm: 34f, PennationAngleRad: 0.14f, MaxIsometricForceN: 29f, SpindleDensityPerGram: 14f, PassiveStiffnessKPa: 18f),
        MuscleGroup.LowerLegTricepsSurae => new(PcsaMm2: 4500f, OptimalFiberLengthMm: 55f, PennationAngleRad: 0.35f, MaxIsometricForceN: 1600f, SpindleDensityPerGram: 6f, PassiveStiffnessKPa: 32f),
        MuscleGroup.LowerLegDorsiflexor => new(PcsaMm2: 1100f, OptimalFiberLengthMm: 68f, PennationAngleRad: 0.18f, MaxIsometricForceN: 350f, SpindleDensityPerGram: 8f, PassiveStiffnessKPa: 24f),
        _ => new(PcsaMm2: 100f, OptimalFiberLengthMm: 30f, PennationAngleRad: 0.15f, MaxIsometricForceN: 30f, SpindleDensityPerGram: 12f, PassiveStiffnessKPa: 18f)
    };
}

public readonly record struct TendonBiophysicalParams(
    float CrossSectionRadiusMm,
    float YoungsModulusMPa,
    float FailureStressMPa,
    int GtoCount,
    bool HasSynovialSheath)
{
    public static TendonBiophysicalParams ForType(TendonOriginType type, float radiusMm) => type switch
    {
        TendonOriginType.ExtrinsicFlexor => new(radiusMm, YoungsModulusMPa: 1250f, FailureStressMPa: 95f, GtoCount: 14, HasSynovialSheath: true),
        TendonOriginType.ExtrinsicExtensor => new(radiusMm, YoungsModulusMPa: 1100f, FailureStressMPa: 85f, GtoCount: 11, HasSynovialSheath: true),
        _ => new(radiusMm, YoungsModulusMPa: 950f, FailureStressMPa: 75f, GtoCount: 6, HasSynovialSheath: false)
    };
}

public sealed class HandMuscle : IMuscleUnit
{
    public string Name { get; }
    public MuscleGroup Group { get; }
    public MuscleBiophysicalParams Params { get; }
    public Vector3 Origin { get; }
    public Vector3 Insertion { get; }
    public Vector3 BellyCenter { get; }
    public Vector3 BellyRadiiMm { get; } // X, Z transverse; Y along muscle line of action
    public Vector3 EffectiveBellyRadiiMm { get; private set; }
    public Quaternion Orientation { get; }
    public float Activation { get; set; }
    public float StretchRatio { get; set; } = 1.0f;
    public float StretchVelocityPerMs { get; set; }
    public float CurrentForceNewtons { get; private set; }

    public HandMuscle(
        string name,
        MuscleGroup group,
        Vector3 origin,
        Vector3 insertion,
        Vector3 bellyCenter,
        float transverseRadiusXMm,
        float transverseRadiusZMm,
        MuscleBiophysicalParams? customParams = null)
    {
        Name = name;
        Group = group;
        Params = customParams ?? MuscleBiophysicalParams.ForGroup(group);
        Origin = origin;
        Insertion = insertion;
        BellyCenter = bellyCenter;

        Vector3 dir = insertion - origin;
        float halfLen = MathF.Max(4.0f, dir.Length() * 0.42f);
        BellyRadiiMm = new Vector3(transverseRadiusXMm, halfLen, transverseRadiusZMm);
        EffectiveBellyRadiiMm = BellyRadiiMm;

        Vector3 yAxis = dir.LengthSquared() > 1e-6f ? Vector3.Normalize(dir) : Vector3.UnitY;
        Vector3 refUp = MathF.Abs(yAxis.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitX;
        Vector3 xAxis = Vector3.Normalize(Vector3.Cross(yAxis, refUp));
        Vector3 zAxis = Vector3.Normalize(Vector3.Cross(xAxis, yAxis));

        var rotMatrix = new Matrix4x4(
            xAxis.X, xAxis.Y, xAxis.Z, 0f,
            yAxis.X, yAxis.Y, yAxis.Z, 0f,
            zAxis.X, zAxis.Y, zAxis.Z, 0f,
            0f, 0f, 0f, 1f);
        Orientation = Quaternion.CreateFromRotationMatrix(rotMatrix);
    }

    /// <summary>
    /// Updates Hill-type active/passive muscle force and constant-volume radial belly bulge.
    /// </summary>
    public void UpdateHillMechanics(float dtMs, float stretchRatio, float stretchVelocityPerMs)
    {
        StretchRatio = Math.Clamp(stretchRatio, 0.55f, 1.55f);
        StretchVelocityPerMs = stretchVelocityPerMs;

        // Constant-volume incompressibility: shortening (L < L0) bulges transverse belly radii
        float radialScale = 1.0f / MathF.Sqrt(StretchRatio);
        EffectiveBellyRadiiMm = new Vector3(
            BellyRadiiMm.X * radialScale,
            BellyRadiiMm.Y * StretchRatio,
            BellyRadiiMm.Z * radialScale);

        // Active force-length (Gaussian plateau around L/L0 = 1.0)
        float dl = (StretchRatio - 1.0f) / 0.45f;
        float fLength = MathF.Exp(-dl * dl);

        // Hill force-velocity curve (v_max ~ 0.010 L0/ms = 10 L0/s)
        const float vMax = 0.010f;
        float vNorm = Math.Clamp(stretchVelocityPerMs / vMax, -1.0f, 1.0f);
        float fVelocity = vNorm < 0f
            ? (1f + vNorm) / MathF.Max(0.2f, 1f - 3.0f * vNorm) // Concentric shortening drop
            : 1.0f + 0.4f * (1f - MathF.Exp(-3.5f * vNorm));    // Eccentric lengthening enhancement

        // Passive parallel elastic tension when stretched past optimal fiber length
        float passiveForce = StretchRatio > 1.0f
            ? (Params.PassiveStiffnessKPa * 0.001f) * Params.PcsaMm2 * (MathF.Exp(3.8f * (StretchRatio - 1.0f)) - 1f)
            : 0f;

        float cosPenn = MathF.Cos(Params.PennationAngleRad);
        float activeForce = Math.Clamp(Activation, 0f, 1f) * Params.MaxIsometricForceN * fLength * fVelocity;
        CurrentForceNewtons = MathF.Max(0f, (activeForce + passiveForce) * cosPenn);
    }

    public float SignedDistance(Vector3 p)
    {
        Vector3 r = EffectiveBellyRadiiMm;
        Vector3 local = Vector3.Transform(p - BellyCenter, Quaternion.Conjugate(Orientation));
        Vector3 invR = new(1f / r.X, 1f / r.Y, 1f / r.Z);
        Vector3 q = local * invR;
        float qLen = q.Length();
        if (qLen < 1e-5f)
            return -MathF.Min(r.X, MathF.Min(r.Y, r.Z));

        float gradLen = MathF.Max(1e-5f, (local * (invR * invR)).Length());
        return (qLen - 1f) * qLen / gradLen;
    }
}

public sealed class HandTendon : ITendonUnit
{
    public string Name { get; }
    public string DigitGroup { get; }
    public string RegionGroup => DigitGroup;
    public TendonOriginType OriginType { get; }
    public TendonBiophysicalParams Params { get; }
    public Vector3[] Path { get; }
    public Vector3 GtoSitePosition { get; }
    public IReadOnlyList<(string JointName, float MomentArmMm)> MomentArms { get; }
    public float ExcursionMm { get; private set; }
    public float SlidingSpeedMmPerMs { get; private set; }
    public float TensionNewtons { get; set; }

    private float _restLengthMm;

    public HandTendon(
        string name,
        string digitGroup,
        TendonOriginType originType,
        Vector3[] path,
        Vector3 gtoSitePosition,
        float radiusMm,
        IReadOnlyList<(string JointName, float MomentArmMm)>? momentArms = null,
        TendonBiophysicalParams? customParams = null)
    {
        Name = name;
        DigitGroup = digitGroup;
        OriginType = originType;
        Path = path;
        GtoSitePosition = gtoSitePosition;
        MomentArms = momentArms ?? Array.Empty<(string, float)>();
        Params = customParams ?? TendonBiophysicalParams.ForType(originType, radiusMm);

        float len = 0f;
        for (int i = 0; i < path.Length - 1; i++)
            len += Vector3.Distance(path[i], path[i + 1]);
        _restLengthMm = MathF.Max(15.0f, len);
    }

    /// <summary>
    /// Updates tendon excursion, sliding velocity, and nonlinear J-curve collagen tension.
    /// </summary>
    public void UpdateTendonMechanics(float dtMs, float excursionMm, float activeDriveNewtons)
    {
        float prevExc = ExcursionMm;
        ExcursionMm = excursionMm;
        SlidingSpeedMmPerMs = dtMs > 1e-5f ? MathF.Abs(excursionMm - prevExc) / dtMs : 0f;

        // Passive stretch occurs when joint motion pulls the tendon longer than slack length (excursion < 0 for flexors)
        float passiveStretchMm = MathF.Max(0f, -excursionMm);
        float strain = passiveStretchMm / _restLengthMm;
        float areaMm2 = MathF.PI * Params.CrossSectionRadiusMm * Params.CrossSectionRadiusMm;

        // Nonlinear collagen J-curve: compliant toe region (<2% strain) -> stiff linear modulus
        float stressMPa = strain <= 0.02f
            ? Params.YoungsModulusMPa * 0.25f * (strain * strain) / 0.02f
            : Params.YoungsModulusMPa * (0.005f + (strain - 0.02f));

        float passiveTensionN = stressMPa * areaMm2; // 1 MPa * 1 mm^2 = 1 N
        TensionNewtons = MathF.Max(0f, activeDriveNewtons + passiveTensionN);
    }

    public float SignedDistance(Vector3 p)
    {
        float minDist = float.MaxValue;
        for (int i = 0; i < Path.Length - 1; i++)
        {
            Vector3 a = Path[i];
            Vector3 b = Path[i + 1];
            Vector3 ab = b - a;
            float lenSq = ab.LengthSquared();
            float t = lenSq > 1e-6f ? Math.Clamp(Vector3.Dot(p - a, ab) / lenSq, 0f, 1f) : 0f;
            float d = Vector3.Distance(p, a + ab * t);
            if (d < minDist) minDist = d;
        }
        return minDist - Params.CrossSectionRadiusMm;
    }
}

public sealed class HandLigament : ILigamentUnit
{
    public string Name { get; }
    public LigamentCategory Category { get; }
    public Vector3 Start { get; }
    public Vector3 End { get; }
    public float ThicknessRadiusMm { get; }
    public float StiffnessMPa { get; }
    public float PassiveTensionNewtons { get; private set; }

    public HandLigament(
        string name,
        LigamentCategory category,
        Vector3 start,
        Vector3 end,
        float thicknessRadiusMm,
        float stiffnessMPa = 450f)
    {
        Name = name;
        Category = category;
        Start = start;
        End = end;
        ThicknessRadiusMm = thicknessRadiusMm;
        StiffnessMPa = stiffnessMPa;
    }

    public void UpdateStrain(float limitProximity01)
    {
        float x = Math.Clamp(limitProximity01, 0f, 1f);
        // Exponential passive restraint near end of physiological ROM
        float areaMm2 = MathF.PI * ThicknessRadiusMm * ThicknessRadiusMm;
        PassiveTensionNewtons = x > 0f ? (StiffnessMPa * 0.015f) * areaMm2 * (MathF.Exp(3.2f * x) - 1f) : 0f;
    }

    public float SignedDistance(Vector3 p)
    {
        Vector3 ab = End - Start;
        float lenSq = ab.LengthSquared();
        float t = lenSq > 1e-6f ? Math.Clamp(Vector3.Dot(p - Start, ab) / lenSq, 0f, 1f) : 0f;
        return Vector3.Distance(p, Start + ab * t) - ThicknessRadiusMm;
    }
}

public readonly record struct MusculoskeletalSample(
    AnatomicalTissueType DominantTissue,
    float NearestBoneDistanceMm,
    HandBone NearestBone,
    float NearestMuscleDistanceMm,
    IMuscleUnit NearestMuscle,
    float NearestTendonDistanceMm,
    ITendonUnit NearestTendon,
    float NearestLigamentDistanceMm,
    ILigamentUnit NearestLigament
);

/// <summary>
/// Anatomical 3D musculature, extrinsic/intrinsic tendons, synovial pulleys, and wrist/palm
/// ligaments of the human right hand, built directly around HandSkeleton joints and bones.
/// Implements IMusculatureRegion for body-wide extensibility.
/// </summary>
public sealed class HandMusculature : IMusculatureRegion
{
    public string RegionName => "RightHand";
    public IReadOnlyList<HandMuscle> Muscles => _muscles;
    public IReadOnlyList<HandTendon> Tendons => _tendons;
    public IReadOnlyList<HandLigament> Ligaments => _ligaments;

    IReadOnlyList<IMuscleUnit> IMusculatureRegion.Muscles => _muscles;
    IReadOnlyList<ITendonUnit> IMusculatureRegion.Tendons => _tendons;
    IReadOnlyList<ILigamentUnit> IMusculatureRegion.Ligaments => _ligaments;

    private readonly List<HandMuscle> _muscles = new(18);
    private readonly List<HandTendon> _tendons = new(15);
    private readonly List<HandLigament> _ligaments = new(17);

    public HandMusculature(HandSkeleton skeleton)
    {
        BuildLigamentsAndPulleys(skeleton);
        BuildTendons(skeleton);
        BuildIntrinsicMuscles(skeleton);
    }

    private void BuildLigamentsAndPulleys(HandSkeleton skeleton)
    {
        // 1. Transverse Carpal Ligament (Flexor Retinaculum): palmar roof of Carpal Tunnel (above Median Z=+5.5 & flexors Z=+3..+4.2)
        _ligaments.Add(new HandLigament(
            "TransverseCarpalLigament", LigamentCategory.Retinaculum,
            start: new Vector3(19.5f, 13.0f, 6.8f),
            end: new Vector3(-16.5f, 12.0f, 6.8f),
            thicknessRadiusMm: 1.3f, stiffnessMPa: 520f));

        // 2. Dorsal Extensor Retinaculum: holds dorsal extensor tendons over carpals
        _ligaments.Add(new HandLigament(
            "ExtensorRetinaculum", LigamentCategory.Retinaculum,
            start: new Vector3(23.0f, 8.0f, -7.8f),
            end: new Vector3(-23.0f, 8.0f, -7.8f),
            thicknessRadiusMm: 1.1f, stiffnessMPa: 480f));

        // 3. Deep Transverse Metacarpal Ligaments (spanning MCP palmar plates between digits 2-5)
        Vector3 mcp2 = GetJointPos(skeleton, "Index_MCP");
        Vector3 mcp3 = GetJointPos(skeleton, "Middle_MCP");
        Vector3 mcp4 = GetJointPos(skeleton, "Ring_MCP");
        Vector3 mcp5 = GetJointPos(skeleton, "Pinky_MCP");
        Vector3 palmarOffset = new(0f, -2.0f, 3.8f);

        _ligaments.Add(new HandLigament("DTML_Index_Middle", LigamentCategory.DeepTransverseMetacarpal, mcp2 + palmarOffset, mcp3 + palmarOffset, 1.0f));
        _ligaments.Add(new HandLigament("DTML_Middle_Ring", LigamentCategory.DeepTransverseMetacarpal, mcp3 + palmarOffset, mcp4 + palmarOffset, 1.0f));
        _ligaments.Add(new HandLigament("DTML_Ring_Pinky", LigamentCategory.DeepTransverseMetacarpal, mcp4 + palmarOffset, mcp5 + palmarOffset, 1.0f));

        // 4. Palmar Flexor Annular Pulleys (A1 at MCP, A2 on proximal phalanx, A4 on middle phalanx)
        AddDigitPulleys(skeleton, "Thumb", hasA4: false);
        AddDigitPulleys(skeleton, "Index", hasA4: true);
        AddDigitPulleys(skeleton, "Middle", hasA4: true);
        AddDigitPulleys(skeleton, "Ring", hasA4: true);
        AddDigitPulleys(skeleton, "Pinky", hasA4: true);
    }

    private void AddDigitPulleys(HandSkeleton skeleton, string digit, bool hasA4)
    {
        Vector3 mcp = GetJointPos(skeleton, $"{digit}_MCP");
        Vector3 pip = GetJointPos(skeleton, digit == "Thumb" ? "Thumb_IP" : $"{digit}_PIP");
        Vector3 axis = Vector3.Normalize(pip - mcp);
        Vector3 palmarDir = Vector3.Normalize(Vector3.UnitZ - axis * Vector3.Dot(Vector3.UnitZ, axis));
        Vector3 lat = Vector3.Normalize(Vector3.Cross(axis, palmarDir));

        Vector3 a1Center = mcp + palmarDir * 4.4f;
        _ligaments.Add(new HandLigament($"{digit}_Pulley_A1", LigamentCategory.AnnularPulley, a1Center - lat * 2.4f, a1Center + lat * 2.4f, 0.75f, 650f));

        Vector3 a2Center = Vector3.Lerp(mcp, pip, 0.42f) + palmarDir * 3.8f;
        _ligaments.Add(new HandLigament($"{digit}_Pulley_A2", LigamentCategory.AnnularPulley, a2Center - lat * 2.2f, a2Center + lat * 2.2f, 0.85f, 700f));

        if (hasA4)
        {
            Vector3 dip = GetJointPos(skeleton, $"{digit}_DIP");
            Vector3 a4Center = Vector3.Lerp(pip, dip, 0.50f) + palmarDir * 3.1f;
            _ligaments.Add(new HandLigament($"{digit}_Pulley_A4", LigamentCategory.AnnularPulley, a4Center - lat * 1.8f, a4Center + lat * 1.8f, 0.70f, 680f));
        }
    }

    private void BuildTendons(HandSkeleton skeleton)
    {
        // Palmar Extrinsic Flexors: pass through Carpal Tunnel (X in [-6, +10], Y=0..24, Z=+2.8..+4.2, beneath TCL & Median nerve)
        AddThumbFlexorAndExtensors(skeleton);

        string[] fingers = { "Index", "Middle", "Ring", "Pinky" };
        float[] ctX = { 6.5f, 2.0f, -2.5f, -6.5f };
        float[] dorsalWristX = { 12.0f, 3.0f, -5.5f, -13.5f };

        for (int i = 0; i < fingers.Length; i++)
        {
            string digit = fingers[i];
            Vector3 mcp = GetJointPos(skeleton, $"{digit}_MCP");
            Vector3 pip = GetJointPos(skeleton, $"{digit}_PIP");
            Vector3 dip = GetJointPos(skeleton, $"{digit}_DIP");
            Vector3 tipBone = GetBoneDistalEnd(skeleton, $"DP_{digit}");

            Vector3 axis = Vector3.Normalize(pip - mcp);
            Vector3 palmarDir = Vector3.Normalize(Vector3.UnitZ - axis * Vector3.Dot(Vector3.UnitZ, axis));
            Vector3 dorsalDir = -palmarDir;

            // FDS (superficial flexor -> middle phalanx shaft, Z ~ +4.0 in carpal tunnel)
            var fdsPath = RouteSafePath(skeleton, new[]
            {
                new Vector3(ctX[i], 0f, 4.0f),
                new Vector3(ctX[i], 20f, 4.2f),
                Vector3.Lerp(new Vector3(ctX[i], 20f, 4.2f), mcp + palmarDir * 4.5f, 0.5f) + new Vector3(0f, 0f, 1.2f),
                mcp + palmarDir * 4.3f,
                Vector3.Lerp(mcp, pip, 0.55f) + palmarDir * 3.6f,
                Vector3.Lerp(pip, dip, 0.45f) + palmarDir * 3.0f
            });
            _tendons.Add(new HandTendon($"FDS_{digit}", digit, TendonOriginType.ExtrinsicFlexor, fdsPath, fdsPath[0], radiusMm: 1.35f,
                momentArms: new[] { ($"{digit}_MCP", 9.5f), ($"{digit}_PIP", 6.8f) }));

            // FDP (deep flexor -> distal phalanx palmar base, Z ~ +2.8 in carpal tunnel)
            var fdpPath = RouteSafePath(skeleton, new[]
            {
                new Vector3(ctX[i], 0f, 2.8f),
                new Vector3(ctX[i], 20f, 3.0f),
                Vector3.Lerp(new Vector3(ctX[i], 20f, 3.0f), mcp + palmarDir * 4.0f, 0.5f) + new Vector3(0f, 0f, 0.9f),
                mcp + palmarDir * 3.9f,
                pip + palmarDir * 3.4f,
                dip + palmarDir * 2.8f,
                Vector3.Lerp(dip, tipBone, 0.35f) + palmarDir * 2.3f
            });
            _tendons.Add(new HandTendon($"FDP_{digit}", digit, TendonOriginType.ExtrinsicFlexor, fdpPath, fdpPath[0], radiusMm: 1.45f,
                momentArms: new[] { ($"{digit}_MCP", 9.0f), ($"{digit}_PIP", 7.2f), ($"{digit}_DIP", 4.6f) }));

            // EDC (dorsal extensor -> dorsal MCP hood -> middle & distal phalanx dorsal bases)
            var edcPath = RouteSafePath(skeleton, new[]
            {
                new Vector3(dorsalWristX[i], 0f, -6.4f),
                new Vector3(dorsalWristX[i], 18f, -6.6f),
                Vector3.Lerp(new Vector3(dorsalWristX[i], 18f, -6.6f), mcp + dorsalDir * 4.8f, 0.5f) - new Vector3(0f, 0f, 0.4f),
                mcp + dorsalDir * 4.7f,
                pip + dorsalDir * 4.0f,
                dip + dorsalDir * 3.2f,
                Vector3.Lerp(dip, tipBone, 0.30f) + dorsalDir * 2.5f
            });
            _tendons.Add(new HandTendon($"EDC_{digit}", digit, TendonOriginType.ExtrinsicExtensor, edcPath, edcPath[0], radiusMm: 1.25f,
                momentArms: new[] { ($"{digit}_MCP", -7.5f), ($"{digit}_PIP", -4.8f), ($"{digit}_DIP", -3.2f) }));
        }
    }

    private void AddThumbFlexorAndExtensors(HandSkeleton skeleton)
    {
        Vector3 mcp = GetJointPos(skeleton, "Thumb_MCP");
        Vector3 ip = GetJointPos(skeleton, "Thumb_IP");
        Vector3 tip = GetBoneDistalEnd(skeleton, "DP1_Thumb");
        Vector3 axis = Vector3.Normalize(ip - mcp);
        Vector3 palmarDir = Vector3.Normalize(Vector3.UnitZ - axis * Vector3.Dot(Vector3.UnitZ, axis));
        Vector3 dorsalDir = -palmarDir;

        // FPL: passes radially inside Carpal Tunnel (X=+9.5, Z=+3.2) then wraps into Thumb palmar groove
        var fplPath = RouteSafePath(skeleton, new[]
        {
            new Vector3(9.5f, 0f, 3.2f),
            new Vector3(13.0f, 18f, 4.0f),
            new Vector3(24.0f, 32f, 5.2f),
            mcp + palmarDir * 5.0f,
            ip + palmarDir * 4.2f,
            Vector3.Lerp(ip, tip, 0.40f) + palmarDir * 3.2f
        });
        _tendons.Add(new HandTendon("FPL_Thumb", "Thumb", TendonOriginType.ExtrinsicFlexor, fplPath, fplPath[0], radiusMm: 1.45f,
            momentArms: new[] { ("Thumb_CMC", 10.5f), ("Thumb_MCP", 8.2f), ("Thumb_IP", 5.5f) }));

        // EPL: dorsal wrist over Lister's tubercle -> dorsal thumb MCP -> distal phalanx dorsal base
        var eplPath = RouteSafePath(skeleton, new[]
        {
            new Vector3(16.0f, 0f, -6.5f),
            new Vector3(22.0f, 18f, -6.0f),
            new Vector3(29.0f, 34f, -4.5f),
            mcp + dorsalDir * 5.0f,
            ip + dorsalDir * 4.2f,
            Vector3.Lerp(ip, tip, 0.35f) + dorsalDir * 3.1f
        });
        _tendons.Add(new HandTendon("EPL_Thumb", "Thumb", TendonOriginType.ExtrinsicExtensor, eplPath, eplPath[0], radiusMm: 1.20f,
            momentArms: new[] { ("Thumb_CMC", -8.0f), ("Thumb_MCP", -6.5f), ("Thumb_IP", -4.4f) }));

        // EPB: dorsal-radial snuffbox border -> thumb proximal phalanx base
        var epbPath = RouteSafePath(skeleton, new[]
        {
            new Vector3(21.0f, 0f, -5.8f),
            new Vector3(27.0f, 20f, -4.5f),
            mcp + dorsalDir * 5.2f,
            Vector3.Lerp(mcp, ip, 0.22f) + dorsalDir * 4.6f
        });
        _tendons.Add(new HandTendon("EPB_Thumb", "Thumb", TendonOriginType.ExtrinsicExtensor, epbPath, epbPath[0], radiusMm: 0.95f,
            momentArms: new[] { ("Thumb_CMC", -7.5f), ("Thumb_MCP", -6.0f) }));
    }

    private void BuildIntrinsicMuscles(HandSkeleton skeleton)
    {
        Vector3 thumbMcp = GetJointPos(skeleton, "Thumb_MCP");
        Vector3 indexCmc = GetJointPos(skeleton, "Index_CMC");
        Vector3 indexMcp = GetJointPos(skeleton, "Index_MCP");
        Vector3 midCmc = GetJointPos(skeleton, "Middle_CMC");
        Vector3 midMcp = GetJointPos(skeleton, "Middle_MCP");
        Vector3 ringCmc = GetJointPos(skeleton, "Ring_CMC");
        Vector3 ringMcp = GetJointPos(skeleton, "Ring_MCP");
        Vector3 pinkyCmc = GetJointPos(skeleton, "Pinky_CMC");
        Vector3 pinkyMcp = GetJointPos(skeleton, "Pinky_MCP");

        // 1. Thenar Eminence (3 intrinsic thumb muscles)
        _muscles.Add(new HandMuscle("AbductorPollicisBrevis", MuscleGroup.Thenar,
            origin: new Vector3(20.0f, 16.0f, 7.2f), insertion: thumbMcp + new Vector3(3.5f, 1.0f, 4.5f),
            bellyCenter: new Vector3(29.5f, 30.0f, 7.6f), transverseRadiusXMm: 6.2f, transverseRadiusZMm: 3.4f));

        _muscles.Add(new HandMuscle("FlexorPollicisBrevis", MuscleGroup.Thenar,
            origin: new Vector3(15.0f, 19.0f, 6.5f), insertion: thumbMcp + new Vector3(0.5f, 0f, 5.2f),
            bellyCenter: new Vector3(24.5f, 32.0f, 6.8f), transverseRadiusXMm: 5.2f, transverseRadiusZMm: 3.0f));

        _muscles.Add(new HandMuscle("OpponensPollicis", MuscleGroup.Thenar,
            origin: new Vector3(19.0f, 18.0f, 4.5f), insertion: new Vector3(32.0f, 39.0f, 4.2f),
            bellyCenter: new Vector3(26.5f, 29.0f, 4.4f), transverseRadiusXMm: 5.5f, transverseRadiusZMm: 2.8f));

        // 2. Adductor Pollicis (1st web space, between 3rd Metacarpal & Thumb MCP)
        _muscles.Add(new HandMuscle("AdductorPollicis", MuscleGroup.AdductorPollicis,
            origin: new Vector3(4.5f, 48.0f, 3.2f), insertion: thumbMcp + new Vector3(-3.5f, -1.0f, 3.0f),
            bellyCenter: new Vector3(19.0f, 46.0f, 3.6f), transverseRadiusXMm: 5.8f, transverseRadiusZMm: 3.4f));

        // 3. Hypothenar Eminence (3 intrinsic pinky muscles)
        _muscles.Add(new HandMuscle("AbductorDigitiMinimi", MuscleGroup.Hypothenar,
            origin: new Vector3(-25.0f, 8.0f, 4.8f), insertion: pinkyMcp + new Vector3(-4.5f, 2.0f, 2.5f),
            bellyCenter: new Vector3(-28.0f, 46.0f, 5.4f), transverseRadiusXMm: 4.8f, transverseRadiusZMm: 3.4f));

        _muscles.Add(new HandMuscle("FlexorDigitiMinimiBrevis", MuscleGroup.Hypothenar,
            origin: new Vector3(-16.0f, 18.0f, 6.2f), insertion: pinkyMcp + new Vector3(-2.5f, 1.0f, 3.8f),
            bellyCenter: new Vector3(-22.5f, 49.0f, 6.0f), transverseRadiusXMm: 4.0f, transverseRadiusZMm: 2.8f));

        _muscles.Add(new HandMuscle("OpponensDigitiMinimi", MuscleGroup.Hypothenar,
            origin: new Vector3(-15.5f, 19.0f, 4.2f), insertion: new Vector3(-26.5f, 68.0f, 3.5f),
            bellyCenter: new Vector3(-21.5f, 45.0f, 3.8f), transverseRadiusXMm: 4.2f, transverseRadiusZMm: 2.5f));

        // 4. Dorsal Interossei (4 bipennate bellies filling inter-metacarpal spaces)
        _muscles.Add(new HandMuscle("DorsalInterosseous_1", MuscleGroup.DorsalInterosseous,
            origin: new Vector3(26.0f, 38.0f, -1.5f), insertion: indexMcp + new Vector3(4.0f, 2.0f, -1.2f),
            bellyCenter: new Vector3(26.5f, 62.0f, -2.2f), transverseRadiusXMm: 5.0f, transverseRadiusZMm: 3.5f));

        _muscles.Add(new HandMuscle("DorsalInterosseous_2", MuscleGroup.DorsalInterosseous,
            origin: Vector3.Lerp(indexCmc, midCmc, 0.5f) + new Vector3(0f, 8f, -1.2f),
            insertion: midMcp + new Vector3(3.2f, 0f, -1.0f),
            bellyCenter: Vector3.Lerp(Vector3.Lerp(indexCmc, midCmc, 0.5f), Vector3.Lerp(indexMcp, midMcp, 0.55f), 0.55f) + new Vector3(0f, 0f, -1.8f),
            transverseRadiusXMm: 3.4f, transverseRadiusZMm: 2.8f));

        _muscles.Add(new HandMuscle("DorsalInterosseous_3", MuscleGroup.DorsalInterosseous,
            origin: Vector3.Lerp(midCmc, ringCmc, 0.5f) + new Vector3(0f, 8f, -1.2f),
            insertion: midMcp + new Vector3(-3.2f, 0f, -1.0f),
            bellyCenter: Vector3.Lerp(Vector3.Lerp(midCmc, ringCmc, 0.5f), Vector3.Lerp(midMcp, ringMcp, 0.45f), 0.55f) + new Vector3(0f, 0f, -1.8f),
            transverseRadiusXMm: 3.4f, transverseRadiusZMm: 2.8f));

        _muscles.Add(new HandMuscle("DorsalInterosseous_4", MuscleGroup.DorsalInterosseous,
            origin: Vector3.Lerp(ringCmc, pinkyCmc, 0.5f) + new Vector3(0f, 8f, -1.2f),
            insertion: ringMcp + new Vector3(-3.2f, 0f, -1.0f),
            bellyCenter: Vector3.Lerp(Vector3.Lerp(ringCmc, pinkyCmc, 0.5f), Vector3.Lerp(ringMcp, pinkyMcp, 0.45f), 0.55f) + new Vector3(0f, 0f, -1.8f),
            transverseRadiusXMm: 3.2f, transverseRadiusZMm: 2.6f));

        // 5. Palmar Interossei (3 unipennate bellies on palmar aspect of spaces 2-4)
        _muscles.Add(new HandMuscle("PalmarInterosseous_1", MuscleGroup.PalmarInterosseous,
            origin: indexCmc + new Vector3(-2.0f, 12f, 1.5f), insertion: indexMcp + new Vector3(-3.5f, 0f, 1.5f),
            bellyCenter: Vector3.Lerp(indexCmc, indexMcp, 0.55f) + new Vector3(-3.2f, 0f, 1.6f),
            transverseRadiusXMm: 2.5f, transverseRadiusZMm: 2.0f));

        _muscles.Add(new HandMuscle("PalmarInterosseous_2", MuscleGroup.PalmarInterosseous,
            origin: ringCmc + new Vector3(2.0f, 12f, 1.5f), insertion: ringMcp + new Vector3(3.5f, 0f, 1.5f),
            bellyCenter: Vector3.Lerp(ringCmc, ringMcp, 0.55f) + new Vector3(3.2f, 0f, 1.6f),
            transverseRadiusXMm: 2.5f, transverseRadiusZMm: 2.0f));

        _muscles.Add(new HandMuscle("PalmarInterosseous_3", MuscleGroup.PalmarInterosseous,
            origin: pinkyCmc + new Vector3(2.0f, 12f, 1.5f), insertion: pinkyMcp + new Vector3(3.2f, 0f, 1.5f),
            bellyCenter: Vector3.Lerp(pinkyCmc, pinkyMcp, 0.55f) + new Vector3(3.0f, 0f, 1.6f),
            transverseRadiusXMm: 2.3f, transverseRadiusZMm: 1.9f));

        // 6. Lumbricals (4 slender spindle-rich bellies from mid-palm FDP tendons to radial MCPs)
        Vector3[] mcps = { indexMcp, midMcp, ringMcp, pinkyMcp };
        float[] originX = { 16.0f, 2.5f, -9.5f, -20.0f };
        for (int i = 0; i < 4; i++)
        {
            Vector3 lumOrigin = new(originX[i], 46.0f, 4.2f);
            Vector3 lumInsert = mcps[i] + new Vector3(3.6f, 2.0f, 2.4f);
            Vector3 lumCenter = Vector3.Lerp(lumOrigin, lumInsert, 0.5f);
            _muscles.Add(new HandMuscle($"Lumbrical_{i + 1}", MuscleGroup.Lumbrical,
                lumOrigin, lumInsert, lumCenter, transverseRadiusXMm: 1.8f, transverseRadiusZMm: 1.6f));
        }
    }

    private static Vector3[] RouteSafePath(HandSkeleton skeleton, Vector3[] rawWaypoints)
    {
        var result = new Vector3[rawWaypoints.Length];
        for (int i = 0; i < rawWaypoints.Length; i++)
            result[i] = skeleton.ProjectOutsideBone(rawWaypoints[i], minClearanceMm: 0.45f);
        return result;
    }

    private static Vector3 GetJointPos(HandSkeleton skeleton, string jointName)
    {
        for (int i = 0; i < skeleton.Joints.Count; i++)
        {
            if (skeleton.Joints[i].Name == jointName)
                return skeleton.Joints[i].Center;
        }
        throw new ArgumentException($"Joint '{jointName}' not found in HandSkeleton.");
    }

    private static Vector3 GetBoneDistalEnd(HandSkeleton skeleton, string boneName)
    {
        for (int i = 0; i < skeleton.Bones.Count; i++)
        {
            if (skeleton.Bones[i].Name == boneName)
                return skeleton.Bones[i].DistalCenter;
        }
        throw new ArgumentException($"Bone '{boneName}' not found in HandSkeleton.");
    }

    public float DistanceToNearestMuscle(Vector3 p, out HandMuscle nearestMuscle)
    {
        float minSdf = float.MaxValue;
        nearestMuscle = _muscles[0];
        for (int i = 0; i < _muscles.Count; i++)
        {
            float d = _muscles[i].SignedDistance(p);
            if (d < minSdf)
            {
                minSdf = d;
                nearestMuscle = _muscles[i];
            }
        }
        return minSdf;
    }

    public float DistanceToNearestTendon(Vector3 p, out HandTendon nearestTendon)
    {
        float minSdf = float.MaxValue;
        nearestTendon = _tendons[0];
        for (int i = 0; i < _tendons.Count; i++)
        {
            float d = _tendons[i].SignedDistance(p);
            if (d < minSdf)
            {
                minSdf = d;
                nearestTendon = _tendons[i];
            }
        }
        return minSdf;
    }

    public float DistanceToNearestLigament(Vector3 p, out HandLigament nearestLigament)
    {
        float minSdf = float.MaxValue;
        nearestLigament = _ligaments[0];
        for (int i = 0; i < _ligaments.Count; i++)
        {
            float d = _ligaments[i].SignedDistance(p);
            if (d < minSdf)
            {
                minSdf = d;
                nearestLigament = _ligaments[i];
            }
        }
        return minSdf;
    }

    public MusculoskeletalSample QueryStructureAt(Vector3 p, ISkeletalRegion skeleton)
    {
        float boneD = skeleton.DistanceToNearestBone(p, out var nearestBone, out _);
        float muscleD = DistanceToNearestMuscle(p, out var nearestMuscle);
        float tendonD = DistanceToNearestTendon(p, out var nearestTendon);
        float ligD = DistanceToNearestLigament(p, out var nearestLig);

        AnatomicalTissueType dominant = AnatomicalTissueType.SubcutaneousSoftTissue;
        float bestInside = 0f;
        if (boneD < bestInside) { bestInside = boneD; dominant = AnatomicalTissueType.Bone; }
        if (tendonD < bestInside) { bestInside = tendonD; dominant = AnatomicalTissueType.Tendon; }
        if (ligD < bestInside) { bestInside = ligD; dominant = AnatomicalTissueType.Ligament; }
        if (muscleD < bestInside) { dominant = AnatomicalTissueType.Muscle; }

        return new MusculoskeletalSample(
            dominant, boneD, nearestBone, muscleD, nearestMuscle, tendonD, nearestTendon, ligD, nearestLig);
    }
}

