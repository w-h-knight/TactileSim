using System;
using System.Numerics;

namespace TactileSim;

/// <summary>
/// Stateful Kelvin-Voigt / Standard Linear Solid viscoelastic skin-response filter
/// capturing rapid compression overshoot, stress relaxation, and depth thermal lag.
/// </summary>
public struct ViscoelasticTissueState
{
    public float FastRelaxedIndentationMm;
    public float SlowCreepIndentationMm;
    public float LocalTemperatureCelsius;

    public static ViscoelasticTissueState CreateDefault(float baselineTempC = 33.0f) => new()
    {
        FastRelaxedIndentationMm = 0f,
        SlowCreepIndentationMm = 0f,
        LocalTemperatureCelsius = baselineTempC
    };

    public float StepViscoelastic(float instantIndentationMm, float dtMs, float targetSurfaceTempC, float depthMm)
    {
        const float tauFastMs = 45.0f;
        const float tauSlowMs = 420.0f;

        FastRelaxedIndentationMm += (instantIndentationMm - FastRelaxedIndentationMm) * Math.Min(1f, dtMs / tauFastMs);
        SlowCreepIndentationMm += (instantIndentationMm - SlowCreepIndentationMm) * Math.Min(1f, dtMs / tauSlowMs);

        // 1D thermal diffusion lag scaling with depth^2 (vascularized core ~34.5 C buffers deeper dermis)
        float tauThermalMs = 35.0f + depthMm * depthMm * 140.0f;
        float vascularCoreTempC = 34.5f;
        float depthFrac = Math.Clamp(depthMm / 3.5f, 0f, 0.75f);
        float equilibriumTempC = targetSurfaceTempC * (1f - depthFrac) + vascularCoreTempC * depthFrac;
        LocalTemperatureCelsius += (equilibriumTempC - LocalTemperatureCelsius) * Math.Min(1f, dtMs / tauThermalMs);

        // Transient elastic peak + sustained plateau
        float dynamicOvershoot = MathF.Max(0f, instantIndentationMm - FastRelaxedIndentationMm) * 0.35f;
        return MathF.Max(0f, 0.70f * instantIndentationMm + 0.30f * SlowCreepIndentationMm + dynamicOvershoot);
    }
}

/// <summary>
/// Coupled multi-tissue mechanical field connecting ISkeletalRegion, IMusculatureRegion,
/// HandKinematics, TissueMechanics, and external IStimulus3D to produce rich SkinStimulusSample
/// evaluations across cutaneous, subcutaneous, and deep musculoskeletal receptor planes.
/// </summary>
public sealed class TissueField
{
    public ISkeletalRegion Skeleton { get; }
    public IMusculatureRegion Musculature { get; }
    public HandKinematics? Kinematics { get; }

    public float AmbientSkinTemperatureCelsius { get; set; } = 33.0f;

    public TissueField(
        ISkeletalRegion skeleton,
        IMusculatureRegion musculature,
        HandKinematics? kinematics = null)
    {
        Skeleton = skeleton;
        Musculature = musculature;
        Kinematics = kinematics;
    }

    /// <summary>
    /// Evaluates the coupled 3D mechanical, shear, vibration, and thermal stimulus state at a receptor point.
    /// </summary>
    public SkinStimulusSample SampleAt(
        Vector3 restPosition,
        Vector3 restNormal,
        HandZone zone,
        TissueDepthLayer depthLayer,
        float baseSkinBlurSigmaMm,
        float timeMs,
        IStimulus3D? externalStimulus = null,
        float stimulusTempCelsius = 33.0f,
        float vibrationFrequencyHz = 0f)
    {
        float depthMm = TissueMechanics.GetTypicalDepthMm(depthLayer);
        float effBlurSigma = TissueMechanics.ComputeEffectiveBlurSigmaMm(baseSkinBlurSigmaMm, depthMm);

        // 1. Transform receptor to articulated pose when kinematics is active
        Vector3 worldPos = Kinematics != null
            ? Kinematics.TransformSkinPoint(restPosition, zone)
            : restPosition;

        // 2. Sample external normal indentation & modulate by underlying tissue composition + rigid bone backing
        float rawIndentation = externalStimulus != null
            ? externalStimulus.Sample(worldPos, restNormal, timeMs, effBlurSigma)
            : 0f;

        var structure = Musculature.QueryStructureAt(restPosition, Skeleton);
        float backingGain = ComputeTissueBackingFactor(structure);
        float depthAttenuatedIndent = TissueMechanics.AttenuateStaticIndentation(rawIndentation * backingGain, depthMm);

        // 3. Coupled tangential skin stretch from joint flexion + surface shear
        Vector3 jointStretchMm = Kinematics != null
            ? Kinematics.EvaluateJointSkinStretchMm(restPosition, restNormal, zone)
            : Vector3.Zero;

        // 4. Bone-coupled high-frequency vibration transfer (if vibrating stimulus)
        if (vibrationFrequencyHz > 1.0f && rawIndentation > 0.0001f)
        {
            float boneTransfer = structure.NearestBone.Material.EvaluateVibrationTransferGain(vibrationFrequencyHz);
            float vibAtten = TissueMechanics.AttenuateDynamicVibration(rawIndentation, depthMm);
            depthAttenuatedIndent = MathF.Max(depthAttenuatedIndent, vibAtten * (0.65f + 0.35f * boneTransfer));
        }

        // 5. Depth-attenuated thermal equilibrium (surface stimulus vs vascularized core ~34.5 C)
        float depthFraction = Math.Clamp(depthMm / 3.5f, 0f, 0.75f);
        float targetTemp = externalStimulus != null && rawIndentation > 0.001f
            ? stimulusTempCelsius * (1f - depthFraction) + 34.5f * depthFraction
            : AmbientSkinTemperatureCelsius * (1f - depthFraction) + 34.5f * depthFraction;

        // 6. Mechanical tissue distress signal (excessive indentation >3.5 mm or extreme joint-limit strain)
        float distress = rawIndentation > 3.5f ? Math.Clamp((rawIndentation - 3.5f) / 3.0f, 0f, 1f) : 0f;
        if (structure.NearestLigamentDistanceMm < 2.0f && structure.NearestLigament.PassiveTensionNewtons > 15f)
        {
            distress = MathF.Max(distress, Math.Clamp((structure.NearestLigament.PassiveTensionNewtons - 15f) / 40f, 0f, 1f));
        }

        return new SkinStimulusSample(
            IndentationMm: depthAttenuatedIndent,
            TangentialShearMm: jointStretchMm,
            HairDeflectionVec: Vector3.Zero,
            TemperatureCelsius: targetTemp,
            ChemicalDamageSignal: distress);
    }

    private static float ComputeTissueBackingFactor(in MusculoskeletalSample s)
    {
        // Thin soft tissue over rigid cortical bone concentrates dermal compressive strain vs thick compliant fat/palm
        float boneDist = MathF.Max(0.2f, s.NearestBoneDistanceMm);
        float boneBacking = 1.0f + 0.45f * MathF.Exp(-boneDist / 3.0f);

        // Contracting muscle belly stiffens local tissue bed
        float muscleStiffening = s.NearestMuscleDistanceMm < 3.0f
            ? 1.0f + 0.25f * s.NearestMuscle.Activation
            : 1.0f;

        return boneBacking * muscleStiffening;
    }
}

