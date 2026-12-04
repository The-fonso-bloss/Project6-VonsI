# Credits

The engine in `engine/` is **not** the work of this pack. It is here because it
is the program that runs the game, and its license requires its source to
travel with it.

- **VIctory** — the original Xbox Series compatibility layer that everything
  here stems from.
- **deVIant** — the fork for GPUs without native mesh shaders. The engine in
  `engine/` is that project: the graphics host, the D3D12 translation, the
  portable mesh path, the notes and the measurements are all theirs.

## What this pack does

On its own the engine is not playable on a desktop and not packaged for anyone
who just wants to play. This pack is that missing half:

- **Keyboard play.** The game's button prompts are rewritten to show the key
  you actually use, so it says `Shift` instead of "A" and `Esc` instead of
  "Menu". Mouse look is wired in, with sensitivity and Y-inversion as
  settings, and the sprint key behaves like a held trigger.
- **Keys you can change.** `bindings.ini` is written on the first run: one line
  per button, several keys per button. Edit the file, restart, done — no
  rebuild, no recompile.
- **One double-click to play.** The launcher finds your own game folder once
  and remembers it, installs Rust if it is missing, builds the engine the first
  time and starts the game. A single-file installer wraps the whole pack for
  people who do not want to see a folder of files at all.
- **Documentation that is actually useful.** Setup, resolution behaviour,
  controls, and the honest limits on low-end Pascal cards — including which
  ones were tested and which crash — in English and Arabic.

Those keyboard changes live inside the engine's own files, so they are under
the same GPL v3 license as the rest of it.

## License

**GNU General Public License v3** — see `LICENSE`, the official unmodified
text. The engine is GPL v3, so everything built on it is too; there is no
second license and no different terms anywhere in this repository. The complete
corresponding source ships with it in `engine/`.

No game files are distributed with this repository, and none are needed to
build the engine.
