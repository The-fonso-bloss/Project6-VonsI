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

### The card I run: GeForce GTX 1060, 6 GB

If you are buying in the low-end and want to run this, the GTX 1060 6 GB is
the card I would pick — it is the one I run, and all of the above was proven
on it:

- **6 GB of VRAM** is the real requirement here. 4 GB cards run out of memory
  before anything else goes wrong.
- **Pascal has no native mesh shaders**, which is exactly the case this
  engine's portable path was written for. The card is the target, not a
  compromise.
- It is cheap second-hand, quiet, and drives 720p scene targets without
  trouble.

### Cards of the same class (same rendering path)

| Card | Notes |
| --- | --- |
| GeForce GTX 1060, 6 GB | The card above — the floor I would try. |
| GeForce GTX 1070 / 1070 Ti | Same Pascal path, more headroom. |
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
That is everything. Rust and the Visual Studio C++ tools are installed for you
the first time they are needed, and you are asked before anything is
downloaded.

## How to play

1. Download this repository (**Code → Download ZIP**) and extract it.
2. Double-click **`VonsI.cmd`** in the top folder.

That is the whole thing. The first run asks once where your Project 6 folder
is — you can drag the folder into the window instead of typing — remembers it
in `data\game-dir.txt`, installs Rust if it is missing, builds the engine, and
starts the game. Every run after that goes straight to the game.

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

The resolution only sets the reported mode and the window size. The title
draws its scene at its own internal size, so 720p does **not** raise the frame
rate — pick it only if you want a smaller window.

The files in `launcher\` and `build.cmd` still work on their own if you would
rather do the steps by hand; `VonsI.cmd` never needs them.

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
| Crash on the first cutscene | Known on Radeon RX 580. |

## Reporting it on PortWatch Lab

The community tracker <https://portwatch-vi.xyz> scores these builds on one
leaderboard, and the **Lab** on it is where the score comes from: testers run a
build on their own PC and report how far it got, how fast, how it looks and how
much memory it took.

Its rules decide two things here:

- **It measures 1440p upscaled to 4K, with no frame generation**, and asks for a
  4K screenshot of the world with the fps overlay showing. This pack opens a
  1920 × 1080 window, so it would be scored at the wrong output size. Set the
  output before you start:

  ```
  set "VICTORY_DISPLAY_MODE=3840x2160"
  VonsI.cmd
  ```

  Turn DSR / VSR on as well and set Windows itself to 3840 × 2160: the title
  draws at the desktop's size.
- **The repository only.** The Lab takes a GitHub repository, never a download
  link, and game files posted there are deleted. Point it at this repository;
  it still needs your own copy of the game, as everywhere else.

Report a build at <https://portwatch-vi.xyz/lab/>, and nominate a missing one
with **Nominate** on the same page.

## Help wanted

The gaps I cannot close alone, in the order they hurt:

- **A 3 GB card.** `play-3gb.cmd` is as far as this engine goes below 4 GB, and
  it was never run on one. If you have a 1060 3 GB, that report is the one I
  want: `logs\crashes.log` and where it stopped.
- **Radeon RX 580.** The first cutscene crashes for other people; the report is
  tracked upstream and needs someone who can reproduce it.
- **Cards of 4–5 GB.** Whether the reduced budget is enough to reach the world
  at all.
- **Languages.** `README.ar.md` is mine; a third language is welcome if it can
  be kept in step.

Open an issue with your card, your driver version and `logs\crashes.log`.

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
