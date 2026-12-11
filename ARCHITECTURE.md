# TactileSim Architecture

`TactileSim` is a data-oriented biophysical simulation of the human peripheral somatosensory system in C# (.NET 8+), modeling mechanical transduction from the 3D skin surface of the right hand through peripheral nerve fascicles, the brachial plexus, and dorsal root ganglia (DRGs) into the central nervous system (CNS).

## End-to-End Signal Pipeline

```
[3D Skin Surface (Palmar & Dorsal Right Hand)]
      │  ParametricHandSurface / IHandSurface (6x Poisson-disk saturation)
      ▼
[Merkel Cell–Neurite Complexes & Asymmetric Multi-Heminodes]
      │  Piezo2 dynamic velocity + Merkel Ca2+ stochastic vesicle release + antidromic reset
      ▼
[Peripheral Nerves: Median, Ulnar, Radial]
      │  Data-driven NerveConfig -> Fascicles (ephaptic decay) -> FocalCompressionZones
      ▼
[Brachial Plexus]
      │  Sorts bundled peripheral axons into single home spinal levels (C6, C7, C8, T1)
      ▼
[Dorsal Root Ganglia (DRG: C6, C7, C8, T1)]
      │  Satellite Glial Cell (SGC) / extracellular K+ crosstalk -> DrgTJunction low-pass filter
      ▼
[Central Nervous System (Spinal Cord Dorsal Horn)]
```

---

## Repository File Map

### 1. Skin & Peripheral Receptor Layer
* **`MerkelComplex.cs`**: Value-type struct representing a single Merkel cell and its paired tactile meniscus in 3D space (`Position`, `Normal`, `Attenuation`), tracking fast-inactivating neurite `Piezo2` kinetics and Merkel cell calcium/vesicle pools.
* **`Heminode.cs`**: Value-type struct representing a spike-initiation zone (`Voltage`, `Threshold`, `RefractoryTimer`, `PendingResetDelay`) where unmyelinated branches converge onto the first myelinated segment.
* **`SaiSensoryNeuron.cs`**: Core biophysical simulation class implementing `ISensoryAfferent` for Slowly Adapting Type I (SAI) neurons, integrating local complex currents across asymmetric heminodes with antidromic spike resetting.
* **`SensoryAfferent.cs`**: Defines the unified `ISensoryAfferent` interface, `AxonFiberType` (`ABeta`, `ADelta`, `C`), `SensoryModality`, `SkinStimulusSample`, and the biophysical `DrgTJunction` low-pass filter.
* **`ReceptorStubs.cs`**: Stub implementations of `ISensoryAfferent` ready for future expansion (`FaiMeissnerNeuron`, `FaiiPacinianNeuron`, `SaiiRuffiniNeuron`, `HairFollicleNeuron`, `ThermoreceptorNeuron`, and `NociceptorNeuron`).

### 2. 3D Hand Anatomy & Population Generation
* **`HandAnatomy.cs`**: Defines the 20 anatomical `HandZone` regions (18 palmar glabrous zones + `DorsalFingers` and `DorsalHand`), `PhysiologicalHandProfiles` (stepped densities, arbor radii, skin blur, and dorsal touch-dome flags), and the `IHandSurface` geometric abstraction.
* **`ParametricHandSurface.cs`**: Implements `IHandSurface` using a continuous 360° 3D right-hand manifold (with palmar cupping, thenar/hypothenar pads, dorsal arch, and nail-bed exclusion) accelerated by an O(1) `SpatialHash2D` grid.
* **`ArborFactory.cs`**: Procedurally constructs full-hand SAI populations (~5,300+ neurons, ~110,000+ Merkel complexes) by projecting scattered sub-clusters onto the 3D surface and computing cable attenuation and bounding spheres.

### 3. Peripheral Nerve, Plexus & DRG Routing Layer
* **`Fascicle.cs`**: Models perineurium-bound nerve fascicles, cross-sectional axon coordinates (`RadialOffsetMm`, `AngleRadians`), and exponential ephaptic field decay between tightly packed fibers.
* **`PeripheralNerve.cs`**: Data-driven nerve trunk (`Median`, `Ulnar`, `Radial`) configured via `NerveConfig`, featuring anatomical dermatome/nerve routing (`MapAnatomyToNerveAndDrg`) and `FocalCompressionZone` modeling (e.g., Carpal Tunnel entrapment).
* **`BrachialPlexus.cs`**: Anatomical sorting hub that routes bundled peripheral axons from the Median, Ulnar, and Radial nerves to their single home DRG spinal level (`C6`, `C7`, `C8`, or `T1`).
* **`DorsalRootGanglion.cs`**: Models individual DRG compartments (`C6`–`T1`), tracking soma placement, Satellite Glial Cell (SGC) buffering, extracellular $	ext{K}^+$ accumulation, and T-junction filtering into the CNS.

### 4. Execution & Visualization
* **`HandVisualizer.cs`**: Generates a self-contained, interactive 3D WebGL/Plotly HTML visualization (`right_hand_3d_map.html`) displaying the Merkel receptor cloud and zone-colored SAI arbors.
* **`Program.cs`**: Entry point orchestrating 3D hand generation, nerve/plexus/DRG routing, HTML visualization export, and a parallelized multi-finger probe simulation.
