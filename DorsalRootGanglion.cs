using System;
using System.Collections.Generic;
using System.Numerics;

namespace TactileSim;

/// <summary>
/// Models a single Dorsal Root Ganglion compartment (e.g., C6, C7, C8, or T1).
/// Tracks pseudounipolar neuron somata wrapped in Satellite Glial Cells (SGCs),
/// non-synaptic extracellular K+ / paracrine crosstalk across the ganglion,
/// and T-junction spike filtering prior to spinal cord dorsal horn entry.
/// </summary>
public class DorsalRootGanglion
{
    public DrgLevel Level { get; }

    private sealed class SomaCompartment
    {
        public ISensoryAfferent Afferent = null!;
        public Vector3 SomaPositionMm;
        public DrgTJunction TJunction;
        public float LocalExtracellularPotassiumMm; // Baseline ~ 3.5 mM; rises with rapid firing
        public float SgcGlialActivation;            // 0.0 -> 1.0 (Satellite Glial Cell paracrine state)
    }

    private readonly Dictionary<int, SomaCompartment> _somata = new();
    private readonly List<SomaCompartment> _somaList = new();
    private readonly Random _rng;

    public float GanglionInflammation { get; set; } = 0.0f; // 0.0 (healthy) -> 1.0 (radiculopathy / DRG irritation)
    public int TotalIncomingSpikes { get; private set; }
    public int TotalFilteredOutSpikes { get; private set; }
    public int TotalCentralSpikesEmitted { get; private set; }

    public DorsalRootGanglion(DrgLevel level, int seed = 707)
    {
        Level = level;
        _rng = new Random(seed);
    }

    public int NeuronCount => _somaList.Count;

    public void RegisterNeuron(ISensoryAfferent afferent)
    {
        // Place soma in an oval DRG shell (~8 mm long x 4 mm wide) concentrated near the outer cellular rim
        float u = (float)_rng.NextDouble() * 2f - 1f;
        float theta = (float)(_rng.NextDouble() * 2.0 * Math.PI);
        float rimRadius = 1.4f + (float)_rng.NextDouble() * 0.6f;

        var pos = new Vector3(
            u * 4.0f,
            rimRadius * MathF.Cos(theta),
            rimRadius * MathF.Sin(theta));

        var comp = new SomaCompartment
        {
            Afferent = afferent,
            SomaPositionMm = pos,
            // Axon length set to ~0.0 m inside TJunction because PeripheralNerve + BrachialPlexus already accounted for travel time
            TJunction = DrgTJunction.CreateDefault(afferent.FiberType, axonLengthMeters: 0.0f),
            LocalExtracellularPotassiumMm = 3.5f,
            SgcGlialActivation = 0f
        };

        _somata[afferent.Id] = comp;
        _somaList.Add(comp);
    }

    /// <summary>
    /// Advances ganglion-wide Satellite Glial Cell (SGC) buffering and extracellular K+ clearance.
    /// </summary>
    public void StepGanglionEnvironment(float dt)
    {
        float kClearanceRate = 0.02f * (1f - GanglionInflammation * 0.5f);
        for (int i = 0; i < _somaList.Count; i++)
        {
            var s = _somaList[i];
            s.LocalExtracellularPotassiumMm += (3.5f - s.LocalExtracellularPotassiumMm) * kClearanceRate * dt;
            s.SgcGlialActivation *= MathF.Exp(-dt / 150.0f);
        }
    }

    /// <summary>
    /// Receives an action potential arriving from the Brachial Plexus, updates local SGC/K+ microenvironment,
    /// and tests whether the spike passes the T-junction into the CNS dorsal horn.
    /// </summary>
    public void ReceiveIncomingSpike(int neuronId, float drgArrivalTimeMs)
    {
        if (!_somata.TryGetValue(neuronId, out var comp))
            return;

        TotalIncomingSpikes++;

        // Activity-dependent K+ efflux & Satellite Glial Cell (SGC) activation
        comp.LocalExtracellularPotassiumMm = MathF.Min(12.0f, comp.LocalExtracellularPotassiumMm + 0.12f);
        comp.SgcGlialActivation = MathF.Min(1.0f, comp.SgcGlialActivation + 0.08f);

        // Ganglion inflammation + elevated K+/SGC crosstalk lowers the T-junction filter barrier
        float kCrosstalkSensitization = MathF.Max(0f, (comp.LocalExtracellularPotassiumMm - 4.5f) * 0.12f);
        float totalSensitization = Math.Clamp(GanglionInflammation + kCrosstalkSensitization, 0f, 1.0f);

        float? centralArrival = comp.TJunction.ProcessPeripheralSpike(drgArrivalTimeMs, totalSensitization);
        if (centralArrival.HasValue)
        {
            TotalCentralSpikesEmitted++;
            comp.Afferent.CentralSpikeTimes.Add(centralArrival.Value);
        }
        else
        {
            TotalFilteredOutSpikes++;
        }
    }
}
