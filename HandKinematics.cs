using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

/// <summary>
/// Lightweight Hill-type proxy for an extrinsic muscle whose belly lies proximal to the
/// modeled skeletal region (e.g., forearm FDP/FDS/EDC/FPL/EPL bellies driving hand tendons).
/// Implements IMuscleUnit so extrinsic muscles use the same Hill mechanics as intrinsic muscles.
/// </summary>
public sealed class ExtrinsicMuscleProxy : IMuscleUnit
{
    public string Name { get; }
    public MuscleGroup Group { get; }
    public MuscleBiophysicalParams Params { get; }
    public Vector3 Origin { get; }
    public Vector3 Insertion { get; }
    public Vector3 BellyCenter { get; }
    public Vector3 EffectiveBellyRadiiMm { get; private set; }
    public float Activation { get; set; }
    public float StretchRatio { get; set; } = 1.0f;
    public float StretchVelocityPerMs { get; set; }
    public float CurrentForceNewtons { get; private set; }

    public ExtrinsicMuscleProxy(string name, MuscleGroup group, Vector3 wristPortalAnchor)
    {
        Name = name;
        Group = group;
        Params = MuscleBiophysicalParams.ForGroup(group);
        Origin = wristPortalAnchor + new Vector3(0f, -180f, 0f);
        Insertion = wristPortalAnchor;
        BellyCenter = wristPortalAnchor + new Vector3(0f, -110f, 0f);
        EffectiveBellyRadiiMm = new Vector3(8f, 55f, 8f);
    }

    public float SignedDistance(Vector3 p) => Vector3.Distance(p, BellyCenter) - 10f;

    public void UpdateHillMechanics(float dtMs, float stretchRatio, float stretchVelocityPerMs)
    {
        StretchRatio = Math.Clamp(stretchRatio, 0.55f, 1.55f);
        StretchVelocityPerMs = stretchVelocityPerMs;

        float radialScale = 1.0f / MathF.Sqrt(StretchRatio);
        EffectiveBellyRadiiMm = new Vector3(8f * radialScale, 55f * StretchRatio, 8f * radialScale);

        float dl = (StretchRatio - 1.0f) / 0.45f;
        float fLength = MathF.Exp(-dl * dl);

        const float vMax = 0.010f;
        float vNorm = Math.Clamp(stretchVelocityPerMs / vMax, -1.0f, 1.0f);
        float fVelocity = vNorm < 0f
            ? (1f + vNorm) / MathF.Max(0.2f, 1f - 3.0f * vNorm)
            : 1.0f + 0.4f * (1f - MathF.Exp(-3.5f * vNorm));

        float passiveForce = StretchRatio > 1.0f
            ? (Params.PassiveStiffnessKPa * 0.001f) * Params.PcsaMm2 * (MathF.Exp(3.8f * (StretchRatio - 1.0f)) - 1f)
            : 0f;

        CurrentForceNewtons = MathF.Max(0f,
            (Math.Clamp(Activation, 0f, 1f) * Params.MaxIsometricForceN * fLength * fVelocity + passiveForce) *
            MathF.Cos(Params.PennationAngleRad));
    }
}

/// <summary>
/// Manages physiological joint kinematics (clamped strictly to normal human ROM),
/// hierarchical forward-kinematic bone/skin transforms, Hill-type intrinsic &amp; extrinsic muscle forces,
/// J-curve tendon tensions, ligament limit strains, and dynamic Carpal Tunnel pressure.
/// </summary>
public sealed class HandKinematics
{
    private const float DegToRad = MathF.PI / 180f;
    private const float MaxJointSpeedRadPerMs = 0.006f; // ~344 deg/s physiological finger motion cap

    public static JointRomLimits WristRom { get; } =
        JointRomLimits.FromDegrees(minFlexDeg: -70f, maxFlexDeg: 80f, minAbdDeg: -20f, maxAbdDeg: 30f);

    public HandSkeleton Skeleton { get; }
    public HandMusculature Musculature { get; }

    public float WristFlexionRad { get; private set; }
    public float WristDeviationRad { get; private set; }

    public float CarpalTunnelPressureMmHg { get; private set; } = 5.0f;
    public float CarpalTunnelCompressionSeverity { get; private set; }
    public float CarpalTunnelEdemaFactor { get; set; }

    public IReadOnlyDictionary<string, ExtrinsicMuscleProxy> ExtrinsicMuscles => _extrinsicProxies;

    private readonly Dictionary<string, HandJoint> _jointsByName = new();
    private readonly Dictionary<string, HandBone> _bonesByName = new();
    private readonly Dictionary<string, HandMuscle> _musclesByName = new();
    private readonly Dictionary<string, (float FlexRad, float AbdRad)> _targetJointAngles = new();
    private readonly Dictionary<string, Matrix4x4> _boneWorldTransforms = new();
    private readonly Dictionary<string, ExtrinsicMuscleProxy> _extrinsicProxies = new();

    private float _targetWristFlexRad;
    private float _targetWristDevRad;

    public HandKinematics(HandSkeleton skeleton, HandMusculature musculature)
    {
        Skeleton = skeleton;
        Musculature = musculature;

        foreach (var j in skeleton.Joints)
        {
            _jointsByName[j.Name] = j;
            _targetJointAngles[j.Name] = (j.FlexionAngleRad, j.AbductionAngleRad);
        }

        foreach (var b in skeleton.Bones)
        {
            _bonesByName[b.Name] = b;
            _boneWorldTransforms[b.Name] = Matrix4x4.Identity;
        }

        foreach (var m in musculature.Muscles)
            _musclesByName[m.Name] = m;

        // Proximal forearm proxies for extrinsic tendons entering the hand
        _extrinsicProxies["FPL_Thumb"] = new ExtrinsicMuscleProxy("FPL_Belly", MuscleGroup.ExtrinsicForearmFlexor, new Vector3(9.5f, 0f, 3.2f));
        _extrinsicProxies["EPL_Thumb"] = new ExtrinsicMuscleProxy("EPL_Belly", MuscleGroup.ExtrinsicForearmExtensor, new Vector3(16.0f, 0f, -6.5f));
        _extrinsicProxies["EPB_Thumb"] = new ExtrinsicMuscleProxy("EPB_Belly", MuscleGroup.ExtrinsicForearmExtensor, new Vector3(21.0f, 0f, -5.8f));

        foreach (string digit in new[] { "Index", "Middle", "Ring", "Pinky" })
        {
            _extrinsicProxies[$"FDS_{digit}"] = new ExtrinsicMuscleProxy($"FDS_{digit}_Belly", MuscleGroup.ExtrinsicForearmFlexor, new Vector3(2f, 0f, 4f));
            _extrinsicProxies[$"FDP_{digit}"] = new ExtrinsicMuscleProxy($"FDP_{digit}_Belly", MuscleGroup.ExtrinsicForearmFlexor, new Vector3(2f, 0f, 2.8f));
            _extrinsicProxies[$"EDC_{digit}"] = new ExtrinsicMuscleProxy($"EDC_{digit}_Belly", MuscleGroup.ExtrinsicForearmExtensor, new Vector3(0f, 0f, -6.4f));
        }

        UpdateForwardKinematics();
        Step(0.1f);
    }

    /// <summary>
    /// Sets target wrist flexion (+flexion / -extension) and deviation (+radial / -ulnar) in degrees,
    /// clamped to human physiological ROM.
    /// </summary>
    public void SetWristTargetDegrees(float flexionDeg, float deviationDeg = 0f, bool immediate = false)
    {
        (_targetWristFlexRad, _targetWristDevRad) = WristRom.Clamp(flexionDeg * DegToRad, deviationDeg * DegToRad);
        if (immediate)
        {
            WristFlexionRad = _targetWristFlexRad;
            WristDeviationRad = _targetWristDevRad;
        }
    }

    /// <summary>
    /// Sets target flexion and abduction angles (degrees) for a named joint, strictly clamped to human ROM.
    /// </summary>
    public void SetJointTargetDegrees(string jointName, float flexionDeg, float abductionDeg = 0f, bool immediate = false)
    {
        if (!_jointsByName.TryGetValue(jointName, out var joint))
            throw new ArgumentException($"Unknown joint '{jointName}'.", nameof(jointName));

        var clamped = joint.RomLimits.Clamp(flexionDeg * DegToRad, abductionDeg * DegToRad);
        _targetJointAngles[jointName] = clamped;

        if (immediate)
        {
            joint.SetAngles(clamped.FlexionRad, clamped.AbductionRad);
            UpdateForwardKinematics();
        }
    }

    public HandJoint GetJoint(string jointName) => _jointsByName[jointName];

    /// <summary>
    /// Advances joint angles within physiological speed limits, updates bone/joint forward kinematics,
    /// Hill-type muscle forces &amp; belly bulges, J-curve tendon tensions, ligament strains, and Carpal Tunnel pressure.
    /// </summary>
    public void Step(float dtMs)
    {
        float maxStep = MaxJointSpeedRadPerMs * MathF.Max(0.01f, dtMs);

        WristFlexionRad = MoveToward(WristFlexionRad, _targetWristFlexRad, maxStep);
        WristDeviationRad = MoveToward(WristDeviationRad, _targetWristDevRad, maxStep);

        foreach (var j in Skeleton.Joints)
        {
            var target = _targetJointAngles[j.Name];
            float nextFlex = MoveToward(j.FlexionAngleRad, target.FlexRad, maxStep);
            float nextAbd = MoveToward(j.AbductionAngleRad, target.AbdRad, maxStep);
            j.SetAngles(nextFlex, nextAbd);
        }

        UpdateForwardKinematics();
        UpdateMusclesAndTendons(dtMs);
        UpdateLigaments();
        UpdateCarpalTunnelPressure();
    }

    private void UpdateForwardKinematics()
    {
        // Thumb kinematic chain: CMC -> MCP -> IP
        ApplyRayForwardKinematics("Thumb", new[]
        {
            ("Thumb_CMC", "MC1_Thumb", true),
            ("Thumb_MCP", "PP1_Thumb", true),
            ("Thumb_IP",  "DP1_Thumb", false)
        });

        // Fingers kinematic chains: CMC -> MCP -> PIP -> DIP
        foreach (string digit in new[] { "Index", "Middle", "Ring", "Pinky" })
        {
            ApplyRayForwardKinematics(digit, new[]
            {
                ($"{digit}_CMC", $"MC_{digit}", false),
                ($"{digit}_MCP", $"PP_{digit}", true),
                ($"{digit}_PIP", $"MP_{digit}", false),
                ($"{digit}_DIP", $"DP_{digit}", false)
            });
        }
    }

    private void ApplyRayForwardKinematics(string digit, (string JointName, string BoneName, bool CanAbduct)[] chain)
    {
        Matrix4x4 accum = Matrix4x4.Identity;

        for (int i = 0; i < chain.Length; i++)
        {
            var (jointName, boneName, canAbduct) = chain[i];
            var joint = _jointsByName[jointName];
            var bone = _bonesByName[boneName];

            Vector3 pivotWorld = Vector3.Transform(joint.RestCenter, accum);
            joint.Center = pivotWorld;

            Vector3 flexAxisWorld = Vector3.Normalize(Vector3.TransformNormal(joint.RestFlexionAxis, accum));
            joint.FlexionAxis = flexAxisWorld;

            Quaternion qFlex = Quaternion.CreateFromAxisAngle(flexAxisWorld, joint.FlexionAngleRad);
            Quaternion qTotal = qFlex;

            if (canAbduct && MathF.Abs(joint.AbductionAngleRad) > 1e-5f)
            {
                Vector3 boneDirWorld = Vector3.Normalize(Vector3.TransformNormal(bone.RestDistalCenter - bone.RestProximalCenter, accum));
                Vector3 abdAxisWorld = Vector3.Normalize(Vector3.Cross(flexAxisWorld, boneDirWorld));
                qTotal = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(abdAxisWorld, joint.AbductionAngleRad) * qFlex);
            }

            Matrix4x4 localRotAroundPivot =
                Matrix4x4.CreateTranslation(-pivotWorld) *
                Matrix4x4.CreateFromQuaternion(qTotal) *
                Matrix4x4.CreateTranslation(pivotWorld);

            accum = accum * localRotAroundPivot;
            _boneWorldTransforms[boneName] = accum;

            bone.ProximalCenter = Vector3.Transform(bone.RestProximalCenter, accum);
            bone.DistalCenter = Vector3.Transform(bone.RestDistalCenter, accum);
            bone.Center = 0.5f * (bone.ProximalCenter + bone.DistalCenter);
        }
    }

    private void UpdateMusclesAndTendons(float dtMs)
    {
        // 1. Update intrinsic hand muscles from joint kinematics
        UpdateIntrinsicMuscle(dtMs, "AbductorPollicisBrevis", 1f - 0.18f * _jointsByName["Thumb_CMC"].AbductionAngleRad);
        UpdateIntrinsicMuscle(dtMs, "FlexorPollicisBrevis", 1f - 0.15f * _jointsByName["Thumb_MCP"].FlexionAngleRad);
        UpdateIntrinsicMuscle(dtMs, "OpponensPollicis", 1f - 0.20f * _jointsByName["Thumb_CMC"].FlexionAngleRad);
        UpdateIntrinsicMuscle(dtMs, "AdductorPollicis", 1f + 0.22f * _jointsByName["Thumb_CMC"].AbductionAngleRad);

        float pinkyFlex = _jointsByName["Pinky_MCP"].FlexionAngleRad;
        float pinkyAbd = _jointsByName["Pinky_MCP"].AbductionAngleRad;
        UpdateIntrinsicMuscle(dtMs, "AbductorDigitiMinimi", 1f + 0.15f * pinkyAbd);
        UpdateIntrinsicMuscle(dtMs, "FlexorDigitiMinimiBrevis", 1f - 0.15f * pinkyFlex);
        UpdateIntrinsicMuscle(dtMs, "OpponensDigitiMinimi", 1f - 0.14f * _jointsByName["Pinky_CMC"].FlexionAngleRad);

        string[] digits = { "Index", "Middle", "Ring", "Pinky" };
        for (int i = 0; i < digits.Length; i++)
        {
            string d = digits[i];
            float mcpFlex = _jointsByName[$"{d}_MCP"].FlexionAngleRad;
            float pipFlex = _jointsByName[$"{d}_PIP"].FlexionAngleRad;
            float mcpAbd = _jointsByName[$"{d}_MCP"].AbductionAngleRad;

            // Lumbricals flex MCP and extend PIP/DIP: stretched when MCP extends & PIP flexes
            UpdateIntrinsicMuscle(dtMs, $"Lumbrical_{i + 1}", 1f - 0.14f * mcpFlex + 0.12f * pipFlex);
            UpdateIntrinsicMuscle(dtMs, $"DorsalInterosseous_{i + 1}", 1f - 0.10f * mcpFlex - 0.12f * MathF.Abs(mcpAbd));
            if (i < 3)
                UpdateIntrinsicMuscle(dtMs, $"PalmarInterosseous_{i + 1}", 1f - 0.10f * mcpFlex + 0.10f * mcpAbd);
        }

        // 2. Update tendons & extrinsic forearm muscle proxies from moment arms
        foreach (var tendon in Musculature.Tendons)
        {
            float excursionMm = 0f;
            foreach (var (jointName, momentArmMm) in tendon.MomentArms)
            {
                if (_jointsByName.TryGetValue(jointName, out var j))
                    excursionMm += momentArmMm * j.FlexionAngleRad;
            }

            // Include wrist coupling (~14 mm/rad for flexors, -10 mm/rad for extensors)
            float wristArm = tendon.OriginType == TendonOriginType.ExtrinsicFlexor ? 14.0f : -10.0f;
            excursionMm += wristArm * WristFlexionRad;

            float activeDriveN = 0f;
            if (_extrinsicProxies.TryGetValue(tendon.Name, out var belly))
            {
                float prevStretch = belly.StretchRatio;
                float nextStretch = Math.Clamp(1.0f - excursionMm / belly.Params.OptimalFiberLengthMm, 0.55f, 1.55f);
                float vel = dtMs > 1e-5f ? (nextStretch - prevStretch) / dtMs : 0f;
                belly.UpdateHillMechanics(dtMs, nextStretch, vel);
                activeDriveN = belly.CurrentForceNewtons;
            }

            tendon.UpdateTendonMechanics(dtMs, excursionMm, activeDriveN);
        }
    }

    private void UpdateIntrinsicMuscle(float dtMs, string name, float targetStretchRatio)
    {
        if (!_musclesByName.TryGetValue(name, out var m))
            return;

        float prev = m.StretchRatio;
        float clamped = Math.Clamp(targetStretchRatio, 0.55f, 1.55f);
        float vel = dtMs > 1e-5f ? (clamped - prev) / dtMs : 0f;
        m.UpdateHillMechanics(dtMs, clamped, vel);
    }

    private void UpdateLigaments()
    {
        float wristProximity = WristRom.EvaluateLimitProximity(WristFlexionRad, WristDeviationRad);

        foreach (var lig in Musculature.Ligaments)
        {
            if (lig.Category == LigamentCategory.Retinaculum)
            {
                lig.UpdateStrain(wristProximity);
            }
            else if (lig.Category == LigamentCategory.AnnularPulley)
            {
                string digit = lig.Name.Split('_')[0];
                string jointName = lig.Name.Contains("A1") ? $"{digit}_MCP"
                    : (digit == "Thumb" ? "Thumb_IP" : (lig.Name.Contains("A2") ? $"{digit}_PIP" : $"{digit}_DIP"));
                float flexFrac = _jointsByName.TryGetValue(jointName, out var j)
                    ? Math.Clamp(j.FlexionAngleRad / MathF.Max(0.1f, j.RomLimits.MaxFlexionRad), 0f, 1f)
                    : 0f;
                lig.UpdateStrain(flexFrac * 0.45f);
            }
            else
            {
                float maxAbd = 0f;
                foreach (var d in new[] { "Index_MCP", "Middle_MCP", "Ring_MCP", "Pinky_MCP" })
                    maxAbd = MathF.Max(maxAbd, _jointsByName[d].EvaluateCapsuleLimitStrain());
                lig.UpdateStrain(maxAbd);
            }
        }
    }

    private void UpdateCarpalTunnelPressure()
    {
        // Baseline healthy resting carpal tunnel hydrostatic pressure ~ 5 mmHg
        // Rises with wrist flexion/extension and cumulative flexor tendon tension crowding the tunnel
        float wristDev = MathF.Abs(WristFlexionRad);
        float wristPressure = 32.0f * wristDev * wristDev; // Up to ~55 mmHg at extreme flexion/extension

        float totalFlexorForceN = 0f;
        foreach (var t in Musculature.Tendons)
        {
            if (t.OriginType == TendonOriginType.ExtrinsicFlexor)
                totalFlexorForceN += t.TensionNewtons;
        }

        float tendonCrowdingPressure = totalFlexorForceN * 0.14f;
        float edemaPressure = CarpalTunnelEdemaFactor * 28.0f;
        CarpalTunnelPressureMmHg = 5.0f + wristPressure + tendonCrowdingPressure + edemaPressure;

        // Conduction slowing/block starts rising meaningfully above ~25 mmHg
        CarpalTunnelCompressionSeverity = Math.Clamp((CarpalTunnelPressureMmHg - 20.0f) / 45.0f, 0f, 0.98f);
    }

    /// <summary>
    /// Transforms a rest-pose 3D skin or receptor point on a digit into the current articulated pose.
    /// </summary>
    public Vector3 TransformSkinPoint(Vector3 restPos, HandZone zone)
    {
        string? boneName = ResolveBoneForPoint(restPos, zone);
        if (boneName != null && _boneWorldTransforms.TryGetValue(boneName, out var xform))
            return Vector3.Transform(restPos, xform);
        return restPos;
    }

    /// <summary>
    /// Computes joint-induced tangential skin stretch vector (mm) at a rest-pose skin point.
    /// Dorsal skin over flexing joints stretches distally along the digit; palmar skin compresses/folds.
    /// </summary>
    public Vector3 EvaluateJointSkinStretchMm(Vector3 restPos, Vector3 restNormal, HandZone zone)
    {
        string? digit = ResolveDigit(restPos, zone);
        if (digit == null)
            return Vector3.Zero;

        float totalStretch = 0f;
        Vector3 digitAxis = Vector3.UnitY;

        foreach (var j in Skeleton.Joints)
        {
            if (j.DigitGroup != digit || MathF.Abs(j.FlexionAngleRad) < 1e-4f)
                continue;

            float distToJoint = Vector3.Distance(restPos, j.RestCenter);
            if (distToJoint > 18.0f)
                continue;

            float falloff = MathF.Exp(-distToJoint / 8.5f);
            // Dorsal side (normal.Z < 0) stretches under positive flexion; palmar side (normal.Z > 0) compresses
            float dorsalSign = -Math.Clamp(restNormal.Z, -1f, 1f);
            float effectiveRadiusMm = j.CapsuleRadiusMm + 2.5f;
            totalStretch += dorsalSign * effectiveRadiusMm * j.FlexionAngleRad * 0.35f * falloff;

            if (_bonesByName.TryGetValue(digit == "Thumb" ? "PP1_Thumb" : $"PP_{digit}", out var pp))
                digitAxis = Vector3.Normalize(pp.DistalCenter - pp.ProximalCenter);
        }

        return digitAxis * totalStretch;
    }

    private string? ResolveBoneForPoint(Vector3 restPos, HandZone zone)
    {
        switch (zone)
        {
            case HandZone.ThumbProximal: return "PP1_Thumb";
            case HandZone.ThumbDistalPad: return "DP1_Thumb";
            case HandZone.IndexProximal: return "PP_Index";
            case HandZone.IndexMiddle: return "MP_Index";
            case HandZone.IndexDistalPad: return "DP_Index";
            case HandZone.MiddleProximal: return "PP_Middle";
            case HandZone.MiddleMiddle: return "MP_Middle";
            case HandZone.MiddleDistalPad: return "DP_Middle";
            case HandZone.RingProximal: return "PP_Ring";
            case HandZone.RingMiddle: return "MP_Ring";
            case HandZone.RingDistalPad: return "DP_Ring";
            case HandZone.PinkyProximal: return "PP_Pinky";
            case HandZone.PinkyMiddle: return "MP_Pinky";
            case HandZone.PinkyDistalPad: return "DP_Pinky";
            case HandZone.DorsalFingers:
                if (restPos.X > 34f && restPos.Y < 85f)
                    return restPos.Y > 65.5f ? "DP1_Thumb" : "PP1_Thumb";
                if (restPos.X > 16f)
                    return restPos.Y > 142f ? "DP_Index" : (restPos.Y > 119f ? "MP_Index" : "PP_Index");
                if (restPos.X > -3f)
                    return restPos.Y > 151f ? "DP_Middle" : (restPos.Y > 125f ? "MP_Middle" : "PP_Middle");
                if (restPos.X > -21f)
                    return restPos.Y > 144f ? "DP_Ring" : (restPos.Y > 120f ? "MP_Ring" : "PP_Ring");
                return restPos.Y > 126f ? "DP_Pinky" : (restPos.Y > 108f ? "MP_Pinky" : "PP_Pinky");
            default:
                return null;
        }
    }

    private static string? ResolveDigit(Vector3 restPos, HandZone zone) => zone switch
    {
        HandZone.ThumbProximal or HandZone.ThumbDistalPad => "Thumb",
        HandZone.IndexProximal or HandZone.IndexMiddle or HandZone.IndexDistalPad => "Index",
        HandZone.MiddleProximal or HandZone.MiddleMiddle or HandZone.MiddleDistalPad => "Middle",
        HandZone.RingProximal or HandZone.RingMiddle or HandZone.RingDistalPad => "Ring",
        HandZone.PinkyProximal or HandZone.PinkyMiddle or HandZone.PinkyDistalPad => "Pinky",
        HandZone.DorsalFingers =>
            (restPos.X > 34f && restPos.Y < 85f) ? "Thumb" :
            (restPos.X > 16f ? "Index" : (restPos.X > -3f ? "Middle" : (restPos.X > -21f ? "Ring" : "Pinky"))),
        _ => null
    };

    private static float MoveToward(float current, float target, float maxDelta)
    {
        float diff = target - current;
        if (MathF.Abs(diff) <= maxDelta) return target;
        return current + MathF.Sign(diff) * maxDelta;
    }
}

