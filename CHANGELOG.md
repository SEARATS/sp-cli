# Changelog

## Unreleased

- Check the startup marker with `game-status`. After an interrupted launch, close Sea Power and run `launch --keep-mods --confirm` to retain the selected mods for this start. The CLI backs up the old marker before Steam starts. It leaves mod settings and future recovery prompts intact.

## Game Bridge 0.2.10 and CLI 0.2.5 | 2026-12-16

- Enabling SP-CLI in the mod manager starts the bridge. The old enabled.txt marker is ignored. Disable the mod in the manager to turn off the command queue.
- Scenario launches now wait for the active bridge session, including Workshop installations.

## Game Bridge 0.2.9 and CLI 0.2.4 | 2026-12-16

- Preview a screenshot plan with bake-screenshots --ini FILE.ini. Add --output DIRECTORY --confirm to bake named Encyclopedia views using the framing and aspect ratio in the INI.
- Portable editor hosts can prepare a starting workspace, keep installed extensions across launches and inspect a local editor bundle.
- The Workshop package contains the game bridge. Download the Windows CLI separately from GitHub. To opt in, create an empty enabled.txt beside the bridge DLL and restart Sea Power.

## Game Bridge 0.2.8 and CLI 0.2.3 | 2026-12-05

- Save a full-resolution PNG or JPEG with `screenshot --output`. Add `--hide-hud` in a mission to hide the HUD for the captured frame. The command also works while paused and refuses to overwrite an existing file.
- `wait-control --where` returns the first UI snapshot containing matching controls, including the IDs needed to act on them.

## 0.2.7 game bridge and 0.2.2 CLI unreleased

- Follow a mission unit with a ship-relative camera. Record the game at 1× to an MP4 with an optional HUD. Finish after a duration, a matching log event, or a stop command.
- Verified on Sea Power 0.9.3-261116 with a moving Sacramento and Spruance. Checked a full payout and breakaway, camera reset, fixed-duration export, early stop, stale log exclusion and existing-file protection.

## 0.2.6 game bridge and 0.2.1 CLI unreleased

- Source consumers now import `SpCli.GameBridge`, `SpCli.Cli`, and
  `SpCli.Workshop`. Existing installations keep the same plugin ID and command
  queue.
- Verified the Release build, game installation lookup, and query preset listing.

## 0.2.5 game bridge unreleased

- Moved the bridge and CLI to `SEARATS/sp-cli` with their source history.
- Pinned the shared UI and game bindings as standalone submodules.
- The command, bridge DLL and local command queue retain their existing names.
- Verified the standalone Release build against Sea Power `0.9.3-261116` and
  exercised the CLI's installation diagnostics and offline queries.

## 0.2.4 game bridge unreleased

Keel can start the bridge during loading. The bridge waits for the first live
Noesis view before installing its briefing and combat hooks. Enable Sea Power
Game Bridge in the game's mod list and keep its local `enabled.txt` marker.
Verified on Sea Power `0.9.3-261116` with Keel `0.8.2` by opening the stock
Spruance VLS in the encyclopedia, closing its reference card through the CLI,
and capturing the rendered ship.

## 0.2.3 game bridge unreleased

- The game bridge checks for an active campaign through a generated native singleton binding.
- The mod embeds bindings generated from the pinned sp-internals submodule.
  Verified by Release build and offline member resolution against Sea Power `0.9.3-261116`.

## 0.2.2 unreleased

- Uses the renamed `Controls`, `Settings`, and `UI` projects and namespaces.


## 0.2.1 unreleased

- Builds shared UI from the pinned `SEARATS/sp-controls` submodule.
- Initialize dependencies with `git submodule update --init --recursive`
  before building this checkout.
- Verification passed for the migrated Release solution build.

Version 0.2.0 (unreleased) adds optional R.A.T.S. Keel interoperability. `keel status`
reads the loader state; `keel report` reads its report; `keel open` and `keel close`
control the report window. Inspection, status and screenshots include Keel state.
UI-changing actions refuse to run while Keel is starting or its report covers the
game, preventing invisible clicks through that window. Keel is not a dependency
of the bridge. `logs` also includes Keel's log, session, report and crash stack;
it works after the game has stopped. The CLI detects stale bridge sessions left
by a crash and directs the caller to those diagnostics.
