# TactileSim Architecture

**TactileSim** is a C# (.NET 10) 3D biophysical somatosensory simulation modeling mechanical/hair-follicle skin transduction on a 360° human right hand, spike initiation across multi-branch peripheral arbors, extra-osseous peripheral nerve propagation, brachial plexus sorting, and Dorsal Root Ganglion (DRG) T-junction filtering prior to CNS dorsal horn entry.

- **Repository:** `github.com/w-h-knight/TactileSim`
- **Target Framework:** `.NET 10.0` (`TactileSim.csproj`, solution `TactileSim.slnx`)
- **Primary Dependencies:** .NET BCL (`System.Numerics`), interactive 3D HTML export via CDN Plotly (`plotly-2.32.0.min.js`)

---

## 1. Repository Structure

```text
TactileSim/
├── TactileSim.csproj            # .NET 10 executable project (ImplicitUsings, Nullable enabled)
├── TactileSim.slnx              # Visual Studio / dotnet solution file
├── Program.cs                   # Entry point: builds hand populations, exports HTML, runs Scenarios A–E
│
├── HandAnatomy.cs               # HandZone enum, RegionParameters, IHandSurface, PhysiologicalHandProfiles
├── ParametricHandSurface.cs     # 360° parametric right hand (digits + hemispherical caps + palm/dorsum)
├── TissueMechanics.cs           # Standardized TissueDepthLayer (BasalEpidermis..DeepMusculoskeletal) & attenuation
├── Stimuli3D.cs                 # IStimulus3D, TouchProbe3D, MultiProbeStimulus3D, MovingSweepStimulus3D
├── HandVisualizer.cs            # Exports interactive 3D WebGL/Plotly HTML viewer & per-neuron arbor inspector
│
├── SensoryAfferent.cs           # ISensoryAfferent, AxonFiberType, SensoryModality, SkinStimulusSample, DrgTJunction
├── MerkelComplex.cs             # Individual Merkel cell-neurite disc state (Piezo2 dynamic + Ca2+/vesicle static)
├── Heminode.cs                  # Spike-initiation zone state (LIF membrane, refractory, antidromic reset)
├── SaiSensoryNeuron.cs          # Multi-heminode SAI neuron with explicit 3D neurite, sub-branch & trunk polylines
├── ArborFactory.cs              # Generates hand-wide SAI population & BuildExtraOsseousNerveSpline routing
│
├── HairFollicle.cs              # HairFollicleType, HairProfileConfig, HairFollicle struct, HairFollicleFactory
├── HairFollicleNeuron.cs        # Shared-follicle afferent (AbetaRaLanceolate, AdeltaDHair, CLtmr, AbetaFieldLtmr)
├── HairFollicleArborFactory.cs  # Builds dorsal hair population & UpdateFollicleMechanics shared state updater
├── ReceptorStubs.cs             # Scaffolding for FaiMeissner, FaiiPacinian, SaiiRuffini, Thermo, Nociceptor
│
├── Fascicle.cs                  # Perineurium-bounded fascicle cross-section, base conduction & ephaptic weights
├── PeripheralNerve.cs           # Median/Ulnar/Radial trunks, FocalCompressionZone, dermatome/nerve mapping
├── BrachialPlexus.cs            # Sorts peripheral transit spikes into C6–T1 DRGs with plexus conduction delay
├── DorsalRootGanglion.cs        # Soma compartments, SGC/K+ microenvironment & DrgTJunction CNS spike filtering
│
├── ARCHITECTURE.md              # Living system architecture reference (this file)
└── GEMINI.md                    # Concise workspace rules and invariants for coding agents
```

---

## 2. End-to-End Signal Flow

```text
  [IStimulus3D] (MultiProbeStimulus3D / MovingSweepStimulus3D)
        │
        ├──► [SaiSensoryNeuron] (Glabrous + Dorsal Touch Domes)
        │      MerkelComplex (Piezo2 + Ca2+/vesicle) ─► unmyelinated attenuation ─► Heminode LIF
        │      ─► antidromic sub-branch reset ─► PeripheralSpikeTimes
        │
        └──► [HairFollicleArborFactory.UpdateFollicleMechanics] ─► shared HairFollicle[]
               │
               ▼
             [HairFollicleNeuron] (AbetaRaLanceolate, AdeltaDHair, CLtmr, AbetaFieldLtmr)
               follicle torque/dimple/grain ─► _piezoState * CouplingWeight * CableAttenuation * gain
               ─► LIF membrane ─► PeripheralSpikeTimes
        │
        ▼
  [PeripheralNerve] (Median / Ulnar / Radial; somatotopic Fascicles)
    • Applies FocalCompressionZone slowing/block (e.g., Carpal Tunnel on A-beta fibers)
    • Models intra-fascicular ephaptic cross-excitation when velocityMult < 0.75
        │
        ▼  (PlexusTransitSpike)
  [BrachialPlexus] (~0.13 m cord/division/trunk transit at fiber-specific velocity)
        │
        ▼
  [DorsalRootGanglion] (C6, C7, C8, T1)
    • Tracks Satellite Glial Cell (SGC) activation & extracellular K+ accumulation
    • Evaluates DrgTJunction SK/KCNQ low-pass filtering ─► CentralSpikeTimes (CNS dorsal horn)
```

---

## 3. Core Subsystems

### 3.1 Hand Geometry, Tissue Depth & Stimuli
- **Coordinate System (`ParametricHandSurface.cs`, `HandAnatomy.cs`):** Right hand modeled in millimeters (`mm`) with wrist portal plane at `Y = 0`, fingers extending distally along `+Y`, palmar surface facing `+Z`, and dorsal surface facing `-Z`. Five digits (`Index`, `Middle`, `Ring`, `Pinky`, `Thumb`) use tapered capsule segments with gap-free hemispherical caps.
- **Regional Biophysics (`PhysiologicalHandProfiles`):** Maps 20 `HandZone` regions to receptor density (`82/cm^2` on distal pads down to `5/cm^2` on dorsal hand), mean arbor radius, complex counts, and `SkinBlurSigmaMm` (`1.2 mm` fingertips to `4.2 mm` dorsal hand).
- **Depth Mechanics (`TissueMechanics.cs`):** Defines six `TissueDepthLayer` tiers (`BasalEpidermis` ~0.10 mm down to `DeepMusculoskeletal` ~6.50 mm) with Boussinesq-like static indentation decay (`lambda = 2.8 mm`), deeper dynamic vibration preservation (`lambda = 8.5 mm`), and depth-dependent spatial blur expansion.
- **3D Stimuli (`Stimuli3D.cs`):** `MultiProbeStimulus3D` (cosine-ramped static probes) and `MovingSweepStimulus3D` (time-varying moving brush sweep with optional `DorsalOnly` surface-normal gating).
- **Visualization (`HandVisualizer.cs`):** Exports `right_hand_3d_map.html` containing a downsampled receptor cloud, extra-osseous nerve trunk traces, and a compact JSON lookup (`neuronDb`) for interactive per-neuron arbor inspection.

### 3.2 Glabrous & Touch-Dome SAI Merkel System
- **`ArborFactory.cs` & `SaiSensoryNeuron.cs`:** Each `SaiSensoryNeuron` partitions `MerkelComplex` receptors across 2–6 asymmetric `Heminode` spike-initiation zones.
- **Explicit 3D Polylines:** Stores `UnmyelinatedNeuritePaths` (Merkel cell → sub-epidermal bend → heminode), `MyelinatedSubBranches` (heminode → trunk merge point), and `MainAxonTrunkPath` (`BuildExtraOsseousNerveSpline`).
- **Extra-Osseous Routing:** Digital branches wrap around phalanges to bilateral neurovascular bundles (4/8 o'clock palmar, 2/10 o'clock dorsal) and route through inter-metacarpal channels and superficial palmar/dorsal planes into wrist portals:
  - **Median:** Carpal tunnel (`X ≈ +2 mm, Y = 0, Z ≈ +5.5 mm`)
  - **Ulnar:** Guyon's canal (`X ≈ -22 mm, Y = 0, Z ≈ +5.2 mm`)
  - **Radial:** Anatomical snuffbox (`X ≈ +25 mm, Y = 0, Z ≈ -5.5 mm`)
- **Electrophysiology:** Unmyelinated cable attenuation (`lambda = 1.6 mm`), Piezo2 velocity-gated dynamic current (`iDynamic`), Merkel cell Ca²⁺/vesicle Poisson release (`iStatic`), LIF integration (`VRest = -70 mV`, `MembraneCap = 10 pF`, `LeakCond = 0.5 nS`), and antidromic spike-reset delays across sibling heminodes.

### 3.3 Dorsal Hair Follicle System
- **Shared Mechanical Hubs (`HairFollicle.cs`):** Unlike Merkel complexes (exclusive to one SAI neuron), each `HairFollicle` (`Vellus`, `Intermediate`, or `Terminal`) is a shared hub sampled across dorsal skin (`densityScale * 3.2f`, ~2,300 follicles at scale 1.0). `HairProfileConfig` sets androgenized hair distributions (`AdultMaleDefault`: 50% Terminal / 20% Intermediate / 30% Vellus; `AdultFemaleDefault`: 5% Terminal / 12% Intermediate / 83% Vellus).
- **Mechanical Update (`HairFollicleArborFactory.UpdateFollicleMechanics`):** Evaluates stimulus pressure, indentation rate (`LastSurfacePressure`), shaft lever deflection speed (`DeflectionSpeed * ShaftLeverStiffness`), and cosine alignment against natural distal-ulnar hair grain (`DirectionalAlignment`: `+1` against grain, `-1` with grain) once per step before stepping neurons.
- **Four Overlapping Subtypes (`HairFollicleNeuron.cs`):**
  - `AbetaRaLanceolate` (`ABeta`, 3–12 follicles, `currentGain = 6.8`): High shaft-lever torque sensitivity.
  - `AdeltaDHair` (`ADelta`, 5–20 follicles, `currentGain = 4.0`): Directional against-grain tuning (`0.15` floor with grain).
  - `CLtmr` (`C`, 3–14 vellus/intermediate follicles, `currentGain = 4.2`): Skips `Terminal` hairs; log-normal velocity tuning peaking around `0.035 rad/ms`.
  - `AbetaFieldLtmr` (`ABeta`, 20–80 follicles, `currentGain = 1.85`): Wide circumferential net with `-14.0 pA` subtractive spatial summation floor.
- Implements `ISensoryAfferent` cleanly (explicit `ISensoryAfferent.Step(...)` stub + `Step(timeMs, dt, HairFollicle[])` / `StepFromFollicles(...)`).

### 3.4 Peripheral Nerves, Plexus & DRG
- **Somatotopic Mapping (`PeripheralNerve.MapAnatomyToNerveAndDrg`):** Assigns every afferent from its `HandZone` and 3D `Center` to one peripheral trunk (`Median`, `Ulnar`, `Radial`) and one home spinal level (`C6`, `C7`, `C8`, `T1`).
- **Fascicles & Compression (`Fascicle.cs`, `PeripheralNerve.cs`):** Bundles axons into circular fascicles with uniform-area radial placement and conduction jitter (`ABeta` ~55 m/s, `ADelta` ~15 m/s, `C` ~1.2 m/s). `FocalCompressionZone` slows and blocks large myelinated fibers first (`ABeta` vulnerability `1.0` vs. `ADelta` `0.45` vs. `C` `0.15`) and enables intra-fascicular ephaptic cross-excitation when `velocityMult < 0.75`.
- **Plexus & DRG Filtering (`BrachialPlexus.cs`, `DorsalRootGanglion.cs`, `DrgTJunction`):** Adds 0.13 m plexus transit latency and models per-soma extracellular K⁺ accumulation, SGC activation, and frequency-dependent T-junction low-pass filtering (`ABeta` 350 Hz, `ADelta` 90 Hz, `C` 25 Hz cutoff).

---

## 4. Build, Run & Verification Scenarios

### Build & Run
```powershell
dotnet build -c Release
dotnet run -c Release
```
*(In restricted sandboxes without registry/AppData access, set `DOTNET_CLI_TELEMETRY_OPTOUT=1`, `DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1`, and pass `--no-restore -m:1`.)*

### Built-in Scenarios (`Program.cs`, `dt = 0.1 ms`)
1. **Scenario A:** Healthy Two-Finger Pad Probe (Index + Middle, `480 ms`) — baseline glabrous SAI transmission (`175` peripheral → `175` central spikes).
2. **Scenario B:** Carpal Tunnel Entrapment (`0.75` severity on Median nerve, `480 ms`) — focal conduction slowing/block + ephaptic crosstalk (`175` peripheral → `224` central spikes).
3. **Scenario C:** Adult Male Dorsal Brush Against Hair Grain (`440 ms`) — terminal-rich shaft-lever dominance (`AbetaRaLanceolate`: `98`, `AdeltaDHair`: `122`, `CLtmr`: `51`, `AbetaFieldLtmr`: `48`).
4. **Scenario D:** Adult Female Dorsal Brush Against Hair Grain (`440 ms`) — vellus-rich C-LTMR dominance (`AbetaRaLanceolate`: `28`, `AdeltaDHair`: `63`, `CLtmr`: `119`, `AbetaFieldLtmr`: `22`) with C-fiber T-junction filtering (`23` filtered).
5. **Scenario E:** Adult Female Dorsal Brush With Hair Grain (`440 ms`) — selective silencing of `AdeltaDHair` (`0` spikes vs. `63` against grain) while non-directional subtypes remain invariant.

---

## 5. Development Roadmap

1. **Complete Remaining Receptor Stubs (`ReceptorStubs.cs`):** Implement full biophysical transduction and 3D arbor routing for `FaiMeissnerNeuron` (10–50 Hz band-pass/micro-slip), `SaiiRuffiniNeuron` (directional tangential stretch), `FaiiPacinianNeuron` (100–400+ Hz fluid-lamellar acceleration), `ThermoreceptorNeuron` (TRPM8 cold / TRPV warmth with depth thermal lag), and `NociceptorNeuron` (Aδ/C mechanical/thermal/chemical thresholds + inflammatory T-junction sensitization).
2. **Add Musculoskeletal Structures:** Model 3D bones (metacarpals, phalanges, joints), tendons, ligaments, and muscles (`TissueDepthLayer.DeepMusculoskeletal`) to support muscle spindles, Golgi tendon organs, and joint capsule proprioceptors.
3. **Native Real-Time 3D Viewer:** Replace static Plotly HTML export (`HandVisualizer.cs`) with a real-time C# 3D engine (e.g., Silk.NET + OpenGL + ImGui.NET or Godot 4) for interactive full-hand nerve splines and live spike propagation.