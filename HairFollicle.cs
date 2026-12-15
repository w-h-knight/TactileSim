using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

public enum HairFollicleType
{
    Vellus,         // Fine, unpigmented, shallow bulb (~0.65 mm depth), <0.03 mm shaft diameter
    Intermediate,   // Transitional shaft (~1.5 mm depth), 0.03 - 0.06 mm shaft diameter
    Terminal        // Coarse, pigmented, deep bulb (~3.2 mm depth), >0.06 mm shaft diameter
}

public readonly record struct HairProfileConfig(
    string ProfileName,
    float TerminalFraction,     // Fraction of dorsal follicles converted to terminal hairs (e.g., 0.50 male vs 0.05 female)
    float IntermediateFraction  // Fraction of transitional intermediate hairs
)
{
    public static HairProfileConfig AdultMaleDefault => new("Adult Male Dorsal Hand", TerminalFraction: 0.50f, IntermediateFraction: 0.20f);
    public static HairProfileConfig AdultFemaleDefault => new("Adult Female Dorsal Hand", TerminalFraction: 0.05f, IntermediateFraction: 0.12f);
}

/// <summary>
/// Represents a single anatomical hair follicle on non-glabrous (hairy) skin.
/// Unlike Merkel complexes (exclusive to one SAI neuron), a single HairFollicle acts as a shared
/// mechanical hub innervated simultaneously by A-beta RA lanceolate, A-delta directional, C-LTMR,
/// and wide-field A-beta Field-LTMR circumferential arbors.
/// </summary>
public struct HairFollicle
{
    public int Id;
    public HandZone Zone;
    public HairFollicleType FollicleType;
    public Vector3 SurfaceExitPosition; // Where the hair shaft exits the epidermis (mm)
    public Vector3 SurfaceNormal;       // Outward skin normal
    public Vector3 HairGrainDirection;  // Natural distal/ulnar lay direction of the hair shaft
    public float BulbDepthMm;           // 0.65 mm (Vellus) to 3.2 mm (Terminal)
    public float BulgeDepthMm;          // ~0.45 - 0.65 mm (location of lanceolate & circumferential endings)
    public float ShaftLeverStiffness;   // Mechanical gain converting tangential brush into follicular torque

    // Dynamic follicular mechanical state updated once per simulation step
    public Vector2 DeflectionAngleRad;  // Current 2D deflection vector in local tangent frame
    public float DeflectionSpeed;       // Magnitude of angular deflection velocity (rad/ms)
    public float DirectionalAlignment;  // +1.0 = brushed against grain (max A-delta D-hair response), -1.0 = with grain
    public float SkinDimpleIndentation; // Local vertical skin indentation around the follicle mouth (mm)
    public float LastSurfacePressure;   // Previous step surface pressure for indentation rate calculation
}

/// <summary>
/// Generates human vellus, intermediate, and terminal hair follicles across dorsal hand and finger zones.
/// Total follicle count is sex-invariant (~18-28 follicles/cm^2), while androgenization sets the terminal/vellus ratio.
/// </summary>
public static class HairFollicleFactory
{
    public static List<HairFollicle> BuildDorsalFollicles(
        IHandSurface handSurface,
        HairProfileConfig profile,
        float densityScale = 1.0f,
        int seed = 314)
    {
        var rng = new Random(seed);
        var follicles = new List<HairFollicle>();

        // Sample dorsal surface anchors by scaling dorsal SAI touch-dome seeds (~3.2x more follicles than touch domes)
        var baseSeeds = handSurface.SampleNeuronSeeds(rng, densityScale * 3.2f);
        int nextId = 0;

        for (int i = 0; i < baseSeeds.Count; i++)
        {
            var s = baseSeeds[i];
            if (s.Params.Zone != HandZone.DorsalHand && s.Params.Zone != HandZone.DorsalFingers)
                continue;

            float roll = rng.NextSingle();
            HairFollicleType type;
            float bulbDepth;
            float leverStiffness;

            if (roll < profile.TerminalFraction)
            {
                type = HairFollicleType.Terminal;
                bulbDepth = 2.8f + rng.NextSingle() * 0.8f;
                leverStiffness = 1.65f; // Long, stiff shaft acts as a high-gain mechanical lever
            }
            else if (roll < profile.TerminalFraction + profile.IntermediateFraction)
            {
                type = HairFollicleType.Intermediate;
                bulbDepth = 1.3f + rng.NextSingle() * 0.5f;
                leverStiffness = 1.15f;
            }
            else
            {
                type = HairFollicleType.Vellus;
                bulbDepth = 0.55f + rng.NextSingle() * 0.20f;
                leverStiffness = 0.65f; // Short, fine vellus hair relies more on skin dimpling & field summation
            }

            // Natural human dorsal hair grain points distally (+Y) and slightly ulnarly (-X)
            Vector3 rawGrain = Vector3.Normalize(new Vector3(-0.32f, 0.92f, 0.0f));
            Vector3 tangentGrain = Vector3.Normalize(rawGrain - Vector3.Dot(rawGrain, s.Normal) * s.Normal);

            follicles.Add(new HairFollicle
            {
                Id = nextId++,
                Zone = s.Params.Zone,
                FollicleType = type,
                SurfaceExitPosition = s.Position,
                SurfaceNormal = s.Normal,
                HairGrainDirection = tangentGrain,
                BulbDepthMm = bulbDepth,
                BulgeDepthMm = 0.55f,
                ShaftLeverStiffness = leverStiffness
            });
        }

        return follicles;
    }
}
