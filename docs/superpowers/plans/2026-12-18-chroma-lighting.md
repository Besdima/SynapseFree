# Chroma Lighting Controls Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A Lighting tab that sets the built-in lighting effect, colours, speed/direction and brightness of the user's Huntsman V2, Naga Trinity, Firefly V2 and Base Station V2, remembers it, and re-sends lighting the device can't keep.

**Architecture:** Pure, unit-tested core in `src/SynapseFree.Core/Lighting/` (models, device catalog, byte-exact command builders, re-apply rules) behind an `ILightingSender` that does the HID I/O (Naga through the existing serialized `MouseService`, the others through their located control collection). `Engine` owns a `LightingService`, keeps settings in `AppConfig.Lighting`, and re-applies at startup, when a device appears and after resume. A WinForms `LightingTab` edits settings and applies them live (debounced, background thread).

**Tech Stack:** C# / .NET 10, WinForms, xUnit, `HidD_SetFeature`/`HidD_GetFeature` 90-byte Razer reports.

**Spec:** `docs/superpowers/specs/2026-12-18-chroma-lighting-design.md` (protocol tables are there; this plan refers to them as "spec table").

## Global Constraints

- Devices and PIDs: Huntsman V2 `0x026C`, Naga Trinity `0x0067`, Firefly V2 `0x0C04`, Base Station V2 Chroma `0x0F20` (use `DeviceRegistry.NagaTrinity` / `DeviceRegistry.HuntsmanV2`; add `FireflyV2 = 0x0C04`, `BaseStationV2 = 0x0F20` constants there).
- Per device storage / LED / transaction ID exactly as the spec's per-device table; Naga: effects `0x1F`, brightness `0x3F`, brightness storage/LED `01`/`00`.
- Default shown setting: Static, colour `#44D62C`, brightness 100%. Showing a default never sends it.
- No saved entry for a device = SynapseFree never writes that device's lighting.
- All Naga I/O goes through `MouseService.Run`.
- No new NuGet dependencies. Never log typed keys (unchanged rule).
- Wave speed byte fixed at `0x28`.

## Review Focus

1. **Device unplugged mid-apply** → the tab's status line shows the error, nothing modal, no crash; the setting stays saved with `NeedsApply = true` and is sent when the device appears. (Test in Task 4: `TryApply_SenderFails_KeepsNeedsApply`.)
2. **Settings from an older version (no `lighting` key)** → loads with an empty map; no device is touched. (Test in Task 3: `OldConfig_HasNoLighting_AndTouchesNothing`.)
3. **Hand-edited/garbled colour in an exported config** → falls back to `#44D62C`, no exception. (Test in Task 2: `Rgb_Parse_Garbage_FallsBack`.)
4. **"Apply to all" with an effect a device lacks (e.g. Starlight)** → that device keeps its own setting and is reported as skipped. (Test in Task 4: `CopyToAll_SkipsDevicesWithoutTheEffect`.)
5. **Out-of-range numbers in config (brightness 250, speed 9, direction 0)** → clamped on load, never sent raw. (Test in Task 3: `Normalize_ClampsLightingValues`.)

---

### Task 1: Per-request transaction ID

**Files:**
- Modify: `src/SynapseFree.Core/Protocol/RazerReport.cs`, `src/SynapseFree.Core/Protocol/RazerTransport.cs`, `src/SynapseFree.Core/Devices/RazerMouse.cs`
- Test: `tests/SynapseFree.Core.Tests/ProtocolTests.cs`

**Interfaces:**
- Produces: `RazerReport.OwnTransactionId` (`bool`, default false): when true the transport keeps `report.TransactionId`. `internal static void RazerTransport.StampTransactionId(RazerReport request, byte transportId)`. `public RazerReport RazerMouse.Send(RazerReport request)` (pass-through to its transport).

- [ ] **Step 1: Write failing tests** `StampTransactionId_UsesTransportId_ByDefault` (report 0xFF, transport 0x1F → 0x1F) and `StampTransactionId_KeepsOwnId_WhenRequested` (report 0x3F with `OwnTransactionId = true`, transport 0xFF → 0x3F).
- [ ] **Step 2: Run** `dotnet test --filter StampTransactionId` → FAIL (member missing).
- [ ] **Step 3: Implement** the property, `StampTransactionId` (used by `SendOnce` instead of the unconditional assignment), and `RazerMouse.Send`.
- [ ] **Step 4: Run** `dotnet test` → all pass.
- [ ] **Step 5: Commit** `feat(protocol): let a request keep its own transaction ID`.

### Task 2: Lighting model, device catalog and command builders

**Files:**
- Create: `src/SynapseFree.Core/Lighting/LightingEffect.cs` (enums), `Rgb.cs`, `LightingSetting.cs`, `LightingDevice.cs` (record + `LightingDevices` catalog), `LightingCommands.cs`
- Modify: `src/SynapseFree.Core/Devices/DeviceRegistry.cs` (add `FireflyV2`, `BaseStationV2` constants, use them in `Models`)
- Test: `tests/SynapseFree.Core.Tests/LightingCommandTests.cs`

**Interfaces:**
- Produces (namespace `SynapseFree.Core.Lighting`):
  - `enum LightingEffect { Off, Static, Breathing, Spectrum, Wave, Reactive, Starlight }`
  - `enum LightingColorMode { One, Two, Random }`
  - `readonly record struct Rgb(byte R, byte G, byte B)` with `static Rgb Parse(string? hex, Rgb fallback)`, `string ToHex()` (`"#RRGGBB"`), `static readonly Rgb RazerGreen = new(0x44, 0xD6, 0x2C)`.
  - `sealed class LightingSetting` { `LightingEffect Effect = Static`; `LightingColorMode Colors = One`; `string Color1 = "#44D62C"`; `string Color2 = "#00A0FF"`; `int Speed = 2`; `int Direction = 1`; `int Brightness = 100` (percent); `bool NeedsApply`; `LightingSetting Clone()` }.
  - `sealed record LightingDevice(ushort ProductId, string Name, string Kind, byte Storage, byte Led, byte TransactionId, byte BrightnessTransactionId, IReadOnlyList<LightingEffect> Effects, bool CanReadBrightness, bool KeepsLighting, string Direction1, string Direction2)` with `bool Supports(LightingEffect)`, `bool IsNaga`, `int MaxSpeed(LightingEffect)` (Reactive 4, Starlight 3, else 0), `bool HasColorModes(LightingEffect)` (Breathing, Starlight: One/Two/Random; Static, Reactive: one colour only).
  - `static class LightingDevices` { `IReadOnlyList<LightingDevice> All` (order: keyboard, mouse, mousepad, stand); `LightingDevice? Find(ushort pid)`; `string Key(ushort pid)` → `pid.ToString("X4")` }.
  - `static class LightingCommands` { `IReadOnlyList<RazerReport> Build(LightingDevice d, LightingSetting s)` (effect report(s), then brightness); `RazerReport SetBrightness(LightingDevice d, int percent)`; `RazerReport GetBrightness(LightingDevice d)`; `int ParseBrightness(RazerReport response)` (percent, rounded) }. Every built report has `OwnTransactionId = true` and the spec table's transaction ID.

Catalog values (Effects lists): Huntsman V2 `[Off, Static, Breathing, Spectrum, Wave, Reactive, Starlight]`, storage 01, LED 05, txn 1F/1F, reads brightness, keeps lighting, directions "Left to right"/"Right to left". Naga Trinity `[Off, Static, Breathing, Spectrum]` (Task 6 trims to what works), storage 00, LED 00, txn 1F, brightness txn 3F, reads brightness, does **not** keep lighting. Firefly V2 `[Off, Static, Breathing, Spectrum, Wave, Reactive]`, 01/00, txn 3F/3F, no read, keeps, "Anticlockwise"/"Clockwise". Base Station V2 `[Off, Static, Breathing, Spectrum, Wave]`, 01/00, txn 1F/1F, no read, keeps, "Anticlockwise"/"Clockwise".

Brightness byte = `round(percent × 255 / 100)`, percent clamped 0–100. Naga Off = static frame with `#000000` (the effect-none command is unverified on the Trinity). Naga Static = the two reports from the spec ("custom mode" then the 3-LED frame). Naga brightness uses storage 01, LED 00.

- [ ] **Step 1: Write failing tests**, one per spec-table row, asserting class, id, data size, transaction ID and the argument bytes, e.g.
  ```csharp
  [Fact] public void Huntsman_Static_MatchesOpenRazerLayout()
  {
      var r = Assert.Single(EffectReports(Huntsman, new LightingSetting { Effect = LightingEffect.Static, Color1 = "#112233" }));
      Assert.Equal((0x0F, 0x02, 0x09, 0x1F), (r.CommandClass, r.CommandId, r.DataSize, r.TransactionId));
      Assert.Equal(new byte[] { 0x01, 0x05, 0x01, 0x00, 0x00, 0x01, 0x11, 0x22, 0x33 }, r.Arguments[..9]);
  }
  ```
  (`EffectReports` = `Build(...)` minus the final brightness report.) Cover: Off, Static, Breathing Random/One/Two, Spectrum, Wave dir 1 and 2 (`[3]` = dir, `[4]` = `0x28`), Reactive speed clamp (speed 9 → 4), Starlight Random/One/Two (speed 9 → 3), Firefly txn `0x3F` with LED `00`, Base Station txn `0x1F` with LED `00`, Naga Static (2 reports: `0F/02` size `06` args `00 00 08 00 00 00`; `0F/03` size `0E` args `00 00 00 00 02` + RGB ×3), Naga Off (frame with zeros), Naga Spectrum (`0F/02` size 06 args `00 00 03`), Naga Breathing One (`00 00 02 01 00 01 RGB`), brightness set for keyboard (`0F/04` size 03 `01 05 FF` at 100%) and Naga (`0F/04` txn `3F` `01 00 80` at 50%), get brightness, `ParseBrightness` (`[2] = 0xFF` → 100). Plus `Catalog_ListsEffectsPerDevice` and `Rgb_Parse_Garbage_FallsBack` (`"zzz"`, `null`, `"#12345"` → fallback; `"#a1b2c3"` → (0xA1,0xB2,0xC3)).
- [ ] **Step 2: Run** `dotnet test --filter LightingCommandTests` → FAIL (types missing).
- [ ] **Step 3: Implement** the files above.
- [ ] **Step 4: Run** `dotnet test` → all pass.
- [ ] **Step 5: Commit** `feat(lighting): device catalog and command builders`.

### Task 3: Settings storage

**Files:**
- Modify: `src/SynapseFree.Core/Config/Models.cs` (`AppConfig.Lighting`, normalization)
- Test: `tests/SynapseFree.Core.Tests/ConfigTests.cs`

**Interfaces:**
- Consumes: `LightingSetting`, `LightingDevices`, `Rgb` (Task 2).
- Produces: `Dictionary<string, LightingSetting> AppConfig.Lighting { get; set; } = []` keyed by `LightingDevices.Key(pid)`; `AppConfig.Normalize()` also clamps lighting: Brightness 0–100, Speed 1–4, Direction 1–2, colours re-written through `Rgb.Parse(..., RazerGreen)`, an effect the device doesn't support → `Static`; entries for unknown keys are kept untouched.

- [ ] **Step 1: Write failing tests** `Lighting_RoundTrips` (serialize/deserialize an entry; JSON contains `"lighting"` and `"effect": "wave"`), `OldConfig_HasNoLighting_AndTouchesNothing` (`Deserialize("{}")` → `Lighting` empty, not null), `Normalize_ClampsLightingValues` (brightness 250 → 100, speed 9 → 4, direction 0 → 1, `Color1 = "bad"` → `"#44D62C"`, Naga entry with `Starlight` → `Static`).
- [ ] **Step 2: Run** `dotnet test --filter ConfigTests` → FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test` → all pass.
- [ ] **Step 5: Commit** `feat(lighting): store lighting per device in the settings`.

### Task 4: Lighting service, re-apply rules and engine wiring

**Files:**
- Create: `src/SynapseFree.Core/Lighting/ILightingSender.cs` (interface + `HidLightingSender`), `src/SynapseFree.Core/Lighting/LightingService.cs`
- Modify: `src/SynapseFree.Core/Engine.cs`, `src/SynapseFree.App/TrayContext.cs` (resume)
- Test: `tests/SynapseFree.Core.Tests/LightingServiceTests.cs`

**Interfaces:**
- Consumes: Task 1 `RazerMouse.Send`, `OwnTransactionId`; Task 2 builders and catalog; Task 3 `AppConfig.Lighting`.
- Produces:
  - `interface ILightingSender { void Send(LightingDevice device, IReadOnlyList<RazerReport> reports); RazerReport Query(LightingDevice device, RazerReport request); }` — throws `RazerException` on failure.
  - `sealed class HidLightingSender(MouseService mouse) : ILightingSender` — Naga via `mouse.Run(m => m.Send(r))`; others via a cached `RazerControlEndpoint` per PID from `RazerDeviceLocator.Locate(pid)`, opened per call with `RazerTransport.Open(path, endpoint.TransactionId)`; on failure drop the cache entry and retry once. One lock for all non-Naga I/O.
  - `sealed class LightingService(ILightingSender sender)` { `bool TryApply(LightingDevice d, LightingSetting s, out string? error)` (sends `LightingCommands.Build`; sets `s.NeedsApply = !success`); `int? TryReadBrightness(LightingDevice d)` (null if the device can't or fails); `static bool ShouldReapply(LightingDevice d, LightingSetting? s)` = `s is not null && (!d.KeepsLighting || s.NeedsApply)`; `static IReadOnlyList<(LightingDevice Device, bool Copied)> CopyToAll(LightingDevice from, LightingSetting source, IDictionary<string, LightingSetting> settings)` (clones source into every other device that supports `source.Effect`, marking `NeedsApply = true`; others untouched, `Copied = false`) }.
  - `Engine`: `LightingService Lighting`; `LightingSetting GetLighting(ushort pid)` (clone of the saved entry, or a new default; does not save); `void SetLighting(ushort pid, LightingSetting setting)` (under `_gate`: stores a clone with `NeedsApply = true`, saves); `string? ApplyLighting(ushort pid)` (call off the UI thread: if present, `TryApply` on a clone, write back `NeedsApply`, save; returns error text or null; if not present returns "not connected — it will be set when it's plugged in"); `IReadOnlyList<string> ApplyLightingToAll(ushort fromPid)` (uses `CopyToAll`, saves, applies each copied present device, returns one line per device); `void ReapplyLighting(IEnumerable<ushort> pids)` (present ones where `ShouldReapply`); `void OnResume()` (waits 3 s, then `ReapplyLighting` for all present).
  - `Engine.RefreshPresentDevices()` returns the PIDs that appeared; `Start()` calls `ReapplyLighting(all present)` after `ApplyDeviceSettings`; `OnDevicesChanged()` calls `ReapplyLighting(appeared)` after the Naga sync. Log one line per apply (`"Lighting: Razer Huntsman V2 → Wave."`) and each failure.
  - `TrayContext`: `SystemEvents.PowerModeChanged` with `PowerModes.Resume` → `Task.Run(_engine.OnResume)`; unsubscribe on dispose.

- [ ] **Step 1: Write failing tests** with a fake `ILightingSender` that records reports and can throw `RazerException`: `TryApply_SendsBuiltReports_AndClearsNeedsApply`, `TryApply_SenderFails_KeepsNeedsApply` (returns false, error text set, `NeedsApply` true), `ShouldReapply_Rules` (no entry → false; Naga with entry → true; keyboard with entry and `NeedsApply` false → false; keyboard with `NeedsApply` true → true), `CopyToAll_SkipsDevicesWithoutTheEffect` (Starlight from keyboard → mouse/pad/stand `Copied = false`, their entries unchanged; Static → all copied with `NeedsApply` true), `TryReadBrightness_ParsesPercent_AndNullForDevicesThatCantRead`.
- [ ] **Step 2: Run** `dotnet test --filter LightingServiceTests` → FAIL.
- [ ] **Step 3: Implement** the service, sender, engine members and resume hook.
- [ ] **Step 4: Run** `dotnet build -c Release` (0 warnings) and `dotnet test` → all pass.
- [ ] **Step 5: Commit** `feat(lighting): apply, remember and re-apply device lighting`.

### Task 5: Lighting tab

**Files:**
- Create: `src/SynapseFree.App/Ui/LightingTab.cs`
- Modify: `src/SynapseFree.App/Ui/SettingsForm.cs` (tab after Bindings; `OnDevicesChanged` → `_lightingTab.OnDevicesChanged()`), `README.md` (feature bullet, hardware table rows, Roadmap: drop the RGB item, add "per-key colours"), `docs/images/lighting.png`

**Interfaces:**
- Consumes: Task 4 `Engine.GetLighting/SetLighting/ApplyLighting/ApplyLightingToAll`, `LightingService.TryReadBrightness`, `Engine.IsDevicePresent`; Task 2 catalog.
- Produces: `internal sealed class LightingTab : TabPage` with `public void OnDevicesChanged()`.

Layout (from the spec): device combo ("Keyboard: Razer Huntsman V2 (connected)"), one radio button per effect the device supports, colour mode combo (One colour / Two colours / Random; shown for Breathing and Starlight), Colour 1 / Colour 2 swatch buttons opening `ColorDialog` (Colour 2 only in Two mode), speed combo (Reactive: Short/Medium/Long/Very long = 1–4; Starlight: Fast/Medium/Slow = 1–3), direction combo (device's `Direction1`/`Direction2`; Wave only), brightness `TrackBar` 0–100 with a % label, **Apply to all devices** button, status label. Every change updates the tab's working copy (from `Engine.GetLighting`) and restarts a 150 ms `System.Windows.Forms.Timer`; on tick `Engine.SetLighting(pid, copy)` (one save per burst of changes), then `Task.Run(() => Engine.ApplyLighting(pid))`, and show the result in the status label via `BeginInvoke`. Selecting a device that `CanReadBrightness` and is present reads brightness in the background and sets the slider without triggering an apply. Controls not relevant to the effect are hidden.

- [ ] **Step 1: Build the tab and wire it in.**
- [ ] **Step 2: Render check** with the offscreen harness method (memory: throwaway WinForms harness in `%TEMP%` loading the built `SynapseFree.dll`, `ConfigStore.ForAppData(temp)` via reflection, Engine **not** started, `DrawToBitmap`); look at the keyboard (all effects) and the stand (fewer effects) views; fix layout issues; save a crop as `docs/images/lighting.png`; delete the harness.
- [ ] **Step 3: Run** `dotnet build -c Release` (0 warnings) and `dotnet test` → all pass.
- [ ] **Step 4: Commit** `feat(lighting): Lighting tab`.

### Task 6: Hardware verification, then release

Needs the user: they close the installed SynapseFree; run `src/SynapseFree.App/bin/Release/net10.0-windows/win-arm64/SynapseFree.exe`.

- [ ] **Step 1:** Keyboard: every effect, both wave directions (fix the `Direction1`/`Direction2` labels to what the user sees), reactive and starlight speeds, brightness 30% then read back (`TryReadBrightness` ≈ 30). User replugs the keyboard: effect still there.
- [ ] **Step 2:** Mousepad and stand: every effect, both wave directions (fix labels), brightness. Replug each: effect still there (if not, set `KeepsLighting = false` for it).
- [ ] **Step 3:** Naga: Static, Off, brightness; then Spectrum and Breathing — remove any that don't work from its `Effects`. Replug the mouse: colour comes back. Sleep and wake the laptop: colour comes back. Click *Enable button remapping*/USB change that triggers `SyncNagaState`: if the colour is lost, call `ReapplyLighting([NagaTrinity])` after `SyncNagaState` in `OnDevicesChanged` and test again.
- [ ] **Step 4:** Update catalog tests to match any changes; `dotnet test` → all pass; commit `fix(lighting): match what the hardware supports`.
- [ ] **Step 5:** Version 0.5.0 in `Directory.Build.props`; push with the token procedure; wait for CI green; tag `v0.5.0`; wait for the release workflow; confirm the MSI and zip assets.
