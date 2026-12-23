---
name: testing-issues
description: Running list of issues found while play-testing the VR Electronics Lab
type: project
---

# Play-test issue list

Context: full-system Play-mode test started 2026-12-06.
Rule: collect findings while Play mode is running; fix only after exiting Play mode.

## Open

### T-01 — LED current ratings are tiered by Vf, not per colour
- `LEDComponent.maxSafeCurrent` is 30 mA in the prefab.
- Shop spawn (`SetValue`) picks a bucket: 1.8–2.2 V → 30 mA; 3.0–3.6 V → 25 mA; anything else → 50 mA.
- Result: Red/Orange/Yellow = 30 mA; Green/White/Blue/UV = 25 mA; Infrared (1.2 V) falls into the 50 mA fallback, which is not a real IR rating.
- Agreed direction: replace the Vf buckets with an explicit per-colour rating table.
- Status: open.

### T-02 — Scene-placed LEDs do not re-tier
- `Start()` reads `maxSafeCurrent` but never recalculates it. Only `SetValue` re-buckets.
- A prefab duplicated in the scene and given Vf 3.2 keeps 30 mA, while a shop-spawned 3.2 V LED gets 25 mA.
- Fix direction: one shared rating lookup (colour/Vf → Imax) called from both `Start` and `SetValue`.
- Status: open.

### T-03 — All LEDs share the same V–I slope
- `onResistance = 10 Ω` for every LED.
- `ledResistance = Vf / Imax` is calculated in `Start`/`SetValue` but never used in `Simulate`/`Stamp`.
- Effect: LEDs differ only by `forwardVoltage` and the blow threshold, not by slope.
- Fix direction: either use `ledResistance` as the ON resistance, or remove the dead field and document the fixed 10 Ω choice.
- Status: open.

### T-04 — CircuitAutoTest auto-runs in `Lab.unity`
- `autoRunOnStart: 1` builds a test circuit on the breadboard every time Play starts, which can interfere with manual testing.
- Fix direction: set `autoRunOnStart: 0` in `Lab.unity`, or move the harness to a separate test scene.
- Status: open.

### T-06 — Capacitor visuals + failure not yet verified in Play mode
- Charging/discharging was verified numerically against the solver stamp, not inside Unity.
- On-component visuals implemented: additive ring band around the can (cyan charging, amber discharging, soft blue holding stored charge, flat ring full-scale = 10 V), red pulse + vent smoke when stressed, burst mesh/smoke/sparks/flash/sound when failed.
- Failure model: rated 25 V; overvoltage stress builds at `(V/25 - 1)` per second (50 V fails in ~1 s, 100 V in ~0.33 s); reverse polarity starts past -1 V and builds at `0.25/s per extra volt` (5 V reversed fails in ~1 s). Fails open.
- Check charge: 5 V → 220 Ω → 1 mF should reach ~63% at 0.22 s and ~99% at ~1.1 s; ring should fill to half; unplug and confirm ring holds the charge; discharge and confirm amber drain.
- Check failure: 50 V across a 25 V capacitor should swell/vent and burst in ~1 s; reverse the capacitor 180° on 5 V and confirm burst in ~1 s; `Repair Capacitor` context menu should restore body and ring.
- Status: open.

### T-07 — Open circuit makes the matrix singular and zeroes every measurement
- Trigger: unplugging one jumper plug while the battery is on. `UnRegisterComponent(wire)` → `Solve()` → `SolveStep(0)` → `SolveNodalAnalysis` → singular warning.
- When `SolveGaussian` bails out it returns `new float[n]`, so every node becomes 0 V. `LEDComponent.Simulate` then reports “0.000 V is below its forward voltage”, which looks like a dead LED but is really an open circuit.
- Cause: `IsCircuitValid()` returns true whenever any battery is on, even if that battery has no complete loop. The LED/resistor island then has no ground reference. The only thing holding its matrix together is `MinimumConductanceToGround = 1e-9 S`, which is too small to survive float32 elimination next to normal conductances — the second pivot cancels to 0.
- Fix direction: give every connected island its own 0 V reference (extend `ApplyGroundReference` to ground one node per island, not only battery negatives). Then the 1e-9 leakage is no longer load-bearing. Also consider not replacing every voltage with 0 when the solve fails.
- Note: this is separate from the LED being green/3.0 V; that part is fine.
- Status: open.

## Watch during testing (not confirmed bugs)

- Capacitor idle-sleep threshold is `1e-5 V` per step. A very slow discharge should not freeze early.
- Resistor heat defaults: 10 Ω across 5 V fails in about 1 s. Check whether that is too fast for the learning mode.

## Fixed

- T-05 — Capacitor shop icon: `Capacitor.asset` now points at `Capacitor Icon.png` (guid `af696d14c310b2b4098da251b0594f80`) and the icon meta is present.
