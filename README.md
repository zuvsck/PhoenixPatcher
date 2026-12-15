<div align="center">

# Phoenix Patcher

**Installs Discord's Rust client into any channel and takes the "No Access" overlay out of the way — from a single dark window.**

[![Latest release](https://img.shields.io/github/v/release/zuvsck/PhoenixPatcher?style=flat-square&color=E01E37&label=release)](../../releases/latest)
[![Downloads](https://img.shields.io/github/downloads/zuvsck/PhoenixPatcher/total?style=flat-square&color=E01E37)](../../releases)
[![License](https://img.shields.io/badge/license-MIT-9C9CA8?style=flat-square)](LICENSE)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011%20x64-0D0D11?style=flat-square)](#requirements)
[![.NET](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4?style=flat-square)](#requirements)

[Download](../../releases/latest) · [How it works](#how-it-works) · [Build from source](#build-from-source) · [CLI](#command-line) · [Troubleshooting](#troubleshooting)

<img src="analysis/ui-final.png" width="760" alt="Phoenix Patcher on Windows 11">

</div>

---

## What this is

Discord ships a second desktop client, written in Rust, called **Phoenix**. The client itself is a
510 MiB executable with its own updater, its own data folder and its own feature rollout — the
launcher already knows how to start it. Accounts outside the rollout see a full-screen
**"This account does not have access to Phoenix"** overlay a second after login.

This is a GUI installer for that client. It finds every Discord installation on the machine,
lets you pick one, closes it, copies a Phoenix build into it under the right name, rewrites the
two plain-text pointers the launcher reads, fixes the build's Windows identity, and patches the
eight-byte access decision so the overlay never renders. Then it starts the client again.

It is **not** a binary patcher for the signed files. The client is copied byte for byte with its
Authenticode signature intact; the only bytes written into an executable are the eight at the
access gate, and those eight are the whole bypass.

> The payload is Discord's binary and is never committed here. It ships inside the release
> archive, compressed as `Data-<version>.7z`.

---

## Quick start

1. Download **`PhoenixPatcher.<version>.zip`** from [Releases](../../releases/latest).
2. Extract it anywhere — all three files have to stay in the same folder.
3. Close Discord if it is open. The patcher closes it for you, but doing it first is cleaner.
4. Run `PhoenixPatcher.exe`, pick a channel, press **Install**.
5. The client opens on the real account, no overlay.

```
PhoenixPatcher.0.1.zip
├─ PhoenixPatcher.exe        the GUI
├─ 7zr.exe                   unpacks the payload archive
└─ Data-2.0.101497.7z        the Phoenix build, password-protected
```

The payload archive next to the exe is listed in the build picker as
`2.0.101497 · bundled` and preselected, so a machine that has never received Phoenix can use
the patcher with no extra steps. **Browse** still works for a loose build folder.

| button | what it does |
|---|---|
| **Install** | copies the payload, fixes its identity, applies the gate patch, restarts the channel |
| **Revert** | switches the channel back to Electron (`distribution = "app"`) |
| **Reapply bypass** | patches the active Phoenix build in place, without copying anything |
| **Refresh** | rescans installations and builds |
| **Community** | opens the project Discord invite |

There are no checkboxes. Install always does all three steps: install, identity, bypass.

---

## Requirements

| | |
|---|---|
| OS | Windows 10 1903+ or Windows 11, **x64** |
| Runtime | .NET Framework 4.8 — built into every supported Windows |
| Discord | any channel already installed (stable, PTB, canary or development) |
| Privileges | none; everything lives under `%LOCALAPPDATA%` and the manifest is `asInvoker` |

---

## How it works

### The launcher picks a distribution

Every Windows Discord install is a folder with a signed 677 KB launcher stub at the root:

```
%LOCALAPPDATA%\DiscordCanary\
├─ DiscordCanary.exe          launcher (Rust, signed)
├─ launcher_settings.toml     distribution = "app" | "phoenix"
├─ install-state\
│  ├─ app.toml                next = "1.0.9273"
│  └─ phoenix.toml            next = "2.0.101497"
├─ app-1.0.9273\              Electron client
└─ phoenix-2.0.101497\        Phoenix client
```

The stub reads `launcher_settings.toml` → `distribution`, then
`install-state\<distribution>.toml` → `next`, then runs
`<root>\<distribution>-<version>\<channel>.exe`. Nothing in that path verifies the payload at
runtime, which is why a complete Phoenix build can sit next to the Electron one and the
official launcher starts it. That is the whole trick: this is a **distribution installer**, not
a signed-file replacement.

Only the names differ per channel:

| channel | install root | client exe |
|---|---|---|
| stable | `%LOCALAPPDATA%\Discord` | `Discord.exe` |
| ptb | `%LOCALAPPDATA%\DiscordPTB` | `DiscordPTB.exe` |
| canary | `%LOCALAPPDATA%\DiscordCanary` | `DiscordCanary.exe` |
| development | `%LOCALAPPDATA%\DiscordDevelopment` | `DiscordDevelopment.exe` |

One Phoenix build works on all four; the patcher rewrites `discord-packaging.json` and renames
the executable plus its crash-handler helper to match the target channel.

### The payload

A Phoenix build is 26 files and **708,500,622 bytes**, of which 510 MiB is the client itself:

| file | size | role |
|---|---|---|
| `Discord*.exe` | 510 MiB | the client, signed by `CN=Discord Inc.` |
| `discord_media_core.dll` | 83 MiB | voice, video, audio engine |
| `discord_media.exe` | 1.9 MiB | media sidecar |
| `DiscordHook*.dll`, `*Helper*.exe` | ~10 MiB | game overlay and crash handler |
| `krisp-*.kef` | 29 MiB | noise suppression models |
| `modules\discord_clips-0\` | 33 MiB | clips recorder |
| `discord-packaging.json` | 1.4 KB | channel, executable name, preserved hashes |

Trimming it is not worth it: dropping everything but the client saves 12% and disables voice,
video, clips and the overlay. The win comes from compression — 676 MiB on disk becomes 182 MiB
of 7z (268 MiB as a plain zip).

### Identity

A transplanted build is another channel's executable renamed on disk, so Task Manager would
still say "Discord Development" inside a Stable install — Windows reads `FileDescription` from
the PE, not the file name. The patcher rewrites the `RT_VERSION` strings in `.rsrc`:

| field | development | stable |
|---|---|---|
| `FileDescription` | Discord Development | Discord |
| `ProductName` | Discord Development | Discord |
| `InternalName` | DiscordDevelopment.exe | Discord.exe |
| `OriginalFilename` | DiscordDevelopment.exe | Discord.exe |

Each replacement is shorter than the original and keeps the slot length, so resource offsets
and the file size do not move. Only values that end exactly on the match are rewritten, which
leaves `…Helper (Crash Handler).exe` untouched.

### The access gate

The block is **not** an authentication failure. The session reaches `READY`, connects to the
gateway and loads the friend list; the overlay is drawn on top of a working client. The decision
lives in `discord-desktop/src/app/access_gate.rs` and returns an enum:

| value | meaning |
|---|---|
| `2` | allowed |
| odd (`1`, `3`, …) | blocked |
| `0xff` | absent, treated as allowed |

`user.premium_type == 2` (Nitro) short-circuits before the lookup; everyone else depends on a
map the server fills in, and outside the rollout that map says blocked.

The decision getter is replaced at its entry point with eight bytes:

```
B8 02 00 00 00 C3 90 90      mov eax, 2 ; ret ; nop ; nop
```

Every caller then receives "allowed": the overlay is never rendered and the
`desktop_access_gate_blocked` event is never emitted. Nothing else in the file changes.

### Finding the gate without a hardcoded address

A fixed address dies on the next build. The locator works on structure:

1. find the single `desktop_access_gate_blocked` literal;
2. find the RIP-relative `lea` that loads it;
3. take the `.pdata` bounds of the function that contains that `lea`;
4. take the first `call` inside it whose return value is compared with `2`
   (`cmp al,2` / `cmp eax,2` / `cmp rax,2`), whose target is a real function start and whose
   prologue is the expected one — or already carries the patch;
5. if there is no such call, look one level down: the same test inside small (≤ 512 byte)
   helpers called from that body;
6. the legacy "function called twice in the window" rule survives as a last resort.

Step 4 exists because there are **two neighbouring getters** returning the same decision: one
returns a pointer and its caller reads `[rax+0x40]`, the other returns the enum by value in
`al`. The patch is only valid on the second — writing `2` into `eax` where a pointer is expected
makes the next `[rax+0x40]` dereference `0x42` and kills the client. In 2.0.101497 and
2.0.101605 the `cmp al,2` sits right after the call; in 2.0.101321 the compiler moved the
comparison into a 32-byte helper — the same shape that made the old rule miss 2.0.101304.

Validated against: **2.0.101321, 101396, 101497, 101605, 101618, 101661, 101675, 101686, 101700**.
On 2.0.101497 — the build patched and verified live — the current rule lands on `0x757ce62`, the
same RVA the old rule patched.

```powershell
PhoenixPatcher.exe --cli --locate "C:\...\phoenix-2.0.101497\Discord.exe"
# rva   : 0x757ce62
# va    : 0x14757ce62
# state : bypass absent (patchable)
```

`--locate` is read-only. It is the fastest way to check whether a build still matches the
signature, without installing anything.

### Switch-back

The client can walk itself back to Electron. When it does, it writes
`install-state\handoff.toml`:

```toml
from = "phoenix"
to = "app"
trigger = "access_gate_switch_back"
from_version = "2.0.101497"
settings_written = 1
```

and rewrites `launcher_settings.toml` to `distribution = "app"`. The patcher archives that
file as `handoff.toml.bak` on every apply so an old handoff cannot fire again. With the gate
neutralised the overlay never renders, so this path is no longer reachable from the UI.

### What the patcher writes

| path | content |
|---|---|
| `<root>\phoenix-<version>\` | the payload, renamed for the channel |
| `<root>\launcher_settings.toml` | `distribution = "phoenix"` |
| `<root>\install-state\phoenix.toml` | `next = "<version>"` |
| `<root>\phoenix-patch-backup\manifest.json` | channel, version, original gate bytes |
| `<root>\phoenix-patch-backup\launcher_settings.toml` | previous state, copied |
| `<root>\install-state\handoff.toml.bak` | archived handoff, if one existed |

Revert writes `distribution = "app"` and restores the gate bytes when a manifest exists. It
works with or without a backup, on any channel.

---

## Repository layout

```
PhoenixPatcher/
├─ src/PhoenixPatcher/     the C# WinForms application
├─ tools/                  build, packaging, release and helper scripts
├─ assets/                 brand images embedded into the exe
├─ docs/                   deep dives (Portuguese) on the launcher and the patcher
├─ analysis/               reverse-engineering scripts, disassembly and screenshots
├─ dist/                   build output, git-ignored
├─ backups/                copies of Discord config taken before changes, git-ignored
└─ LICENSE                 MIT
```

### `src/PhoenixPatcher/`

| file | role |
|---|---|
| `Program.cs` | entry point; `--cli` switches to console mode, otherwise starts the form |
| `MainForm.cs` | the window: detection, picker, install / revert / reapply, logging |
| `Cli.cs` | every `--cli` command |
| `PhoenixPatcher.csproj` | net48, x64, deterministic build, embedded assets |
| `app.manifest` | `asInvoker`, per-monitor v2 DPI awareness |
| `App.config` | optional; the DPI mode already comes from the manifest |

**`Core/`** — no UI references, testable on its own:

| file | role |
|---|---|
| `PhoenixInstaller.cs` | detect channels, read builds, copy payload, write pointers, revert |
| `PayloadArchive.cs` | the 7z password, version parsing, extraction through `7zr` |
| `PeImage.cs` | PE parsing: sections, RVA↔offset, `.pdata` function bounds |
| `AccessGatePatcher.cs` | the locator described above, patch, verify, revert bytes |
| `PackagingManifest.cs` | reads and rewrites `discord-packaging.json` |
| `VersionResourcePatcher.cs` | rewrites `RT_VERSION` strings in place |
| `AppInfo.cs` | the version stamped by the csproj, shown in the header and `--version` |

**`Ui/`** — every pixel is drawn in code, no system theme, no external fonts:

| file | role |
|---|---|
| `Theme.cs` | palette and fonts: `#070709` base, `#0D0D11` surfaces, `#E01E37` ember |
| `Icons.cs` | 24-unit vector glyphs in the Font Awesome idiom |
| `PhoenixMark.cs` | the drawn phoenix and the badge, used when no logo file exists |
| `Surfaces.cs` | cards, header bar, rounded panels |
| `FlatButton.cs` | buttons, hover and press states, GDI text |
| `InstallList.cs` | the installation list |
| `Widgets.cs` | picker, meter, drag-to-move window |
| `BrandAssets.cs` | loads `logo.png` / `icon.png`, falling back to the vector |
| `IconWriter.cs` | writes `phoenix.ico` from PNG or vector (used by `--icon`) |
| `ConfirmDialog.cs` | themed confirmation, so no white dialog appears mid-window |

### `tools/`

| file | role |
|---|---|
| `make-dist.ps1` | builds, stages the exe and `7zr`, packs the payload, writes the release zip |
| `release.ps1` | clean-tree check, version check, build, tag and upload through `gh` |
| `apply-phoenix.ps1` | the same install flow without the GUI, useful for scripting |
| `capture-window.ps1` | screenshots the running window (`PrintWindow`), used for docs |
| `7zr.exe` | public-domain standalone 7z unpacker, shipped beside the exe |

### `analysis/`

Reverse-engineering evidence, kept so the next person does not have to rediscover it:

| file | role |
|---|---|
| `gate_probe.py` | capstone probe: anchor → `lea` → host → candidate functions |
| `dis-101321.txt`, `dis-101497.txt` | host-function disassembly of both getter shapes |
| `pe_info.py`, `find_refs.py`, `func_at.py`, `callers.py` | PE and cross-reference helpers |
| `locate_gate.py`, `patch_va.py`, `dump_region.py` | address-level experiments |
| `enum_*.py`, `strings.py`, `grep_strings.py`, `scan_strings.py` | string and enum extraction |
| `sqlite_probe.py`, `match_experiments.py` | launcher database and payload experiments |
| `ui-final.png` | the screenshot in this README |

### `docs/`

`phoenix-anatomy.md` documents the launcher, the payload and the gate; `phoenix-patcher.md`
documents the patcher's behaviour, packaging and limits. Both are in Portuguese — the code and
this README are the English source of truth.

---

## Build from source

Requirements: [.NET SDK](https://dotnet.microsoft.com/download) 8 or newer. No Visual Studio,
no Framework 4.8 developer pack — the reference assemblies are restored from NuGet.

```powershell
git clone https://github.com/zuvsck/PhoenixPatcher.git
cd PhoenixPatcher
dotnet build src\PhoenixPatcher\PhoenixPatcher.csproj -c Release
```

Output: `src\PhoenixPatcher\bin\Release\net48\PhoenixPatcher.exe`, with `7zr.exe` and the brand
images copied beside it.

The build is deterministic: the same source and version produce the same SHA-256. Assets are
embedded, so the exe is self-contained; `assets\` only has to travel when you want to swap the
logo without recompiling.

```powershell
# sanity check
.\src\PhoenixPatcher\bin\Release\net48\PhoenixPatcher.exe --cli --version
```

### Brand files

| file | where it appears | suggested |
|---|---|---|
| `assets\logo.png` | header of the window | 512×512+, transparent |
| `assets\icon.png` | taskbar, alt-tab, Explorer | 256×256, simplified |

`icon.png` is optional; `logo.png` covers both roles when it is the only file. The exe icon is
baked into the binary, so after changing the art regenerate it and rebuild:

```powershell
.\src\PhoenixPatcher\bin\Release\net48\PhoenixPatcher.exe --cli --icon assets\phoenix.ico
dotnet build src\PhoenixPatcher\PhoenixPatcher.csproj -c Release
```

---

## Packaging a payload

The repository never holds a Phoenix build. To package one you need a machine where Phoenix is
installed — the payload is Discord's, not ours.

```powershell
# newest build under %LOCALAPPDATA%\Discord
powershell -ExecutionPolicy Bypass -File tools\make-dist.ps1

# a specific build folder
powershell -ExecutionPolicy Bypass -File tools\make-dist.ps1 -Payload "C:\...\phoenix-2.0.101497"

# an archive you already have
powershell -ExecutionPolicy Bypass -File tools\make-dist.ps1 -Payload "C:\...\Data-2.0.101497.7z"

# just the small updater zip, on a machine with no Phoenix at all
powershell -ExecutionPolicy Bypass -File tools\make-dist.ps1 -ExeOnly
```

Output in `dist\`:

| file | size | contents |
|---|---|---|
| `PhoenixPatcher.exe` | 1.1 MB | the patcher |
| `7zr.exe` | 589 KB | unpacker |
| `Data-<payload>.7z` | 182 MB | the payload, LZMA2 + AES-256, header encrypted |
| `PhoenixPatcher.<version>.zip` | 184 MB | the three above, flat |

An existing `Data-<payload>.7z` is reused, so rebuilding after a code change takes seconds
instead of six minutes. `-ForcePayload` recompresses.

The archive is built from inside the payload folder, so entries are flat: extracting it into
the build root yields the build itself, not `Data\` inside it. On install the patcher unpacks
into `phoenix-extracting-<random>` and renames the folder to `phoenix-<version>` at the end —
676 MiB written once, about 13 seconds. If that version is already installed, nothing is
unpacked and the existing build is reused (about 2 seconds).

The password is compiled into the patcher. That is **obfuscation, not secrecy**: anyone with a
hex editor can recover it. What it buys is a smaller archive and a payload that cannot be
opened with a double click.

`7zr.exe` travels beside the exe on purpose. Writing an executable out of the binary at runtime
and starting it is exactly the pattern antivirus heuristics call a dropper; a plain unpacker
that the user can see is the boring, reliable shape.

| format | size | write | read back |
|---|---|---|---|
| raw folder | 676 MB | plain copy | — |
| zip (Deflate) | 268 MB | 30 s | 5 s |
| 7z LZMA2 + AES-256 | 182 MB | 4–6 min | 13 s |

---

## Releasing

Version lives in one place — `<Version>` in `src\PhoenixPatcher\PhoenixPatcher.csproj`. The
header, `--version` and the release archive names all read from it; the PE file version is the
same number padded to four fields.

```powershell
# 1. bump <Version> in the csproj
# 2. commit
# 3. release
powershell -ExecutionPolicy Bypass -File tools\release.ps1
```

`release.ps1` refuses to run when the tree is dirty, when the tag already exists locally or on
the origin, or when the exe does not report the version being released. It then builds both
packages and uploads them with `gh`:

| asset | contents |
|---|---|
| `PhoenixPatcher.<version>.zip` | full bundle — send this to someone who has never installed Phoenix |
| `PhoenixPatcher.<version>-exe.zip` | patcher + `7zr`, for updating an existing bundle |

Tag: `v<version>`. Notes default to the commit subjects since the previous tag.

### Shipping a new payload

The payload version moves independently of the patcher version. When Discord ships a new
Phoenix build:

1. `--locate` the new client. `patchable` means the locator still matches; if it reports
   `decision function not found`, `Core/AccessGatePatcher.cs` needs a new shape and
   `analysis/gate_probe.py` is where the disassembly comes from.
2. `make-dist.ps1 -Payload "<new build folder>"` — the new `Data-<payload>.7z` replaces the old
   one in `dist\` and the old archive is removed.
3. Bump `<Version>`, commit, run `release.ps1`.

The patcher version only has to move when the code moves; the payload version lives in the
`Data-*.7z` name and in the release notes.

---

## Command line

```
PhoenixPatcher.exe --cli --list
PhoenixPatcher.exe --cli --version
PhoenixPatcher.exe --cli --channel stable --payload "C:\...\phoenix-2.0.101497"
PhoenixPatcher.exe --cli --channel stable --payload "C:\...\Data-2.0.101497.7z"
PhoenixPatcher.exe --cli --channel canary --revert
PhoenixPatcher.exe --cli --channel canary --gate-only
PhoenixPatcher.exe --cli --locate "C:\...\phoenix-2.0.101497\Discord.exe"
PhoenixPatcher.exe --cli --icon assets\phoenix.ico
```

| flag | value | effect |
|---|---|---|
| `--cli` | | console mode; must come first |
| `--list` | | print detected channels, distributions and builds |
| `--version` | | print the patcher version |
| `--channel` | `stable` \| `ptb` \| `canary` \| `development` | target installation |
| `--payload` | folder or `.7z` | build to install |
| `--revert` | | back to Electron |
| `--gate-only` | | patch the active build, copy nothing |
| `--locate` | exe path | read-only locator probe: RVA, VA, state |
| `--icon` | png path | regenerate `phoenix.ico` from brand art |
| `--mark` | png path | render only the drawn mark, for checking the logo |
| `--no-bypass` | | skip the gate patch |
| `--no-identity` | | skip the `RT_VERSION` rewrite |
| `--no-launch` | | do not start the client afterwards |

`--cli` output needs a console: from PowerShell use
`Start-Process -RedirectStandardOutput`, because a Windows-subsystem exe has no console of its
own to attach to.

---

## Troubleshooting

| symptom | cause | fix |
|---|---|---|
| `decision function not found` | the build's getter shape changed | run `--locate` on that exe and open an issue with the output; install the bundled payload instead |
| "No Access" still appears | client updated itself to an unpatched build | **Reapply bypass** |
| client closes, Electron opens | the switch-back handoff | Install again; the patcher archives the old handoff |
| `no build found` | payload not beside the exe | extract the release zip flat; `Data-*.7z` and `7zr.exe` must share the folder with the exe |
| `7zr.exe not found` | unpacker missing | keep `7zr.exe` next to the exe |
| antivirus flags the patcher | unsigned exe that writes a 676 MB client to disk | expected; allow it or build from source yourself |
| voice / video off | the payload was trimmed | use the full payload — `discord_media_core.dll` is required |
| empty window on a scaled monitor | per-monitor DPI mismatch | use the current build; DPI mode comes from `app.manifest` |
| `Access is denied` on install | the channel is still running | close it, or let the patcher do it |

Logs are the pane at the bottom of the window; every step prints there with the exact path it
touched.

---

## How to help

The most useful contribution is **coverage of new builds**. Discord ships Phoenix every few
days and the locator has to keep up.

- **Validate a build.** Run
  `PhoenixPatcher.exe --cli --locate "<build>\<Channel>.exe"` and report the version, `rva` and
  `state` in an issue. If it says `patchable`, the rule still works; if it says
  `decision function not found`, that build needs work.
- **Test a channel.** Install, use it for a day, revert, install again. Bugs on PTB or
  development are the ones that reach the smallest audience and the least testing.
- **Improve the locator.** `Core/AccessGatePatcher.cs` is self-contained; the disassembly in
  `analysis/` gives you the shapes to test against.
- **Translate.** `docs/` is Portuguese; an English pass would help half the readers.
- **Polish the UI.** Every control in `Ui/` is hand-drawn on purpose — no system theme — and
  small improvements there are easy to review.
- **Report false positives.** If an antivirus flags the release, note the engine and version.

Before opening a pull request: `dotnet build -c Release` has to be warning-free, and the binary
should stay deterministic.

---

## Known limits

- The patch is **per build**. An update replaces the executable and the bypass is lost until
  **Reapply bypass**.
- Electron mods (`app.asar`) do not apply to Phoenix; the client ignores that file.
- The patch invalidates the client's Authenticode. The Krisp host check still passes
  (`krisp: host is signed by Discord`), so no functional loss has been observed.
- The crash-handler helper is copied, not re-signed.
- A Phoenix build can only be produced on a machine where Phoenix is installed; the repository
  never carries one.
- Windows SmartScreen will warn about the patcher until it earns reputation. The exe is not
  code-signed.

---

## License

MIT — see [LICENSE](LICENSE). Discord, Discord PTB, Discord Canary and Discord Development are
trademarks of Discord Inc. This project is not affiliated with Discord. The Phoenix client
remains Discord's software; the patcher only copies and points at it.
