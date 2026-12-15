using System;
using System.Numerics;

namespace TactileSim;

/// <summary>
/// Standardized anatomical tissue depth layers measured inward along -SurfaceNormal.
/// Provides universal depth-based spatial blur expansion, static indentation attenuation,
/// and thermal/vibration filtering across all sensory receptor modalities.
/// </summary>
public enum TissueDepthLayer
{
    BasalEpidermis = 0,     // 0.05 - 0.15 mm (Merkel discs, epidermal free nerve endings)
    PapillaryDermis = 1,    // 0.15 - 0.50 mm (Meissner corpuscles, TRPM8 cold receptors)
    UpperReticular = 2,     // 0.50 - 0.85 mm (Vellus follicle bulges, sub-epidermal heminodes)
    DeepReticular = 3,      // 0.85 - 2.20 mm (Ruffini endings, TRPV warmth receptors)
    Subcutis = 4,           // 2.20 - 4.50 mm (Pacinian corpuscles, terminal follicle bulbs, nerve trunks)
    DeepMusculoskeletal = 5 // > 5.00 mm (Muscle spindles, Golgi tendon organs, periosteum)
}

public static class TissueMechanics
{
    public static float GetTypicalDepthMm(TissueDepthLayer layer) => layer switch
    {
        TissueDepthLayer.BasalEpidermis => 0.10f,
        TissueDepthLayer.PapillaryDermis => 0.30f,
        TissueDepthLayer.UpperReticular => 0.65f,
        TissueDepthLayer.DeepReticular => 1.40f,
        TissueDepthLayer.Subcutis => 3.00f,
        TissueDepthLayer.DeepMusculoskeletal => 6.50f,
        _ => 0.10f
    };

    /// <summary>
    /// Computes effective spatial low-pass blur sigma (mm) at a given tissue depth.
    /// Deeper receptors experience broader mechanical smoothing from overlying viscoelastic tissue.
    /// </summary>
    public static float ComputeEffectiveBlurSigmaMm(float baseSkinBlurSigmaMm, float depthMm)
    {
        float depthSpread = depthMm * 1.15f;
        return MathF.Sqrt(baseSkinBlurSigmaMm * baseSkinBlurSigmaMm + depthSpread * depthSpread);
    }

    /// <summary>
    /// Attenuates static normal indentation with tissue depth (exponential Boussinesq-like decay).
    /// </summary>
    public static float AttenuateStaticIndentation(float surfaceIndentationMm, float depthMm)
    {
        if (depthMm <= 0.05f) return surfaceIndentationMm;
        const float lambdaTissueMm = 2.8f;
        return surfaceIndentationMm * MathF.Exp(-depthMm / lambdaTissueMm);
    }

    /// <summary>
    /// Preserves high-frequency dynamic vibration deeper into tissue than static indentation.
    /// </summary>
    public static float AttenuateDynamicVibration(float surfaceVelocityMmPerMs, float depthMm)
    {
        if (depthMm <= 0.05f) return surfaceVelocityMmPerMs;
        const float lambdaVibrationMm = 8.5f;
        return surfaceVelocityMmPerMs * MathF.Exp(-depthMm / lambdaVibrationMm);
    }
}
