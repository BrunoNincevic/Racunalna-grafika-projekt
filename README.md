# Soul Release (working title)

One-screen 2D arena brawler in a ruined cathedral graveyard, built with Stride 4.4.3 (code-first, no Game Studio scenes).

![Milestone 1](docs/milestone1.png)

## Run it

1. Install Git + Git LFS, the .NET 10 SDK and Visual Studio 2026 Community (".NET desktop development" workload).
2. Clone the repo, then run `git lfs pull` once if the PNGs look broken.
3. Open `SoulRelease.sln` in Visual Studio and press **F5** (or run `dotnet run --project SoulRelease`).

Stride is downloaded from NuGet on the first build, so the Stride Launcher is optional.

## Controls

| Action | Keyboard | Gamepad |
|---|---|---|
| Move | A / D or arrows | Left stick / D-pad |
| Jump (hold for higher) | Space, W, Up or K | A |
| Drop through a platform | S + Jump | Down + A |
| Light slash | J or left mouse | X |
| Heavy attack | I or right mouse | Y |
| Dash | L or Shift | B or RB |
| Soul Release | E or O | LB |
| Show hitboxes | F1 | |
| Restart | R | |
| Fullscreen | F11 or Alt+Enter | |

## Where things are

| Folder | What lives there |
|---|---|
| `SoulRelease/Code/Game` | Game loop (`SoulGame`), `GameClock` (use `GameClock.Delta` for all gameplay), `GameEvents`, input |
| `SoulRelease/Code/Physics2D` | Boxes, tile map, one-way platforms, movement and collision |
| `SoulRelease/Code/Player` | The Ashen Duelist controller and `SoulOrb` (Soul Release; tune it in the `soul` block of player.json) |
| `SoulRelease/Code/Combat` | Hitboxes, hits, hitstop, projectiles (`Content/data/projectiles.json`) |
| `SoulRelease/Code/Enemies` | Enemies: `brain` in enemies.json picks the behaviour (`chaser` Ghoul/Brute, `flier` Wraith, `caster` Bone Caster, `dummy`) |
| `SoulRelease/Code/Waves` | `WaveDirector`: runs the 20 waves in `Content/data/waves.json`, then endless |
| `SoulRelease/Code/Upgrades` | `UpgradeSystem`: rolls 1-of-3 boons after each wave from `Content/data/upgrades.json`; effects change player.json numbers by path |
| `SoulRelease/Code/Presentation` | Sprites, animation, the 640x360 pixel renderer, placeholder arena art |
| `Content/data` | `player.json`, `enemies.json`: all tuning numbers, animations and hitboxes |
| `Content/levels/arena.txt` | The arena drawn in text: `#` stone, `=` one-way platform, `P` player, `S` walker spawn, `F` flier spawn |
| `Content/sprites` | PixelLab frames, one folder per animation |

## Swapping in new sprites

Art and gameplay are separate. To replace a character's sprites, put the new frame folders under `Content/sprites/<character>/` and edit only the `sprites` block in its JSON (folder names, fps, and `pivot` = the feet point inside a frame). Collision boxes (`body`, `hitbox`) are their own rectangles and don't change with the art. Attack `activeFrames` may need a nudge if the new swing hits on a different frame.

## Testing without a keyboard

`SoulRelease.exe --autoplay` lets a simple bot fight for 15 seconds and then stand still until it dies. It saves what the window shows as `autoplay_*.png` (plus `autoplay_result.txt`) next to the exe and quits.

Extra test flags: `--wave 5` starts at wave 5, `--god` keeps the hero at full health, `--check-upgrades` applies every upgrade once and writes `upgrade_check.txt`. Example: `SoulRelease.exe --autoplay --god --wave 5`.

## Working together

- `main` always builds and runs.
- One branch per task (`bruno/soul-release`, `friend/ghoul-ai`), merged with a pull request after the other person has a look.
- Pull `main` often. `GameEvents.cs` and the JSON files are shared: say so before changing them.
