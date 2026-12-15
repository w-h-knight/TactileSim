# TactileSim Workspace Rules

C# (`.NET 10.0`, `ImplicitUsings` + `Nullable` enabled) 3D biophysical somatosensory simulation. See `ARCHITECTURE.md` for full module details and signal-flow diagrams.

## Build & Verification
- Build in Release mode and run all 5 scenarios in `Program.cs` after biophysical or integration changes:
  - `dotnet build -c Release`
  - `dotnet run -c Release`
- If running in a restricted sandbox without registry/user-profile access, set `DOTNET_CLI_TELEMETRY_OPTOUT=1`, `DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1`, redirect `DOTNET_CLI_HOME` to a writable scratch folder, and build with `--no-restore -m:1`.

## Anatomical & Coordinate Invariants
- **Units:** Spatial coordinates, radii, and skin blur sigmas are in **millimeters (`mm`)**; simulation time and `dt` (`0.1 ms`) are in **milliseconds (`ms`)**; peripheral nerve trunk lengths and conduction velocities use **meters (`m`)** and **`m/s`**.
- **Right-Hand Frame:** Wrist portal plane sits at `Y = 0`; digits extend distally along `+Y`; palmar skin faces `+Z`; dorsal skin faces `-Z`.
- **Extra-Osseous Nerve Routing:** Never draw straight point-to-point axons through bone (`Z ≈ 0`). Reuse `ArborFactory.BuildExtraOsseousNerveSpline` for all superficial/subcutaneous nerve paths into wrist portals (Median Carpal Tunnel, palmar Ulnar Guyon's Canal, Dorsal Ulnar Cutaneous portal over the ulnar styloid, and Radial Anatomical Snuffbox).
- **Anatomical Mapping:** Use `PeripheralNerve.MapAnatomyToNerveAndDrg(zone, center)` to assign every `ISensoryAfferent` to one `PeripheralNerveType` and one home `DrgLevel` (`C6`–`T1`).

## Simulation & Code Conventions
- **Unified Afferent Contract:** All receptor classes must implement `ISensoryAfferent` (`SensoryAfferent.cs`) and assign globally unique `Id` values when registered into `DorsalRootGanglion` (e.g., offset hair neuron IDs by `saiNeurons.Count`).
- **Shared Hair Follicles:** In dorsal scenarios, call `HairFollicleArborFactory.UpdateFollicleMechanics(follicles, t, dt, stimulus, velocity)` once per step *before* stepping `HairFollicleNeuron` instances in parallel via `Step(t, dt, follicles)`.
- **Hair Subtype Rules:** `HairReceptorSubtype.CLtmr` skips `HairFollicleType.Terminal` follicles and tunes to slow gentle deflection; `AdeltaDHair` is directionally gated against `HairGrainDirection`; `AbetaFieldLtmr` requires multi-follicle summation above its subtractive gating floor (`14.0 pA`).
- **LIF Calibration Baseline:** Both `SaiSensoryNeuron` and `HairFollicleNeuron` use `VRest = -70 mV`, `VReset = -75 mV`, `VThreshold = -55 mV`, and `leak = 0.5 nS` (steady-state firing floor `= 7.5 pA`). Scale transduction currents in `pA` accordingly when implementing `ReceptorStubs.cs`.
- **Tissue Depth, Kinematics & ROM Limits:** Pull regional `SkinBlurSigmaMm` from `PhysiologicalHandProfiles.GetParameters(zone)`. Keep all joint angles clamped to `JointRomLimits` via `HandJoint.SetAngles` / `HandKinematics` (collateral-ligament abduction narrowing, zero impossible hyperextension). Use `ISkeletalRegion` / `IMusculatureRegion` (`MusculoskeletalInterfaces.cs`) and `TissueField` so new body regions (foot, forearm, leg) share the same Hill-type and continuum tissue contracts.

