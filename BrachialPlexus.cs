using System;
using System.Collections.Generic;

namespace TactileSim;

/// <summary>
/// Anatomical sorting hub between peripheral nerves (Median, Ulnar, Radial)
/// and spinal nerve roots / Dorsal Root Ganglia (C6, C7, C8, T1).
/// Re-sorts bundled peripheral axons into their single home DRG level and adds plexus transit latency.
/// </summary>
public class BrachialPlexus
{
    public float PlexusPathLengthMeters { get; } = 0.13f; // ~13 cm across cords, divisions, and trunks

    private readonly Dictionary<DrgLevel, DorsalRootGanglion> _drgs;

    public BrachialPlexus(Dictionary<DrgLevel, DorsalRootGanglion> drgs)
    {
        _drgs = drgs;
    }

    public void RouteSpikesToDrgs(List<PlexusTransitSpike> transitSpikes)
    {
        for (int i = 0; i < transitSpikes.Count; i++)
        {
            var spike = transitSpikes[i];
            float velocity = spike.Afferent.FiberType switch
            {
                AxonFiberType.ABeta => 55.0f,
                AxonFiberType.ADelta => 15.0f,
                AxonFiberType.C => 1.2f,
                _ => 50.0f
            };

            float plexusDelayMs = (PlexusPathLengthMeters / velocity) * 1000.0f;
            float drgArrivalTimeMs = spike.PlexusArrivalTimeMs + plexusDelayMs;

            if (_drgs.TryGetValue(spike.HomeDrg, out var drg))
            {
                drg.ReceiveIncomingSpike(spike.NeuronId, drgArrivalTimeMs);
            }
        }
    }
}
