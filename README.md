<p align="center">
  <img src="assets/synapsefree.png" width="112" alt="SynapseFree logo">
</p>

<h1 align="center">SynapseFree</h1>

<p align="center">
  <b>Razer Synapse features for Windows on ARM.</b><br>
  Remap every button on a Razer Naga Trinity, run macros and hotkeys, set DPI and polling rate, and control
  Chroma lighting, natively on ARM64, with no driver to install.
</p>

<p align="center">
  <a href="https://github.com/Besdima/SynapseFree/actions/workflows/build.yml"><img alt="Build" src="https://github.com/Besdima/SynapseFree/actions/workflows/build.yml/badge.svg"></a>
  <a href="https://github.com/Besdima/SynapseFree/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/Besdima/SynapseFree?color=44D62C"></a>
  <img alt="Windows 11 ARM64" src="https://img.shields.io/badge/Windows%2011-ARM64-0078D6?logo=windows11&logoColor=white">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white">
  <img alt="License: MIT" src="https://img.shields.io/badge/license-MIT-44D62C">
  <a href="https://www.buymeacoffee.com/besdima"><img alt="Buy me a coffee" src="https://img.shields.io/badge/Buy%20me%20a%20coffee-FFDD00?logo=buymeacoffee&logoColor=black"></a>
</p>

---

## Why

Razer Synapse doesn't run on Windows on ARM (Snapdragon laptops such as the Surface Pro X/11 or the
Lenovo Yoga Slim 7x). Razer mice and keyboards still work as plain USB devices there. But the extras are gone:
side buttons stuck on `1 2 3 …`, no macros, no DPI control.

SynapseFree brings those back as a small, native ARM64 tray app.

<p align="center">
  <img src="docs/images/bindings.png" width="720" alt="Bindings tab: the Naga Trinity seen from above, laid out like the real mouse, with the 12-button side plate">
</p>

## Features

- **Remap every Naga Trinity button**: the 12-, 7- and 2-button side plates, wheel click, wheel tilt
  left/right and the two buttons behind the wheel.
- **Automatic side-plate detection.** Swap plates and the bindings follow instantly. Bindings can apply to one
  plate or to all of them.
- **Clickable mouse picture**: click a button to bind it. The button you press lights up, so you always know
  which is which.
- **Actions**: keys and shortcuts, media keys, text, macros, launching programs, mouse buttons, DPI changes
  (cycle, next/previous, specific stage, sniper while held), profile switching, or disabling a button.
- **Macros**: record with or without delays, edit steps, and play once, N times, while held, or as a toggle.
- **Keyboard hotkeys and remaps** for any keyboard (tested with a Huntsman V2), plus a **Hypershift** layer
  on a key you choose.
- **Clickable keyboard picture**: pick the mouse or the keyboard on the Bindings tab. The Huntsman V2 is drawn
  full size in US (ANSI) or UK/EU (ISO) layout, with its media keys and volume dial. Bound keys are highlighted,
  hovering shows what a key does, keys light up as you press them, and clicking one binds it (alone or with
  Ctrl/Shift/Alt/Win).
- **Chroma lighting** for the Huntsman V2, Naga Trinity, Firefly V2 mousepad and Base Station V2 headset stand:
  off, static, breathing (one colour, two colours or random), spectrum cycling, wave, reactive and starlight,
  whichever each device supports, plus brightness. Changes show on the device straight away, **Apply to all
  devices** matches them up, and the effects run on the devices themselves, so they keep going without SynapseFree.
- **Profiles** with automatic switching based on the app in the foreground.
- **DPI stages and polling rate** per profile.
- **Safe by design**: the mouse's original button functions are backed up, and one click restores them
  exactly, including macros Synapse stored on the mouse.
- **Tiny and private**: under 1 MB, no driver, no service, no account, no telemetry, nothing sent over the network.
  Settings are encrypted for your Windows account.
- **Easy to troubleshoot**: a daily log of what SynapseFree does (never what you type), one click to open the logs
  folder, and an unencrypted settings export.

<p align="center">
  <img src="docs/images/keyboard.png" width="720" alt="Bindings tab with the keyboard selected: the Huntsman V2 with bound keys, the Hypershift key, the media keys and the volume dial">
</p>

<p align="center">
  <img src="docs/images/lighting.png" width="720" alt="Lighting tab: the Huntsman V2 set to a left-to-right wave at full brightness">
</p>

<p align="center">
  <img src="docs/images/mouse.png" width="440" alt="Mouse tab: plate detection, remapping status, DPI stages and polling rate">
  <img src="docs/images/about.png" width="440" alt="About tab">
</p>

## Supported hardware

| Device | Status |
|---|---|
| **Razer Naga Trinity** (`1532:0067`) | Full support: button remapping on all plates and top buttons, plate detection, DPI, polling rate, lighting |
| **Razer Huntsman V2** (`1532:026C`) | Hotkeys, remaps, macros and Hypershift on every key, including the media keys and the volume dial, with a clickable picture of the keyboard (Fn is handled inside the keyboard and can't be bound); lighting |
| **Razer Firefly V2** (`1532:0C04`) | Lighting |
| **Razer Base Station V2 Chroma** (`1532:0F20`) | Lighting |
| Any other keyboard | The same hotkeys, remaps, macros and Hypershift (done in software, so any keyboard works) |
| Other Razer devices | Detected, and the probe tool can talk to them. No features yet (see [Roadmap](#roadmap)) |

Developed and tested on Windows 11 ARM64. An x64 build (`dotnet publish src/SynapseFree.App -r win-x64`) should work too, but
hasn't been tested.

## Install

**Installer (recommended):** download `SynapseFree-x.y.z-win-arm64.msi` from
[Releases](https://github.com/Besdima/SynapseFree/releases/latest) and run it. It installs SynapseFree for all users
in `C:\Program Files\SynapseFree` with the .NET runtime included, so nothing else is needed. It also adds a
Start menu shortcut and appears in *Settings → Apps*, where you can uninstall it. Newer versions install over older
ones. Releases are code-signed through Azure Artifact Signing once it's set up ([docs/signing.md](docs/signing.md));
for an unsigned build, Windows SmartScreen may ask you to confirm (*More info → Run anyway*).

**Portable zip:** `SynapseFree-x.y.z-win-arm64.zip` is a small build without the runtime. Install the
[.NET 10 Desktop Runtime for Arm64](https://dotnet.microsoft.com/download/dotnet/10.0) first, unzip, and run
`SynapseFree.exe`. For the 'start with admin rights' option, put the folder in `C:\Program Files\SynapseFree`.

SynapseFree lives in the system tray. Left-click the tray icon for settings.

Or build it yourself:

```powershell
git clone https://github.com/Besdima/SynapseFree.git
cd SynapseFree
dotnet build SynapseFree.slnx
dotnet test tests/SynapseFree.Core.Tests
dotnet publish src/SynapseFree.App -c Release -o publish   # -> publish\SynapseFree.exe
dotnet build installer/SynapseFree.Installer.wixproj -c Release   # -> installer\bin\Release\*.msi (WiX v5)
```

## Getting started

1. **Mouse tab → Enable button remapping.** This programs the Naga's buttons once (see
   [How it works](#how-it-works)). What every button does right now is copied into your bindings, so nothing
   changes until you rebind something.
2. **Bindings tab:** choose the mouse or the keyboard under *Device*, click a button or key in the picture (or press
   it and watch it light up) and choose what it should do. Keys you don't bind keep working as usual.
3. **Macros tab:** record a macro, then bind it on the Bindings tab with *Run macro*.
4. **Profiles tab:** add profiles and link them to apps (for example a game) for automatic switching.
5. **General tab:** start SynapseFree when you sign in.

To undo everything on the mouse, click **Mouse tab → Restore original buttons**.

## How it works

**No driver.** Windows' built-in HID driver already runs Razer devices on ARM64. Razer's settings are
90-byte HID *feature reports*, which a normal app can send with `HidD_SetFeature`/`HidD_GetFeature`, even
to the mouse and keyboard interfaces Windows keeps for itself. A custom kernel driver on ARM64 would need
Microsoft attestation signing, so this avoids a lot of trouble.

**Why the buttons are reprogrammed.** Out of the box, a Naga side button types `1`, which Windows can't tell
apart from the `1` on your keyboard. A low-level keyboard hook runs *before* Windows reports which device sent a
key, so there's nothing to tell them apart with. So SynapseFree writes the mouse's on-board button table once:
- Side buttons send **F13–F24**. Each plate has its own entries, so button *N* sends F12+*N* on any plate.
- Top buttons send international keys (HID `0x88 0x89 0x8A 0x92 0x93`) that have no key code on the US and
  Russian layouts (tested; Japanese layouts may use them). They do nothing in any app and are recognised by their
  scan code.

No other device sends these keys, so SynapseFree knows exactly which Naga button was pressed and maps it to the
action of the active profile. Switching profiles never writes to the mouse.

**Side-plate detection.** The mouse answers command `0x00/0xB9` with the attached plate (`03` = 12-button,
`02` = 7-button, `00` = 2-button) and announces swaps on its event interface (`05 0E <plate>`).

**Hotkeys, macros, Hypershift** use a `WH_KEYBOARD_LL` hook and `SendInput`. Events SynapseFree injects are tagged,
so it never reacts to its own output.

<details>
<summary><b>Protocol notes (Naga Trinity)</b></summary>

| What | Command (class/id) | Notes |
|---|---|---|
| Report | 90 bytes | `status, txn id, remaining(2), protocol, size, class, id, args[80], crc, 0`. CRC = XOR of bytes 2..87 |
| Control interface | `MI_00`, txn `0xFF` | Huntsman V2: `MI_03`, txn `0x1F` |
| Firmware / serial | `00/81`, `00/82` | |
| Polling rate | `00/05`, `00/85` | `01` = 1000 Hz, `02` = 500, `08` = 125 |
| DPI | `04/05`, `04/85` | storage `0` = live DPI, `1` = power-on DPI |
| Button function | `02/0C`, `02/8C` | args `profile(1), button, layer, category, length, data…` |
| Apply button table | `00/B3` | new functions are inactive until this or a replug |
| Button list | `02/84` | main `01 02 03 34 35 0B 0C 0E`, 12-plate `40–4B`, 7-plate `50–56`, 2-plate `05 04`, wheel `09 0A` |
| Side plate | `00/B9` | `03` 12-button, `02` 7-button, `00` 2-button/none |

</details>

## Security and privacy

- SynapseFree doesn't connect to the internet, and it doesn't log or store your keystrokes. A macro only records
  while you have recording switched on.
- Settings live in `%APPDATA%\SynapseFree\config.dat`, **encrypted with Windows DPAPI for your account**: other
  accounts, other PCs, backups and cloud-synced copies can't read them. (Programs running as you still could, as with
  any per-user encryption.) Plain settings from older versions are encrypted on first start. A file that can't be
  read or decrypted is set aside and defaults are used.
- **Export settings (unencrypted)** (General tab) writes readable JSON for troubleshooting or moving to another PC,
  after a warning. An exported file placed back as `config.dat` is picked up and encrypted again.
- **Logs** go to `%LOCALAPPDATA%\SynapseFree\logs` (one file per day, kept 14 days; *Open logs folder* in the tray
  menu and the General tab). They record devices, settings, button programming and errors, **never the keys you
  press, typed text or macro contents**.
- In admin mode, everything that touches files you control (logs, the unencrypted export, reading your normal
  settings for import) runs with admin rights dropped, and log files are opened without following links, so a
  link planted by another program can't redirect SynapseFree into a protected location.
- **Admin mode** (General tab) lets remaps reach windows running as administrator. To keep that safe:
  - It's only offered when SynapseFree runs from `Program Files`, so no other program can replace the file Windows
    starts with admin rights.
  - Its settings live in the registry key `HKLM\SOFTWARE\SynapseFree`, which only administrators and SYSTEM can open
    (ordinary users can't even create keys there), so a program without admin rights can't plant bindings that
    type into admin windows. Nothing is copied in automatically: you import your normal settings after reviewing a
    summary of every binding and macro (programs, full text, keys). The import reads your normal settings read-only
    and refuses links or junctions that could redirect it.
  - *Launch program* actions start without admin rights.

## Limitations

- Some games with anti-cheat ignore input generated by software (keys, text and macros sent by SynapseFree).
- Macros saved on the mouse by Synapse can't be read or run. Recreate them on the Macros tab.
  *Restore original buttons* brings the on-mouse versions back.
- Without SynapseFree running, remapped Naga buttons do nothing until you restore them.
- In a Remote Desktop session (Windows App or Remote Desktop Connection), bindings run on your own PC and what
  they send goes into the session. So keys, text and macros arrive in the remote PC, but *Launch program* opens
  the program on your PC. The Remote Desktop client grabs the keyboard while its window is in front;
  SynapseFree keeps its own keyboard hook ahead of it so the bindings still work.

## Roadmap

- Per-key and per-zone colours (paint the keyboard, light up bound keys)
- Writing simple key bindings straight to the mouse, so they also work in anti-cheat games and on other PCs
- More devices. Probe dumps from other Razer hardware are very welcome

## For developers

| Project | What it is |
|---|---|
| `src/SynapseFree.Core` | Protocol, devices, input engine, profiles. No UI |
| `src/SynapseFree.App` | WinForms tray app and settings window |
| `src/SynapseFree.Probe` | Command-line diagnostics: `enum`, `mouse`, `buttons`, `keys`, `plate`, `getscan` (read-only), and `writetest`, `roundtrip`, `dpiexp`, `platewatch` (change settings, verify them, then restore) |
| `tests/SynapseFree.Core.Tests` | xUnit tests for protocol encoding, routing, macros, profiles and import logic |
| `installer` | WiX v5 project that builds the per-machine ARM64 MSI with a self-contained build of the app |

`tools/make-icon.ps1` regenerates the icon. Pushing a tag like `v0.4.0` builds, signs (see
[docs/signing.md](docs/signing.md)) and publishes the MSI and the zip as a GitHub release.

Issues and pull requests are welcome. If you have another Razer device, the output of
`SynapseFree.Probe enum` and `SynapseFree.Probe getscan` is a great starting point.

## Credits

The Razer protocol details come from public research by [OpenRazer](https://github.com/openrazer/openrazer),
[antirazer](https://github.com/zenlor/antirazer) and
[razerqdhid](https://github.com/geezmolycos/razerqdhid), plus probing on real hardware. SynapseFree is an
independent implementation; no code from those projects is included.

## Disclaimer

SynapseFree is not affiliated with, endorsed by or supported by Razer Inc. Razer, Synapse, Naga, Huntsman and
Chroma are trademarks of Razer Inc. Use at your own risk. *Restore original buttons* puts the mouse back the
way it was.

## About the author

Made by **besdima**.

- Website: [besdima.dev](https://besdima.dev/)
- LinkedIn: [linkedin.com/in/besdima](https://www.linkedin.com/in/besdima/)
- GitHub: [github.com/Besdima](https://github.com/Besdima)

If SynapseFree saved you from Synapse withdrawal, you can buy me a coffee:

<a href="https://www.buymeacoffee.com/besdima"><img src="https://cdn.buymeacoffee.com/buttons/v2/default-yellow.png" alt="Buy me a coffee" height="48"></a>

## License

[MIT](LICENSE)
