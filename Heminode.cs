namespace TactileSim;

/// <summary>
/// Represents a myelinated sub-branch endpoint (spike-initiation zone).
/// </summary>
public struct Heminode
{
    public float Voltage;               // mV (rest ~ -70)
    public float Threshold;             // mV (~ -55)
    public float RefractoryTimer;       // ms
    public float PendingResetDelay;     // ms (-1 if no antidromic spike incoming)
    public float AccumulatedCurrent;    // pA
    public float BranchDelayToTrunk;    // ms
}
