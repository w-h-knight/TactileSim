using System.Numerics;

namespace TactileSim;

/// <summary>
/// Represents an individual Merkel cell and its paired tactile meniscus (neurite disc)
/// mapped onto a 3D skin surface.
/// </summary>
public struct MerkelComplex
{
    public int HeminodeIndex;
    public Vector3 Position;            // 3D skin coordinates (mm)
    public Vector3 Normal;              // Outward unit normal at this skin point
    public float Attenuation;           // Precomputed exp(-pathLength / lambda)

    // Dynamic state (Neurite Piezo2)
    public float PiezoOpenFraction;

    // Static state (Merkel Cell + Synapse)
    public float MerkelVoltage;         // mV (rest ~ -70)
    public float Calcium;               // uM
    public float VesiclePool;           // Normalized 0.0 -> 1.0
    public float SynapticConductance;   // nS
    public float LastPressure;
}
