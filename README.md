# Soul Release (working title)

2D arena brawler in dark fantasy pixel art, built with Stride 4.4.3 (code-first, no Game Studio scenes). The hero fights 20 waves (then endless ones), picks one of three boons after each, and can send out his soul: enemies go after it, and he can't be hurt or strike until it is back. There are four maps: two that fit on one screen (Cathedral Graveyard, Sunken Crypt) and two bigger ones the camera follows him through (Fallen Abbey, Broken Castle).

![Milestone 1](docs/milestone1.png)

## Run it

1. Install Git + Git LFS, the .NET 10 SDK and Visual Studio 2026 Community (".NET desktop development" workload).
2. Clone the repo, then run `git lfs pull` once if the PNGs look broken.
3. Open `SoulRelease.sln` in Visual Studio and press **F5** (or run `dotnet run --project SoulRelease`).

Stride is downloaded from NuGet on the first build, so the Stride Launcher is optional.

## Maps

The game opens on a menu: W/S picks a line (fight, map, hero, music, sound effects, screen shake, quit), A/D changes the map, the hero, the volume or the screen shake (also in the pause screen), Enter/Space/J confirms; Esc in a fight pauses (MAIN MENU is there), and returns to the menu after dying. It shows your best run on the chosen map. Maps are listed in `Content/data/maps.json`: each names its tile layout (`Content/levels/*.txt`) and its look. A new map = a new layout file + one entry there. `--map crypt` skips the menu.

The Fallen Abbey is bigger than the screen (120x48 tiles) and the camera follows the hero (`Presentation/GameCamera.cs`: looks ahead where he runs, moves up or down when he lands, stops at the edges of the map). Such a map has an extra file named by `"world"` in maps.json, here `Content/levels/abbey_art.json`: which stone the ground is painted with, the walls behind, the far layers, and every piece (tree, scaffold, buttress...) with its place. The platforms you jump up through belong to the pieces (`"walk"`), so moving a piece moves its platform. `--map abbey --autoplay --god --map-shot` saves the whole map as `map_[column]_[row].png`; `--map abbey --autoplay --god --tour` runs the hero over all of it and through the tunnel exits (`tour.txt`).

The Broken Castle (`Content/levels/castle.txt`, 144x60 tiles) works the same way, only all its platforms are in the layout file and `castle_art.json` just dresses it (`"hidden"` zones: stone that isn't painted because a prop stands there; `"down"`: a prop repeated downwards, like the chains). In a layout file `~` is **acid**: it costs the hero one heart, whatever he is doing, and puts him back where he last stood safely (`"acid"` in `player.json`); enemies that walk stay out of it, and one that is knocked in dies and counts as killed. Its colours are the optional `"acid"` block of the art file (`Presentation/AcidPools.cs`). The platform over the pit can only be reached with a jump and an air dash; Ghouls leap to it. `E` marks where bosses rise. `--at 87,53` starts the hero on that tile.

## Controls

| Action | Keyboard | Gamepad |
|---|---|---|
| Move | A / D or arrows | Left stick / D-pad |
| Jump (hold for higher) | Space or K | Cross / A |
| Drop through a platform | S + Jump | Down + Cross / A |
| Light slash: press again to chain down slash > up slash > thrust | J or left mouse | Square / X |
| Up slash | W / Up + J | Up + Square / X |
| Air slash / down-air pogo (bounce off what you hit) | J / S + J in the air | Square / Down + Square (X) |
| Wall slide / wall jump | Hold toward a wall while falling to slide; Jump beside a wall to kick off (also on the way up) | same |
| Climb onto a ledge | Hold toward it (or Jump / Up under a wooden platform); hold S to stay off | same |
| Heavy attack | I or right mouse | Triangle / Y |
| Dash (passes through enemies, even bosses; cuts off any attack at any moment) | L or Shift | Circle, R1 or R2 (B, RB, RT) |
| Soul Release | E or O | L1 or L2 (LB, LT) |
| Pause (resume, restart, main menu, music and sound effects volume, quit) | P or Esc | Options / Menu |
| Menus | W/S, A/D, Enter | Stick or D-pad, Cross / A picks, Circle / B goes back |
| Show hitboxes | F1 | |
| Show how the picture is made, step by step | F2 | |
| Rise again after dying (in a fight: Pause, then Restart) | R | Cross / A |
| Fullscreen | F11 or Alt+Enter (the picture always fills the screen; black bars only on screens that are not about 16:9) | |

PS5, PS4 and Xbox controllers work when plugged in (or paired over Bluetooth). Change their buttons in `Content/data/controls.json`. On-screen hints switch to the controller button names when you use one. `--pad-test --offscreen` checks every button with a pretend controller (`pad_test.txt`).

**The heroes**: the Hollow is the main hero (`"skin"` in `player.json`), the Ashen Duelist can still be picked on the main menu.

**The double jump** is earned during a run: `player.DoubleJump = true` gives it, every new run starts without it. One jump lifts his feet 84 px, both together up to 163 px (`airJump`, `wings` and `wingsAt` in `player.json`). Floor, wall slide and pogo give it back.

## Enemies and bosses

| Enemy | From wave | What it does |
|---|---|---|
| Grave Crawler | 1 | Crawls along its floor. Reaches for the hero's leg, drags him in, bites once and lets go; then it needs a rest. Jump when it rears up |
| Tomb Mite | 1 | A grave spider in a human skull. Circles its ledge and ignores the hero |
| Ghoul | 2 | Runs him down and doesn't give up soon, leaps from platform to platform and now and then forward on level ground (`hop`), claws |
| Wraith | 3 | Flies through stone and always knows where he is. Swoops, vanishes, comes back at another spot |
| Shieldbearer | 3 | Slow; his shield stops everything except while he strikes and just after, a pogo, a blow from below and a cutting dash |
| Bone Caster | 4 | Keeps its distance and throws bone bolts |
| Spitting Skull | 4 | Hovers beside him and spits; stone stops it |
| Ravager | 6 | Fast. Dashes at him, over gaps too, and the dash itself costs a heart (jump over it or dash through it); backs off from his swings and strikes after them |
| Husk Brute | 6 | Slow, no blow moves it. Slams, and sends a wave of stone along the floor |
| Censer Nun | 7 | Never attacks, but hurts to touch. Heals everyone around her: kill her first |
| Bone Priest | 8 | Raises Ghouls and Grave Crawlers, sometimes a Shieldbearer or a Ravager (`rare`), the moment he sees the hero; only killing him stops it |
| **Gormaul**, the Husk Elder | 5, 20 | Boss, on the one-screen maps also in wave 10. Slam, quake and a roar that brings a few stones down |
| **Gormaul**, the Unchained | 15, 20 | A third more health and quicker. Charges and leaps too, brings down more stones, and gets angry when hurt |
| **The Hollow Seraph** | 10 | Boss of the abbey and the castle: the statue wakes and closes the room |

All numbers are in `Content/data/enemies.json`, who comes when is in `waves.json`, with the words on the wave banners (`title`, `titleOn`, `cleared`; the lines that belong to a map are in `maps.json`: `waveLine`, `endlessLine`, `victoryLine`).

**Touching enemies**: the Tomb Mite, Bone Caster, Spitting Skull, Censer Nun and Bone Priest cost a heart (`contactDamage`). The Husk Brute, Gormaul and the Seraph only push the hero away (`contactPush`, the speed of it). All others don't hurt by touch; their blows do (most 1 heart, Husk Brute's slam 2, Gormaul's 3). Nobody can be walked through, only dashed through, or while the soul is out: then the hero is a ghost whom nothing touches, acid included, until the soul is back (`EnemyActor.Solid`; a swooping or unseen Wraith and someone rushing past don't stop him). Dashing through enemies is safe, and so is the short blink after a hit.

**The Grave Crawler** (`EnemyActor.Grab.cs`, numbers in `grab`) hurts only with its grab. A hit on it or on him breaks its hold, and after a grab no crawler at all can take him for 2.5 s. Its frames are made by `tools/make_crawler_grab.py`, its sounds by `tools/make_grab_sounds.py`.

**The Wraith** vanishes after every swoop and comes back at another spot around the hero (`veil` in `enemies.json`, `EnemyActor.Wraith.cs`): unseen it can't hurt him and keeps its distance, but a blow still finds it. **The Ravager** dashes at a hero on its own level, over gaps too (`dash` in `ravager`); his swings hold it off for a second in all (`nerve`), then it comes in anyway. **The Bone Priest** calls the dead the moment he sees the hero, and hits don't stop him: only killing him does. `--moves --tricks-test --map abbey` checks all this and the crawler's grab (`tricks_test_abbey.txt`).

**The Spitting Skull, Ravager, Censer Nun and Bone Priest** (first in waves 4, 6, 7 and 8) only act once they see the hero. All their numbers are in `enemies.json`: the nun's reach and healing speed in `heal`, how many dead the priest may have around him at once in `summon` (he goes on until he is killed), the Ravager's temper in `ravager`, and the healing light and the climb out of the grave in `effects` at the end. Code: `EnemyActor.Skull.cs`, `EnemyActor.Ravager.cs`, `EnemyActor.Support.cs`. `--moves --foes-test --map graveyard` checks their rules (`foes_test.txt`); `--foes ravager,censer_nun --map graveyard` starts a fight with just these. An attack's `sound` in `enemies.json` plays as the blow lands; one with 2 or more damage also throws up dust.

**The Husks** (`Enemies/EnemyActor.Husk.cs`, numbers in `husk` in `enemies.json`): the Husk Brute has to see the hero like the others, no blow moves it, and from a distance it strikes the floor so that a wave of broken stone runs at him (jump over it). Gormaul has moves besides his slam: **quake** (a wave to each side) and **roar**, which brings stones down where dust trickles first, on platforms too, but only when he and the hero are both in the arena (the nave, the great hall; on the one-screen maps everywhere). The stones are drawn by `tools/make_rocks.py`. Only the Unchained (waves 15 and 20) has two more, **charge** (into a wall it leaves him dazed for a moment) and **leap** onto the spot where the hero stood, and from three quarters of his health on he is angry: moves come sooner and the plain slam sends waves as well. A move missing from `husk` is one he doesn't have. Waves and stones are in `Combat/Tremors.cs`. `--foes husk_elder --map graveyard` puts him in front of you.

**Bosses** get a wide health bar along the bottom and a title when they come (`Presentation/BossHud.cs`): name and `bossLine` in `enemies.json`. On the main menu, left/right on FIGHT starts at wave 5, 10, 15 or 20; such runs start without boons (except wave 10: `startBoons` in `upgrades.json`) and never count as records.

**The great hall of the Broken Castle** changes for good during a run (`HallRuins` in `Enemies/HallRuins.cs`, used on maps whose `SeraphRoom` has `Keeps`; art in `Content/sprites/hall`). Wave 5: it is empty until the hero walks in, then both doors fall shut, the picture closes in on him, and **Gormaul** breaks through the left one (`GormaulFight`, same file; the times are at its top; his `burst` and `roar` animations). The left door stays a heap of stone, the right one opens when he is dead. Wave 10: the right door caves in too, the Seraph's scream breaks the low ledges and the side walls. Only the high ledge is left, out of reach of one jump. During the fight he can kick off the broken walls to get over her charge; once she is dead nobody can cling to them any more (`TileMap.SetNoGrip`). Killing her gives the double jump and opens the roof. A run that starts later (`--wave 6`, `--wave 11`) finds the hall as it would be by then. In there Gormaul can jump and his blow reaches ledges over his head (`attackAbove`). On other maps he rises from the ground; `husk_elder_chained` is his stronger second shape for waves 15 and 20. `--moves --hall-test --map castle` checks all of this (`hall_test.txt`); `--autoplay --hall --map castle --wave 5 --god` has a bot play the entrance and the fight.

**The Hollow Seraph** (wave 10 of the Fallen Abbey and the Broken Castle: `"onMap"` in `waves.json`; other maps keep the Husk Elder; her room on each map is a `SeraphRoom` in `Enemies/SeraphFight.cs`. In the castle she kneels on the sunken floor of the great hall, which comes up level with her, and she breaks the two low stone ledges instead of the scaffold; see above). Her arm can be struck too while she rakes with it (`Limbs` in `EnemyActor.Seraph.cs`). The angel statue in the nave wakes when the hero walks in: the doors and the hole in the floor close, she smashes the scaffold, at half health the chandelier falls, and in the last third she puts the lights out. Her timings are in the `seraph` block in `enemies.json` ("...Tell" = warning, "...Open" = helpless afterwards), her moves in `Enemies/EnemyActor.Seraph.cs`, the room, hazards, title and wide health bar in `Enemies/SeraphFight.cs`, her music and sounds in `tools/make_seraph_sounds.cs`. `--map abbey --wave 10` goes straight to her. `--moves --seraph-test --map abbey` checks that every move hits a hero who stands still, misses one who dodges and leaves time to strike back (`seraph_test.txt`); `--autoplay --seraph --map abbey --wave 10` has a bot fight her properly (`seraph_play.txt`; `--half` starts at half her health, `--record 60` saves a clip).

## Where things are

| Folder | What lives there |
|---|---|
| `SoulRelease/Code/Game` | Game loop (`SoulGame`), `GameClock` (use `GameClock.Delta` for all gameplay), `GameEvents`, input |
| `SoulRelease/Code/Physics2D` | Boxes, tile map, one-way platforms, movement and collision |
| `SoulRelease/Code/Player` | The hero controller and `SoulOrb` (Soul Release; tune it in the `soul` block of player.json: while it is out the hero is safe but cannot attack. Only enemies that see him, or always know where he is (Wraith, bosses), go after it) |
| `SoulRelease/Code/Combat` | Hitboxes, hits, hitstop, projectiles (`Content/data/projectiles.json`), the Husks' waves and falling stones (`Tremors`) |
| `SoulRelease/Code/Enemies` | `EnemyActor`: one class for every enemy, split into files by kind (`EnemyActor.Shield.cs`, `.Ravager.cs`, `.Wraith.cs`...). `brain` in enemies.json picks the behaviour; the list is at the top of `EnemyActor.cs`. `NavGraph`: platform pathfinding (walk off, drop through, jump, leap over gaps up to 8 tiles). `SeraphFight` and `HallRuins`: the boss rooms. Art: `Content/sprites/<enemy>`, mostly PixelLab; the Tomb Mite is drawn by `tools/make_tomb_mite.py` (`tools/make_placeholder_crawlers.ps1` is the old placeholder and would overwrite it) |
| `SoulRelease/Code/Waves` | `WaveDirector`: runs the 20 waves in `Content/data/waves.json`, then endless. `"at": "ground"` in a wave spawns an enemy only on wide solid stone floors |
| `SoulRelease/Code/Upgrades` | `UpgradeSystem`: rolls 1-of-3 boons after each wave from `Content/data/upgrades.json`; effects change player.json numbers by path. `Presentation/BoonScreen` draws the choice as stained glass windows: a new boon needs a 16x16 icon there (`Icons`) and a glass colour (`Hue`) |
| `SoulRelease/Code/Audio` | `SoundSystem` (plays names from `Content/data/sounds.json`), `Mixer`, `SoundDirector` (turns game events into sounds) |
| `SoulRelease/Effects` | Our own Stride shaders (SDSL), run on the GPU after everything is drawn (`PixelRenderer.PostProcess`). `SoulLight.sdsl` lights the world: while the soul is out it goes dark, cold and grey except a circle of light around the soul and the map's own weak lights (up to 16: moon, cathedral windows, crypt candles, placed with `Light(...)` in `ParallaxBackground` and sliding with their layer), plus a vignette. `WorldEffects` adds hit sparks, dust, ash from dying enemies and blood (`BloodSplatter`: drops and stains that dry up in two seconds); it only listens to `GameEvents`. Two more shaders are mixed into it: `GroundFog.sdsl` (thin fog over the floor, lit by the soul; its colour is `ArenaArt.FogColor`) and `Shockwave.sdsl` (the ring that bends the picture when the soul leaves). `BloomBright.sdsl` + `BloomBlur.sdsl` make the bloom: keep the bright parts at half size, blur them sideways then up and down, add them back. Layers: world (lit), then glow (`BeginGlow`: shines by itself, never darkened), then HUD (`BeginHud`: never darkened or bloomed). `Presentation/SoulLighting` moves the light, `Presentation/GlowEffects` draws the golden sparks of the soul and the enemies' golden eyes, `Presentation/Particles` is a small particle system. Characters and maps sit on the 640x360 pixel grid, but particles and light are drawn smoothly at window resolution (`PixelRenderer.BeginSmooth`, `DrawShape`, shapes in `SmoothShapes`). F2 in a fight shows the steps one by one: painted world, fog, light, eyes and sparks, bright parts, bloom. `--autoplay --god --fps-test 1920x1080` measures the speed (`fps_test.txt`). A new `.sdsl` file here is picked up by the build on its own |
| `SoulRelease/Code/Presentation` | Sprites, animation, the 640x360 pixel renderer, arena art, and `ParallaxBackground`: 8 to 9 layers per map that glide a few pixels at most as the hero moves, drawn at window resolution so they never jump by a pixel (painted in code; swap in PNGs with `"layers"` in maps.json) |
| `Content/data` | `player.json`, `enemies.json`: all tuning numbers, animations and hitboxes. `eyes.json`: where each enemy's eyes are in every frame, made by `tools/find_eyes.ps1` (run it again after changing enemy art, see the top of the script). `skins/`: the hero's looks (`duelist`) |
| `Content/levels` | The maps drawn in text: `#` stone, `=` one-way platform, `~` acid, `P` player, `S` walker spawn, `F` flier spawn, `E` boss spawn; `*_art.json` dresses the big ones |
| `Content/sprites` | Frames, one folder per animation: PixelLab, or drawn by a script |
| `tools` | Scripts that make art and sounds (`make_*`) and find the enemies' eyes (`find_eyes.ps1`) |

## Swapping in new sprites

**The hero** wears a skin: `"skin": "duelist"` in `player.json` loads `Content/data/skins/duelist.json`, which holds everything that depends on the art (sprites, body box, attack frames and hitboxes, soul cast frame). The main menu has a HERO line to choose between the skins in `"heroes"` (kept in `settings.json`, which then wins over `"skin"`). Try one without editing anything: `SoulRelease.exe --skin <name>`. There are two full heroes: `duelist` (the Ashen Duelist) and `hollow` (the Hollow: same moves and timings, longer blade, golden soul dash). A new hero look = new sprites under `Content/sprites/` + a new skin file. Animations can be a folder of frames or a strip/sheet (`sheet`, `frameSize`, and `frames: [first, last]` to use part of a strip).

**Other characters:** art and gameplay are separate. To replace a character's sprites, put the new frame folders under `Content/sprites/<character>/` and edit only the `sprites` block in its JSON (folder names, fps, and `pivot` = the feet point inside a frame). Collision boxes (`body`, `hitbox`) are their own rectangles and don't change with the art. Attack `activeFrames` may need a nudge if the new swing hits on a different frame.

## Sound and music

Everything is listed in `Content/data/sounds.json`: which file plays for which action, how loud, how much the pitch varies, which growl each enemy uses and how it sounds falling to dust, and the loops for the menu, each map and boss waves. To change a sound, put an `.ogg` (or a short `.wav`) in `Content/audio/` and write its path there. Each player sets Music and Sound effects volume in the pause screen (saved in `settings.json` next to the exe). Sources and licenses are in [CREDITS.md](CREDITS.md): add a line there for every file you add, and only use files whose license allows sharing.

## Testing without a keyboard

`SoulRelease.exe --autoplay` lets a simple bot fight for 15 seconds and then stand still until it dies. It saves what the window shows as `autoplay_*.png` (plus `autoplay_result.txt`) next to the exe and quits.

`sound_report.txt` lists every sound that played and any missing file. `--offscreen` tests are silent (add `--sound` to hear them); `--mute` silences a normal run.

Extra test flags: `--moves --husk-test --map X` plays the Husks' moves and checks that Ravager, Shieldbearer and Husk Brute come down from every platform (`husk_test_X.txt`). `--moves --lure-test --map graveyard` lists who follows the released soul and for how long, bosses also with Binding Light (`lure_test.txt`). `--double-jump` starts with the double jump; `--moves --double-jump-test --map castle` measures it (`double_jump_test.txt`). `--moves --jump-test --map castle` jumps from every floor and lists every twitch (`jump_test.txt`); `--moves --caster-test --map abbey` checks that Bone Casters only cast at a hero they see (`caster_test.txt`). `--moves --crawl-test` checks the Grave Crawler's patrol/aggro and the Tomb Mite's crawling (`crawl_test.txt`, `crawl_*.png`), with `--crowd` that crawlers sharing a ledge turn round when they meet (`crowd_test.txt`), `--moves --path-test --map crypt` puts every walking enemy on every platform and checks that it finds its way to the hero and never turns left and right on the spot, and on a big map that nobody but a ghost appears where the hero can't go, before and after the Seraph has closed the floor (`path_test_crypt.txt`; `path_times_crypt.txt` has the seconds of every case, to compare two versions), `--moves --ghoul-test --map graveyard --god` has one Ghoul attack a hero who stands still, then four climb to him (`ghoul_test.txt`), `--moves --acid-test --map castle` drops the hero and every enemy into the acid and tries the crossing with many timings (`acid_test.txt`), `--moves --reach-test --map castle` checks that every platform can be reached without a dash (`reach_test.txt`), `--moves --wave-test --map castle` plays waves 1-10 with the hero waiting at five spots and checks that none hangs (`wave_test_castle.txt`; `--late` plays waves 11-20, `--map abbey --after-seraph` with the floor closed and counts who gets to where the hero can't go: walkers don't step into cracks too narrow for him, and whoever is stuck there for 4 s comes back somewhere else), `--moves --shield-test --map graveyard` hits the Shieldbearer in every way and checks what his shield stops (`shield_test.txt`), `--autoplay --god --duel --map abbey` plays a scripted duel with him (`duel.txt`; add `--record 16` for a clip), `--moves --climb-test 3,6 x --map crypt` parks the hero on tile (3,6) and checks that three ghouls find their way up (`climb_test.txt`; `--climb-enemy husk_brute` sends Husks, which can't jump and come as close as they can; `--climb-blocker husk_elder` first puts a Husk Elder in their way, which they must hop over), `--moves --soul-test` checks that the hero is safe and cannot attack while his soul is out (`soul_test.txt`; with `--air` he lets it go in the middle of a jump), `--moves --dodge-test` dashes out of attacks at many moments (`dodge_test.txt`), `--moves --spam-test --boon quick_hands,quick_hands` hammers the attack buttons and checks that every swing hits (`spam_test_2.txt`), `--moves --stone-test --map crypt` checks that the hero's sword stops at stone but not at wooden ledges, that a Bone Caster doesn't fire at a hero behind stone, and that bolts already flying and Wraiths (`throughStone` in `projectiles.json`, `enemies.json`) go through it (`stone_test.txt`), `--moves --push-test --map graveyard` crowds a boss and seven others into both corners and checks that nobody is pushed into a wall (`push_test_graveyard.txt`), `--fullscreen-test --map graveyard` switches to fullscreen and back twice (`fullscreen_test.txt`, `fullscreen_*.png`), `--moves --fx-test` jumps, lands, runs, dashes, and hits and kills one of every enemy for pictures of the particles (`fx_*.png`), `--moves --dash-test` dashes through a boss (`dash_test.txt`), `--moves` plays a fixed list of moves next to a dummy and saves a shot of every hero animation (`moves_*.png`, `moves_trace.txt`), `--wave 5` starts at wave 5, `--god` keeps the hero at full health, `--skin duelist` wears another skin, `--boon-test --map graveyard` saves pictures of every boon on the choice screen (`boon_*.png`), `--best-file test.json` keeps the best results in that file (runs with `--god`, `--wave`, `--boon` and the test flags otherwise don't count; real ones are in `%LocalAppData%\SoulRelease\best.json`), `--boon reaping_step,second_wind` starts every run with these boons (ids from `upgrades.json`; with `--moves --dash-test` or `--soul-test` it checks the cutting dash; `--boon reaping_step,reaping_step` is its second level), `--check-upgrades` applies every upgrade once and writes `upgrade_check.txt`. `--shots 1,2.5,6` saves what the window shows at those seconds (`shot_1.0.png` ...), light and HUD included: try it with `--moves --soul-test`. `--moves --ledge-test` checks the ledge mantle, the wall jump and where wall slides may start (`ledge_test.txt`). `--moves --showcase --map graveyard --god --record 15.5 --follow --skin hollow` films every move of a skin and notes where the hero is in each picture (`record/hero.txt`); `--make-gif <folder> 30` turns a folder of `frame_*.png` into a GIF. Example: `SoulRelease.exe --autoplay --god --wave 5`.

## Working together

- `main` always builds and runs.
- One branch per task (`bruno/soul-release`, `friend/ghoul-ai`), merged with a pull request after the other person has a look.
- Pull `main` often. `GameEvents.cs` and the JSON files are shared: say so before changing them.
