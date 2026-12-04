# Credits

The engine in `engine/` is **not** the work of this pack. It is here because it
is the program that runs the game, and its license requires its source to
travel with it.

- **VIctory** — the original Xbox Series compatibility layer that everything
  here stems from.
- **deVIant** — the fork for GPUs without native mesh shaders. The engine in
  `engine/` is that project: the graphics host, the D3D12 translation, the
  portable mesh path, the notes and the measurements are all theirs.

## What this pack adds

Only this, and nothing else:

- keyboard button prompts and mouse look in the engine
- `bindings.ini` support, so the keys can be changed without a rebuild
- the launcher (`VonsI.cmd`, `launcher/`) and this documentation

Those changes sit inside the engine's own files, so they carry the same license
as the rest of it.

## License

**GNU General Public License v3** — see `LICENSE`. That file is the official,
unmodified license text; there is no second license and no different terms
anywhere in this repository. The complete corresponding source of the engine
ships with it in `engine/`.

No game files are distributed with this repository, and none are needed to
build the engine.
