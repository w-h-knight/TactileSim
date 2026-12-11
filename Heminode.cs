using System.Numerics;

namespace TactileSim;

/// <summary>
/// Represents a single spike-initiation zone (heminode) at the distal termination of a myelinated
/// sub-branch, where unmyelinated terminal neurites converge and trigger action potentials.
/// </summary>
public struct Heminode
{
    public Vector3 Position;            // 3D sub-epidermal coordinate (~0.35 mm beneath skin surface)
    public float Voltage;               // Membrane potential in mV (rest ~ -70 mV)
    public float Threshold;             // Action potential threshold in mV (~ -55 mV)
    public float RefractoryTimer;       // Remaining absolute refractory period in ms
    public float PendingResetDelay;     // Countdown (ms) for incoming antidromic spike reset (-1 if none)
    public float AccumulatedCurrent;    // Summed attenuated generator current from child Merkel complexes (pA)
    public float BranchDelayToTrunk;    // Conduction delay (ms) along myelinated sub-branch to main A-beta trunk
}
