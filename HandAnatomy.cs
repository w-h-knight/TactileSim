using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

public enum HandZone
{
    ThumbDistalPad,
    ThumbProximal,
    IndexDistalPad,
    IndexMiddle,
    IndexProximal,
    MiddleDistalPad,
    MiddleMiddle,
    MiddleProximal,
    RingDistalPad,
    RingMiddle,
    RingProximal,
    PinkyDistalPad,
    PinkyMiddle,
    PinkyProximal,
    PalmDistal,       // Palmar pad under knuckles
    PalmThenar,       // Thumb base muscular pad
    PalmHypothenar,   // Pinky side muscular pad
    PalmCentral       // Hollow center of the palm
}

public readonly record struct RegionParameters(
    HandZone Zone,
    float DensityUnitsPerCm2,
    float ArborRadiusMm,
    float SkinBlurSigmaMm,
    int[] HeminodeClusterSizes
);

public readonly record struct NeuronSeed(
    Vector3 Position,
    Vector3 Normal,
    RegionParameters Parameters
);

/// <summary>
/// Clean geometric abstraction decoupling hand surface representation (Parametric vs. .obj Mesh)
/// from the biophysical SAI population generator and simulation engine.
/// </summary>
public interface IHandSurface
{
    List<NeuronSeed> SampleNeuronSeeds(Random rng, float densityScale = 1.0f);
    (Vector3 Position, Vector3 Normal) ProjectToSurface(Vector3 point, Vector3 hintNormal);
}

public static class PhysiologicalHandProfiles
{
    // Stepped physiological parameters matching human microneurography gradients
    public static RegionParameters GetParameters(HandZone zone) => zone switch
    {
        HandZone.ThumbDistalPad or HandZone.IndexDistalPad or HandZone.MiddleDistalPad
            or HandZone.RingDistalPad or HandZone.PinkyDistalPad =>
            new RegionParameters(zone, DensityUnitsPerCm2: 85f, ArborRadiusMm: 1.25f, SkinBlurSigmaMm: 1.2f,
                HeminodeClusterSizes: new[] { 10, 7, 5, 2 }),

        HandZone.IndexMiddle or HandZone.MiddleMiddle or HandZone.RingMiddle or HandZone.PinkyMiddle =>
            new RegionParameters(zone, DensityUnitsPerCm2: 40f, ArborRadiusMm: 1.85f, SkinBlurSigmaMm: 1.7f,
                HeminodeClusterSizes: new[] { 8, 6, 4, 2 }),

        HandZone.ThumbProximal or HandZone.IndexProximal or HandZone.MiddleProximal
            or HandZone.RingProximal or HandZone.PinkyProximal =>
            new RegionParameters(zone, DensityUnitsPerCm2: 30f, ArborRadiusMm: 2.20f, SkinBlurSigmaMm: 2.0f,
                HeminodeClusterSizes: new[] { 7, 5, 4, 2 }),

        HandZone.PalmDistal or HandZone.PalmThenar or HandZone.PalmHypothenar =>
            new RegionParameters(zone, DensityUnitsPerCm2: 14f, ArborRadiusMm: 3.10f, SkinBlurSigmaMm: 2.8f,
                HeminodeClusterSizes: new[] { 6, 4, 3, 2 }),

        HandZone.PalmCentral =>
            new RegionParameters(zone, DensityUnitsPerCm2: 9f, ArborRadiusMm: 3.80f, SkinBlurSigmaMm: 3.5f,
                HeminodeClusterSizes: new[] { 5, 4, 3, 2 }),

        _ => throw new ArgumentOutOfRangeException(nameof(zone))
    };
}
