# Chroma lighting controls — design

Date: 2026-12-18. Status: approved in conversation (all four devices, built-in effects); this document writes it down.

## Intent

Without Razer Synapse the user's Huntsman V2 keyboard is completely dark, and none of their Chroma devices can be
controlled. SynapseFree should let them choose the lighting of all four of their Razer devices again:

| Device | USB PID | What lights up |
|---|---|---|
| Razer Huntsman V2 (keyboard) | `1532:026C` | per-key backlight, 6 × 22 matrix |
| Razer Naga Trinity (mouse) | `1532:0067` | 3 zones (logo, scroll wheel, side) |
| Razer Firefly V2 (mousepad) | `1532:0C04` | edge strip, 1 × 19 |
| Razer Base Station V2 Chroma (headset stand) | `1532:0F20` | base strip, 1 × 8 |

Findings that shaped this (read-only checks on the user's keyboard, 2026-12-17): the keyboard answers lighting
commands, is in normal device mode (`00/84` → `00`) and its backlight brightness is already 255 (`0F/84` →
`01 05 FF`). So it is dark because of the effect it was left on (most likely a Synapse software effect), and setting
any built-in effect lights it again.

## Goals

- A **Lighting** tab in the settings window where the user picks a device and sets its effect, colour(s), speed or
  direction where the effect has them, and brightness. Changes show on the device right away.
- Only the effects each device supports are offered.
- **Apply to all devices**: copy the current choice to the other devices (skipping, and saying so, any device that
  can't do that effect).
- SynapseFree remembers each device's lighting. Lighting a device can't keep by itself (the Naga's) is set again
  when SynapseFree starts, when the device is plugged in and when the PC wakes from sleep. Devices that keep their
  own lighting are not overwritten, so changes made on the device (e.g. Fn+F11/F12 brightness on the keyboard) stick.
- **Off** is an effect like any other.

## Non-goals (for now)

- Per-key or per-zone colours (painting keys, highlighting bound keys). Possible later with the custom-frame command.
- Software-driven animations (Synapse "Chroma Studio"), app integrations ("Chroma Connect"), audio/screen sync.
- Different lighting per profile. Lighting is one global setting per device.
- Ripple (a software effect in OpenRazer, not built into the keyboard), game-mode and macro LEDs.

## Anti-goals (would make it a failure even if it works)

- Lighting writes to the Naga colliding with SynapseFree's own mouse commands (button programming, DPI). All Naga
  I/O must go through the existing serialized mouse path.
- Changing a device's lighting that the user never set in SynapseFree (no saved setting = leave the device alone).
- Writing to devices over and over: no re-applying on every USB change, only when a device appears; slider drags
  are debounced.
- Logging anything about what the user types (unchanged rule; lighting logs are fine).
- Blocking the UI while talking to a device.

## Constraints

- Same transport as today: 90-byte feature reports over the device's control collection (found by
  `RazerDeviceLocator`), report ID 0. The transport stamps its own transaction ID on every request, but lighting
  needs per-device (and for the Naga, per-command) transaction IDs, so the transport must let a request carry its
  own transaction ID.
- Protocol facts come from OpenRazer's driver and daemon sources (GPL). We implement our own code from the
  documented byte layouts and don't copy code.
- .NET 10 WinForms, no new dependencies; tests in xUnit; ARM64.

## Protocol (from OpenRazer `razerchromacommon.c`, `razerkbd_driver.c`, `razermouse_driver.c`, `razeraccessory_driver.c`)

Extended effect command: class `0x0F`, id `0x02`; arguments `[0]` storage, `[1]` LED id, `[2]` effect, then:

| Effect | effect id | size | other arguments |
|---|---|---|---|
| Off (none) | `00` | `06` | — |
| Static | `01` | `09` | `[5]=01`, `[6..8]` RGB |
| Breathing, random | `02` | `06` | — |
| Breathing, one colour | `02` | `09` | `[3]=01`, `[5]=01`, `[6..8]` RGB |
| Breathing, two colours | `02` | `0C` | `[3]=02`, `[5]=02`, `[6..8]` RGB1, `[9..11]` RGB2 |
| Spectrum cycling | `03` | `06` | — |
| Wave | `04` | `06` | `[3]` direction (1 or 2), `[4]=28` (speed) |
| Reactive | `05` | `09` | `[4]` speed 1–4, `[5]=01`, `[6..8]` RGB |
| Starlight, random | `07` | `06` | `[4]` speed 1–3 |
| Starlight, one colour | `07` | `09` | `[4]` speed, `[5]=01`, `[6..8]` RGB |
| Starlight, two colours | `07` | `0C` | `[4]` speed, `[5]=02`, `[6..8]` RGB1, `[9..11]` RGB2 |

Brightness: set `0F/04` size `03` `[storage, led, value]`; get `0F/84` size `03` `[storage, led]` → value in `[2]`.

Per device:

| Device | storage / LED | transaction ID | effects | brightness |
|---|---|---|---|---|
| Huntsman V2 | `01` / `05` (backlight) | `1F` | off, static, breathing (random/1/2), spectrum, wave (1 = left→right, 2 = right→left, to be confirmed), reactive, starlight (random/1/2) | set and get |
| Firefly V2 | `01` / `00` | `3F` | off, static, breathing (random/1/2), spectrum, wave (1 = anticlockwise, 2 = clockwise), reactive | set only |
| Base Station V2 | `01` / `00` | `1F` | off, static, breathing (random/1/2), spectrum, wave (1/2) | set only |
| Naga Trinity | see below | `1F` effects, `3F` brightness | off, static; breathing (random/1/2) and spectrum only if they work on the hardware | `01` / `00`, set and get |

Naga Trinity specifics (OpenRazer `razer_naga_trinity_effect_*`):

- **Static** is two commands: first switch to custom mode, `0F/02` size `06` args `00 00 08 00 00 00`; then a
  3-LED frame, `0F/03` size `0E` args `00 00 00 00 02` followed by the colour three times (one per zone). This
  colour is *not* stored on the mouse, so it must be set again when the mouse reconnects.
- **Off / spectrum / breathing** use the effect command with storage `00`, LED `00`
  (`0F/02`: off `00 00 00`, spectrum `00 00 03`, breathing random `00 00 02`, one colour `00 00 02 01 00 01 RGB`,
  two colours `00 00 02 02 00 02 RGB RGB`). OpenRazer only enables static for the Trinity, so breathing and
  spectrum are offered only if they verifiably work on the user's mouse.

## Approaches considered

1. **Built-in effects (chosen).** Tell each device which of its own effects to run. The device animates by itself,
   so it keeps working when SynapseFree isn't running and costs nothing at runtime. Limited to what the firmware
   offers.
2. **Software-driven lighting.** SynapseFree renders every frame and streams it (custom-frame command), like
   Synapse's Chroma Studio. Any effect, per key, but lighting stops when SynapseFree stops, costs CPU and USB traffic
   all the time, and is far more work. Rejected for now; the custom-frame command keeps it possible later.
3. **Effects plus per-key static colours.** Built-in effects, plus a painted static layout sent as one custom frame.
   Nice, but the user didn't ask for per-key colours; left as the natural next step.

## Decisions

- **Where it lives:** a new **Lighting** tab next to Bindings. Device picker at the top (all four devices with
  "connected"/"not connected", like the Bindings tab), then effect choices, colour button(s) (Windows colour
  dialog), speed/direction where relevant, a brightness slider, and **Apply to all devices**. A status line shows
  the result of the last change ("Applied to Razer Huntsman V2" / the error).
- **When it applies:** immediately on every change, debounced so slider drags send at most a few writes, on a
  background thread.
- **Stored in settings:** `AppConfig.Lighting`, one entry per device (keyed by product ID): effect, colour 1,
  colour 2, speed, direction, brightness. Global, not per profile. Encrypted with the rest of the settings like
  today. No entry = SynapseFree never touches that device's lighting.
- **Re-applied (builder-check call):** only for devices that can't keep their lighting: the Naga Trinity, plus any
  device the hardware test shows forgets its lighting when replugged. For those: at startup, when the device
  appears (the existing device-presence tracking reports it) and after the PC resumes from sleep. Not on other USB
  changes. The keyboard, mousepad and stand keep their own lighting (stored with storage `01`), so SynapseFree
  doesn't write to them unless the user changes something in the tab.
- **Brightness shown (builder-check call):** when the tab shows a device that can report its brightness (keyboard,
  Naga), it reads it from the device, so a change made with Fn keys shows up; otherwise the saved value.
- **Devices that aren't connected (builder-check call):** they stay in the list; edits and "Apply to all" save their
  setting, which is sent when the device appears.
- **Transaction IDs:** a request's own transaction ID (from the table above) wins over the one the device locator
  found. Importing settings in admin mode carries lighting along with everything else.
- **Naga I/O** goes through `MouseService` (serialized with button programming and DPI). The other devices get a
  small lighting service that opens their control collection when needed.
- **Defaults when a device is first shown:** static, Razer green (`#44D62C`), brightness 100%, until the user
  changes something (showing a default doesn't send it).

## Verification

- Unit tests: byte-exact packets for every effect and device (against the tables above), capability lists per
  device, settings round trip, and the re-apply rules (startup, device appears, no entry = untouched) with a fake
  device.
- On the user's hardware, with the user watching (and the installed SynapseFree closed, so only one program talks
  to the mouse): each effect on each device; keyboard brightness read back after setting it; the keyboard, mousepad
  and stand keeping their effect after a replug; the Naga's colour coming back after a replug, after sleep, and
  after SynapseFree re-sends the button-table commit (`00/B3`, sent on USB changes while remapping is on). Effects
  that don't work on a device are removed from its list.

## Left to the builder

Class and file names, exact layout of the tab, debounce interval, colour-button look, how "Apply to all" reports
skipped devices, wave speed (fixed `0x28` as in OpenRazer unless a reason appears), and the reactive/starlight speed
labels.
