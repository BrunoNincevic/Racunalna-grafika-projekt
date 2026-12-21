# Stride sprites (PixelLab)

Each folder holds one animation as numbered PNG frames (frame_000.png = the
character's base pose, then the animated frames).

Facing: the hero and the Bone Caster face RIGHT; Ghoul, Wraith and Husk Brute face LEFT.
Flip horizontally in the engine for the other side.

- ashen_duelist/: idle, run, attack_1_slash, attack_2_heavy, dash, hurt, death, give_up_soul
  Sword is always drawn, held low in his hand (nothing on his back). Every frame is 96x80, body ~48px tall, feet pivot at x=43, y=76 in all animations EXCEPT attack_2_heavy, which is 104x80 with the pivot at x=51, y=76 (8px extra on the left for the drawn-back blade)
  (see ashen_duelist/meta.json). Set the sprite origin to that point so switching animations never jumps.
  Older hero versions are kept in _old_versions/.
- ghoul_starved/: the Ghoul since 2026-12-21: idle, walk, run, jump, fall, land, attack, hurt, death (PixelLab, 96x96, feet at x=47, y=81)
- ghoul/: the first Ghoul ("look": "classic" in enemies.json): idle, attack, hurt, death
- wraith/: idle, attack, hurt, death (move: Bruno's own)
- husk_brute/: idle, attack, hurt, death (walk: Bruno's own)
- bone_caster/: idle, walk, cast, hurt, death
- effects/: soul wisp (loop, flies right; rotate -90 deg to rise) and the Bone Caster bolt (loop, flies right).
  Both are also in PixelLab "My effects", where you can adjust them with sliders.

Previews: preview_*.png, one row per animation, in the order listed above.
