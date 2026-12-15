# TactileSim Architecture & Roadmap

`TactileSim` is a data-oriented biophysical simulation engine in C# (.NET 8+/10) modeling human somatosensory transduction from 3D skin mechanoreceptors through multi-heminode arbors, extra-osseous peripheral nerve fascicles, the brachial plexus, and dorsal root ganglia (DRGs) into the central nervous system (CNS).

---

## 1. End-to-End Biophysical Pipeline

```
[ 3D Physical Stimulus Field: Stimuli3D.cs ]
       │  (Indentation depth, velocity, tangential shear, hair deflection, temperature, chemical stress)
       ▼
[ 360° 3D Right Hand Manifold: HandAnatomy.cs & ParametricHandSurface.cs ]
       │  (Palmar stepped densities + hemispherical fingertip caps + dorsal hairy touch domes)
       ▼
[ Multi-Heminode Arbor & Receptor Layer: ArborFactory.cs, MerkelComplex.cs, Heminode.cs ]
       │  (Neurite Piezo2 + Merkel Ca2+/vesicle release -> Unmyelinated cable attenuation -> Asymmetric Heminodes)
       │  (Antidromic spike resetting across sibling heminodes + extra-osseous digital nerve splines)
       ▼
[ Peripheral Nerve Trunks & Fascicles: PeripheralNerve.cs & Fascicle.cs ]
       │  (Median, Ulnar, Radial trunks; cross-sectional fascicle geometry; ephaptic coupling; FocalCompressionZone)
       ▼
[ Brachial Plexus Sorting Hub: BrachialPlexus.cs ]
       │  (Routes bundled peripheral axons to their single home spinal level: C6, C7, C8, or T1)
       ▼
[ Dorsal Root Ganglia & T-Junction Filtering: DorsalRootGanglion.cs & SensoryAfferent.cs ]
       │  (SGC paracrine & extracellular K+ crosstalk + frequency-dependent T-junction low-pass filtering)
       ▼
[ Central Nervous System (CNS) Dorsal Horn Spike Trains ]
```

---

## 2. Repository File Map

### Core Biophysical Engine & Afferents
* **`SensoryAfferent.cs`**: Unified `ISensoryAfferent` interface, `SkinStimulusSample` 3D query struct, `AxonFiberType` (`ABeta`, `ADelta`, `C`), and `DrgTJunction` low-pass filter.
* **`MerkelComplex.cs`**: Leaf-node struct holding 3D surface position/normal, unmyelinated cable attenuation, fast-inactivating neurite `Piezo2` state, and Merkel cell `Calcium` / `VesiclePool` state.
* **`Heminode.cs`**: Spike-initiation struct (`Leaky Integrate-and-Fire`) at the distal end of each myelinated sub-branch with antidromic reset tracking.
* **`SaiSensoryNeuron.cs`**: Slowly Adapting Type I (SAI) multi-heminode neuron implementation with explicit 3D polyline geometry (`UnmyelinatedNeuritePaths`, `MyelinatedSubBranches`, `MainAxonTrunkPath`).
* **`ReceptorStubs.cs`**: Stubbed `ISensoryAfferent` classes ready for implementation:
  * `FaiMeissnerNeuron` (RAI light flutter & micro-slip, glabrous skin)
  * `FaiiPacinianNeuron` (RAII high-frequency vibration, 100–400 Hz)
  * `SaiiRuffiniNeuron` (SAII tangential skin stretch & shear)
  * `HairFollicleNeuron` (Aβ RA / Aδ D-hair / C-LTMR hair deflection)
  * `ThermoreceptorNeuron` (TRPM8 cold Aδ & TRPV1–4 warmth C-fibers)
  * `NociceptorNeuron` (Aδ fast mechanical/thermal pain & C polymodal pain)

### 3D Hand Anatomy, Arbor Routing & Stimuli
* **`HandAnatomy.cs`**: 20 anatomical `HandZone` regions, `RegionParameters` (density, arbor radius, complex counts, `SkinBlurSigmaMm`, `IsTouchDome`), and `IHandSurface` abstraction.
* **`ParametricHandSurface.cs`**: 360° parametric right hand with smooth palmar/dorsal contours, hemispherical fingertip/thumb caps, dorsal fingernail bed exclusions, and 3D spatial-hash Poisson-disk sampling.
* **`ArborFactory.cs`**: Builds ~4,800–5,300 SAI arbors (~105,000+ complexes) with asymmetric heminode clusters and multi-segment extra-osseous nerve splines hugging digital neurovascular bundles and inter-metacarpal soft-tissue planes.
* **`Stimuli3D.cs`**: Pluggable 3D physical contact & stimulus engine supporting:
  * Regional `SkinBlurSigmaMm` mechanical low-pass filtering (thick palm/dorsal skin vs. crisp fingertips)
  * 3D Multi-Finger Static & S-Curve Ramp Probes
  * 3D Cylinder Grasp (palmar + finger wrap contact)
  * Sliding Sinusoidal Texture Gratings (phase-locked micro-texture & slip)
  * Dorsal Brush / Airflow Sweep (tangential shear & hair deflection)

### Peripheral Nerves, Plexus & DRG Compartments
* **`Fascicle.cs`**: Perineurium-bound nerve fascicles with cross-sectional polar coordinates (`RadialOffsetMm`, `AngleRadians`), conduction velocity jitter, and exponential ephaptic coupling weights.
* **`PeripheralNerve.cs`**: Data-driven `Median`, `Ulnar`, and `Radial` nerve trunks (`NerveConfig`), dermatome/territory routing (`MapAnatomyToNerveAndDrg`), and `FocalCompressionZone` (e.g., Carpal Tunnel entrapment).
* **`BrachialPlexus.cs`**: Sorts mixed peripheral nerve axons into their home `C6`, `C7`, `C8`, or `T1` DRG compartments.
* **`DorsalRootGanglion.cs`**: Models `C6`–`T1` DRG compartments with oval rim soma placement, Satellite Glial Cell (SGC) buffering, activity-dependent extracellular $	ext{K}^+$ crosstalk, and T-junction filtering.

### Entry Point & Visualization
* **`Program.cs`**: Simulation harness running 3D hand generation, nerve/DRG routing, and multi-scenario 3D touch experiments.
* **`HandVisualizer.cs`**: Generates an interactive WebGL/Plotly HTML viewer (`right_hand_3d_map.html`) with layer toggles and a single-neuron 3D arbor inspector.

---

## 3. Development Roadmap & Future Milestones

### Milestone 1: Complete Somatosensory Receptor Suite (`ReceptorStubs.cs`)
Implement full biophysical transduction models and `ArborFactory` builders for all stubbed modalities:
1. **`FaiMeissnerNeuron` (Meissner Corpuscles):** Glabrous-only dermal papillae clusters (~10–30 corpuscles/axon) with band-pass velocity filtering (10–50 Hz) for flutter and micro-slip.
2. **`SaiiRuffiniNeuron` (Ruffini Endings):** Deep dermal/capsule spindle receptors driven by `SkinStimulusSample.TangentialShear` to encode skin stretch direction and joint posture.
3. **`FaiiPacinianNeuron` (Pacinian Corpuscles):** Deep lamellar high-pass acceleration filters ($\lvert d^2P/dt^2 vert$, 100–400 Hz) with wide receptive fields across fingers and palm.
4. **`HairFollicleNeuron`:** Dorsal hairy-skin lanceolate and circumferential endings driven by `HairDeflection` vectors.
5. **`ThermoreceptorNeuron` & `NociceptorNeuron`:** TRP-channel temperature curves (TRPM8 / TRPV1) and high-threshold mechanical/chemical pain fibers feeding into mixed-modality nerve fascicles (enabling cross-modality ephaptic coupling and DRG crosstalk).

### Milestone 2: Musculoskeletal & Deep-Tissue Anatomy (`Skeleton`, `Tendons`, `Ligaments`, `Muscles`)
Add an internal musculoskeletal layer beneath `IHandSurface` to drive proprioception and realistic joint kinematics:
1. **Articulated Bone Rig (`Carpals`, `Metacarpals`, `Phalanges`):** Kinematic joint chains (`CMC`, `MCP`, `PIP`, `DIP`) enabling dynamic finger flexion/extension and enforcing hard collision boundaries for extra-osseous nerve splines.
2. **Muscles & Tendons (`MuscleSpindle` & `GolgiTendonOrgan`):** Intrinsic hand muscles (thenar, hypothenar, lumbricals, interossei) and extrinsic flexor/extensor tendons wired with Group Ia, Ib, and II proprioceptive afferents measuring muscle stretch velocity and contractile tension.
3. **Joint Capsules & Ligaments:** Collateral ligaments and volar plates wired with Ruffini-like, Pacinian-like, and Golgi-like joint receptors reporting extreme joint angles and triggering protective ligament-muscular reflexes.

### Milestone 3: High-Performance Native 3D Engine & Interactive UI
Migrate visualization from static browser Plotly HTML exports to a real-time native 3D engine capable of rendering tens of thousands of simultaneous nerve splines, bones/muscles, and live spike propagation:
* **Candidate Platforms:**
  * **Option A — Native C# (`Silk.NET` + OpenGL/Vulkan + `ImGui.NET`):** Zero engine overhead, direct zero-copy memory access to `SaiSensoryNeuron[]` and `Fascicle` buffers, capable of 120 FPS rendering of all 100,000+ receptors and live action-potential pulses traveling up the nerves.
  * **Option B — `Godot 4 (C#)` or `Unity`:** Built-in 3D physics colliders (for grasping arbitrary 3D meshes), shader graphs, and UI panels while referencing `TactileSim.Core` directly as a .NET class library.
