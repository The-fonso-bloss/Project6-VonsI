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
| CPU | AMD Ryzen 5 3600 |
| GPU | GeForce GTX 1060, 6 GB (Pascal) |
| RAM | 16 GB DDR4 |
| Graphics API | Direct3D 12, hardware rendering |
| Console profile | Xbox Series S |
| Output | 1280 × 720 scene targets, 1920 × 1080 swap chain |
| Frame generation | none |

If it runs here, it runs on the cards in the next section. If your card is
weaker than the one above, expect less.

---

## Which graphics card

### What runs it

**6 GB of VRAM** is the real requirement — 4 GB cards run out of memory before
anything else goes wrong — and Pascal has no native mesh shaders, which is the
case this engine's portable path was written for.

| Card | Notes |
| --- | --- |
| GeForce GTX 1060, 6 GB | What I run, and the floor I would try. |
| GeForce GTX 1070 / 1070 Ti | Same Pascal path, more headroom. |
| GeForce GTX 1080 / 1080 Ti | Same path, more headroom. |
| RTX 20 / 30 / 40, RX 6000 / 7000 | Native mesh shaders, so this path is not used. **Not tested here.** |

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
That is everything. Rust and the Visual Studio C++ tools are installed for you
the first time they are needed, and you are asked before anything is
downloaded.

## How to play

1. Download this repository (**Code → Download ZIP**) and extract it.
2. Double-click **`VonsI.exe`** in the top folder.

That opens the window: **Change** under *Game folder* points it at your own
copy (the folder that contains `game_scarlett_master.exe`), *Setup* sets the
resolution, the card preset and the mouse, and **PLAY** starts it. Everything
is remembered in `data\launcher.ini`.

The **Quick settings** panel on the Play page shows the four things people
change most — input, graphics level, resolution and whether the shaders are
built — and opens with a click into controls (keyboard and mouse, or a
controller), graphics level, resolution, mouse look and invert Y, with *All
settings* going to the full page. The controller choice writes
`VICTORY_CONTROLS=pad` plus gamepad prompts, which the engine already reads.

The card preset reads your video memory and sets itself: 4 GB gets 1024 MB for
render targets and 800 MB of textures, 6 GB gets 1536 and 1200, 8 GB gets 2048
and 1600. *Setup* shows the four parts of your PC at the top and has an
**AUTO-SET FOR MY CARD** button to do it again after a hardware change. The
resolution is yours to pick; nothing else needs touching.

**`VonsI.cmd`** does the same without a window and reads the same
`data\launcher.ini`; use it if you prefer a command file, or if the window
cannot start on your machine. Its first run asks once where your Project 6
folder is — you can drag the folder into the window instead of typing — and
remembers it in `data\game-dir.txt`.

Either way the first start installs Rust if it is missing, builds the engine,
and starts the game. Every run after that goes straight to the game.

If your copy is already unpacked inside the repo, put it in `game\` (or set
`VICTORY_GAME_DIR`) and you are not asked anything.

### The shortcut, and removing the pack

The installer puts a **VonsI** shortcut with the VI icon on your desktop, and
installs into `%LOCALAPPDATA%\VonsI`. The shortcut is the only thing you need
to remember.

To remove the pack, run `Uninstall.cmd` in that folder. It deletes the folder
and the desktop shortcut, and nothing else: your Project 6 folder is never
touched, and only the saved settings in `data\` (your remembered game folder
and `bindings.ini`) go with it.

### Resolution

| File | Window |
| --- | --- |
| `VonsI.cmd` (the one you double-click) | 1920 × 1080 |
| `launcher\VonsI.cmd` | 1920 × 1080 |
| `launcher\VonsI-720p.cmd` | 1280 × 720 |

The window (`VonsI.exe`) uses the resolution picked in *Setup*, 1920 × 1080 the
first time.

The resolution only sets the reported mode and the window size. The title
draws its scene at its own internal size, so 720p does **not** raise the frame
rate — pick it only if you want a smaller window.

The files in `launcher\` and `build.cmd` still work on their own if you would
rather do the steps by hand; `VonsI.cmd` never needs them.

## Translating the shaders (optional, and it makes runs quicker)

The engine translates every shader the first time it meets one, in the middle of
a run. The big magenta **BUILD SHADERS** button on the main screen runs that same
translator over your own files ahead of time and writes the result to
`cache\shaders`, so the run finds it there instead of waiting. Until it is done
PLAY is not there at all: press Build shaders, wait, and PLAY appears in its
place.

It reads your files and writes only that cache. It takes a few minutes and about
700 MB of disk (measured: 22,778 shaders, 739 MB, 100 seconds on the Ryzen 5
3600 machine), once per engine build. While it runs, the same button becomes a bar: how
many shaders are done, out of how many, and roughly how long is left. When it
finishes the button disappears and only PLAY is left, so it is never a button
that promises work without showing it.

## Updates

The window asks GitHub for the newest release when it starts. When there is one,
a pill appears at the top right — `Update v1.1 · install` — and pressing it
downloads that release's installer and runs it once the window has closed, so
the pack updates itself instead of being fetched and installed by hand. What it
installs is the release's own `VonsI-Setup.exe`, the same file you would have
downloaded. **Setup → Updates** shows the last answer and a *Check again*
button.

A release only offers an update if its tag is a version number (`v1.1`) and it
has the installer attached as a `.exe` asset.

## About, and your own notes

The window's rail has **About**: the version, who made the pack, what it is built
on, the license and the state of the updates. **Setup** shows this PC at the top
— processor, card, memory and Windows — read when the window opens, so a bug
report can start with what the machine actually is.

If a file called `about.txt` sits next to `VonsI.exe`, its plain lines are shown
on the About page, under Made by. Write whatever you want people to read there —
a few lines — and it travels inside the pack and the installer.

A line of the form

```
discord: https://discord.gg/your-invite
```

turns into a **Discord** button on that page, so the invite lives in a text file
instead of inside the program. Lines starting with `#` are ignored, which is why
the shipped `about.txt` keeps the example commented out until you have a real one.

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
| It says `game_scarlett_master.exe` is not in that folder | You picked the folder above the game. Pick the one that contains `game_scarlett_master.exe` directly. |
| The build stopped with an error | Read the lines above it. A `link.exe` or linker error means installing Visual Studio Build Tools with *Desktop development with C++*, then running `VonsI.cmd` again. |
| The Rust install did not finish | Install it by hand from <https://rustup.rs>, then run `VonsI.cmd` again. |
| `dlltool.exe` was not found during the build | Your Rust is the GNU build, which needs MinGW. Install Visual Studio Build Tools with *Desktop development with C++* (the engine builds with Visual Studio), then run `VonsI.cmd` again. |
| A card with 3 GB (GTX 1060 3 GB and the like) | Run `play-3gb.cmd` instead of `VonsI.cmd`: it keeps 1 GB for render targets instead of 3 GB, caps the host copies of textures at 800 MB, spends 85 % of the card's budget on them and opens a 1280x720 window. This is as far as the engine goes below 4 GB; it was not tested on 3 GB hardware. |
| Very low frame rate | This is an experimental engine on old hardware. Close other GPU users, keep the pipeline cache, and read `engine/README.md` for the switches that were measured. |
| It closes by itself and the window disappears | Run `VonsI.cmd` again: when the engine stops, the launcher now copies what happened to `logs\crashes.log` and prints that path. Send the file with your graphics card name; it names the address and the title's last words. |
| Anything else goes wrong | Every run writes down what it did: the window to `logs\launcher-log.txt`, and `VonsI.cmd` to `logs\run.txt`. The Setup page has a **LOGS** card whose **Open** button shows the file; send it with your graphics card name. |
| Crash on the first cutscene | Known on Radeon RX 580. |

## What this is built on

- The engine in `engine/` is the deVIant fork of VIctory, by its own authors:
  the graphics host, the D3D12 translation and the measurements are theirs.
  It is what makes the game run at all.
- What this pack is, is the half that makes it playable on a desktop: keyboard
  button prompts that match the keys you press, mouse look, rebindable keys in
  `bindings.ini`, a launcher that does the whole job in one double-click, a
  single-file installer, and this documentation.
- The people whose work this stands on: [CREDITS.md](CREDITS.md).
- License: **GNU GPL v3** — see [LICENSE](LICENSE). The engine is GPL v3, so
  this pack is GPL v3 as well, and the complete source ships with it. The text
  in `LICENSE` is the official, unmodified license; there is no second license
  and no different terms anywhere in this repository.

This is an experimental compatibility layer. It is not finished, it is not a
port, and it is not affiliated with the console maker or with the publisher of
the game. Only play it with a copy you own.
