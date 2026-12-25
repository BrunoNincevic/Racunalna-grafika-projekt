# Credits

## Music and sound

These need to be credited wherever the game is shared:

- **"Dark and Mysterious"** and **"Nightwatch"** by **North Fantasy Music**, from the Fantasy Music and Drum Loops Pack
  (https://opengameart.org/content/fantasy-music-and-drum-loops-pack),
  [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Changed: start and end blended into a loop, saved as ogg.
  Used for the menu (`menu.ogg`) and the crypt (`crypt.ogg`).
- **"Combat"** by **Torone**, from Music Loops Pack 1: Dark Fantasy
  (https://torone.itch.io/music-loops-pack-1-dark-fantasy),
  [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Unchanged. Used for boss waves (`boss.ogg`).

These are [CC0](https://creativecommons.org/publicdomain/zero/1.0/) (free for anything, no credit needed). Thank you anyway:

- "Cathedral in the Forest" by congusbongus: graveyard (`graveyard.ogg`)
  (https://opengameart.org/content/cathedral-in-the-forest-ambient-loop)
- Zombies Sound Pack by artisticdude: all enemy voices (https://opengameart.org/content/zombies-sound-pack)
- Basic Spell Impacts by Lentikula: soul, dash, bone bolt, boss bell (https://lentikula.itch.io/freecc0-basic-spell-impacts-sfx)
- Impact Sounds, RPG Audio and Interface Sounds by Kenney: hits, steps, cloth, bells, menus (https://kenney.nl)

The effects are cut, layered, slowed or reversed versions of those files. The sword swings (`swing_*.ogg`), the hit punches (`impact_*.wav`, `hero_hurt_*.wav`, made by tools/make_impact_sounds.cs), the wind (`wind.ogg`)
and the crypt air with water drops (`crypt_air.ogg`) were generated for this game, and so were the
sounds of enemies falling to dust (`vanish_*.wav`, by `tools/make_vanish_sounds.py`). The sizzle of the castle's acid (`acid_*.wav`) is computed by `tools/make_acid_sounds.cs`. The crawler's grab (`grab_*.wav`, `drag_*.wav`) is made by `tools/make_grab_sounds.py`. The Hollow Seraph's music (`seraph.ogg`) and voice (`seraph_*.wav`)
are computed from nothing by `tools/make_seraph_sounds.cs`.

## Art made by scripts

The Tomb Mite (`sprites/tomb_mite`) is drawn from nothing by `tools/make_tomb_mite.py`. The Grave Crawler's grab and pull (`grave_crawler/grab`, `pull`) are its own frames with a longer arm, made by `tools/make_crawler_grab.py`. So is the Ashen Duelist's climb onto a ledge (`ashen_duelist/mantle`), by `tools/make_duelist_mantle.py`, and the Ravager's smooth run, jump and climb (`ravager/stride`, `leap`, `land`, `hang`, `climb`), by `tools/make_ravager_moves.py`.
The Husks' falling stones, their splinters and the broken floor (`sprites/effects/rock_*`, `floor_slabs`) are drawn from nothing by `tools/make_rocks.py`.

## Code libraries

Stride (MIT), NVorbis (MIT), NAudio (MIT).
