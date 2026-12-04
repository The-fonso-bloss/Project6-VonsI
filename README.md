# VonsI — Project 6 on a PC

Run **Project 6** on a normal Windows PC, with a keyboard and a mouse, on
graphics cards that were never meant to run it.

This pack is a launcher plus a ready-to-build copy of the experimental
**deVIant** engine (a fork of **VIctory**), with keyboard button prompts,
`bindings.ini` support and the settings that were found to work on an older
NVIDIA card.

**No game files are included.** You have to supply your own copy — see
[What you need](#what-you-need).

---

## Tested on my own PC, with my own specs

Everything here — every setting, the keyboard layout, the resolution modes,
the frame rates — was set up and run on **my own PC**, on my own desk. Not a
rented machine, not a virtual machine, not somebody else's benchmark run.

| Part | What I run |
| --- | --- |
| CPU | AMD Ryzen 7 5700X |
| GPU | ASUS ROG Strix GeForce GTX 1070 OC, 8 GB (Pascal) |
| RAM | 32 GB DDR4-3600 |
| Graphics API | Direct3D 12, hardware rendering |
| Console profile | Xbox Series S |
| Output | 1280 × 720 scene targets, 1920 × 1080 swap chain |
| Frame generation | none |

If it runs here, it runs on the cards in the next section. If your card is
weaker than the one above, expect less.

---

## Which graphics card

### The card I recommend for this: GeForce GTX 1070, 8 GB

If you are buying in the low-end and want to run this, the GTX 1070 8 GB is
the card I would pick — and the one all of the above was proven on:

- **8 GB of VRAM** is the real requirement here. 4 GB cards run out of memory
  before anything else goes wrong.
- **Pascal has no native mesh shaders**, which is exactly the case this
  engine's portable path was written for. The card is the target, not a
  compromise.
- It is cheap second-hand, quiet, and drives 720p scene targets without
  trouble.

### Cards of the same class (same rendering path)

| Card | Notes |
| --- | --- |
| GeForce GTX 1060, 6 GB | Same Pascal path. 6 GB is the floor I would try. |
| GeForce GTX 1070 / 1070 Ti | The tested class — the 1070 OC 8 GB is the PC above. |
| GeForce GTX 1080 / 1080 Ti | Same path, more headroom. |

### Newer cards

RTX 20 / 30 / 40 series and Radeon RX 6000 / 7000 have native mesh shaders,
so they do not need this path at all. **Nothing here was tested on them.**

### Known to go wrong

- **Radeon RX 580 (Polaris)** — the first cutscene crashes for other people;
  the report is tracked upstream. Not recommended.
- Cards with **4 GB or less** — expect out-of-memory failures.

---

## What you need

1. **Windows 10 or 11, 64-bit.**
2. **Your own copy of Project 6** for Xbox Series — the folder that contains
   `game_scarlett_master.exe`. This repository ships none of it, and you must
   own the game to use it.
3. **Rust** — install from <https://rustup.rs>.
4. **Visual Studio Build Tools** with *Desktop development with C++* — this
   supplies the linker Rust needs on Windows.

## How to play

1. Put your game folder in `game\` (so that `game\game_scarlett_master.exe`
   exists). Or set `VICTORY_GAME_DIR` to wherever your copy lives.
2. Double-click **`build.cmd`** once. It compiles the engine and stops. First
   build takes a few minutes.
3. Double-click **`launcher\VonsI.cmd`**.

The launcher prints its name, checks your files and the engine, then starts
the title. Nothing else to configure.

### Resolution

| Launcher | Window |
| --- | --- |
| `launcher\VonsI.cmd` | 1920 × 1080 |
| `launcher\VonsI-1080p.cmd` | 1920 × 1080 |
| `launcher\VonsI-720p.cmd` | 1280 × 720 |

The resolution only sets the reported mode and the window size. The title
draws its scene at its own internal size, so 720p does **not** raise the frame
rate — pick it only if you want a smaller window.

## Controls

`bindings.ini` is written on the first run into `data\bindings.ini`. Edit it
while the game is closed; the next launch uses it. Multiple keys for one
button are separated by commas.

| Gamepad button | Keyboard / mouse |
| --- | --- |
| Move | `W` `A` `S` `D` |
| A (accept / jump) | `Shift`, `Enter` |
| B (back) | `R`, `Backspace` |
| X | `Space` |
| Y | `F` |
| LB | `Tab` |
| RB | `Q` |
| LS (sprint) | `Ctrl` |
| RS | middle mouse button |
| LT | right mouse button |
| RT | left mouse button |
| Menu | `Esc` |
| View | `V` |
| D-pad | arrow keys |

The on-screen button prompts follow these keys, so what the game shows you
matches your keyboard. Turn the mouse look, sensitivity and Y inversion on or
off with `VICTORY_MOUSE_LOOK`, `VICTORY_MOUSE_SENS`, `VICTORY_MOUSE_INVERT_Y`.

## If it goes wrong

| Symptom | What to do |
| --- | --- |
| “No Project 6 files found” | `game\` is missing `game_scarlett_master.exe`, or `VICTORY_GAME_DIR` points elsewhere. |
| “The engine is not built yet” | Run `build.cmd` and read its output. |
| `build.cmd` says Rust was not found | Install from <https://rustup.rs>, reopen the window, try again. |
| Linker errors during the build | Install Visual Studio Build Tools with *Desktop development with C++*. |
| Very low frame rate | This is an experimental engine on old hardware. Close other GPU users, keep the pipeline cache, and read `engine/README.md` for the switches that were measured. |
| Crash on the first cutscene | Known on Radeon RX 580. |

## What this is built on

- The engine source, its notes and its measurements are in `engine/`.
- Credits for the people whose work this stands on: [CREDITS.md](CREDITS.md).
- License: **GNU GPL v3** — see [LICENSE](LICENSE). The full source is in this
  repository, as the license requires.

This is an experimental compatibility layer. It is not finished, it is not a
port, and it is not affiliated with the console maker or with the publisher of
the game. Only play it with a copy you own.
