using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using SoulRelease.Physics2D;

namespace SoulRelease.Data
{
    /// <summary>Finds and reads files under the Content folder next to the exe.</summary>
    public static class GameData
    {
        public static string ContentRoot { get; private set; }

        private static readonly JsonSerializerOptions Json = new()
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            Converters = { new JsonStringEnumConverter() },
        };

        public static void Init()
        {
            // Next to the exe (normal), or walk up to the repo's Content folder (fallback).
            var dir = AppContext.BaseDirectory;
            for (int i = 0; i < 6 && dir != null; i++)
            {
                var candidate = Path.Combine(dir, "Content");
                if (Directory.Exists(Path.Combine(candidate, "data"))) { ContentRoot = candidate; return; }
                dir = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar));
            }
            throw new DirectoryNotFoundException("Could not find the Content folder next to the game.");
        }

        public static string PathOf(string relative) => Path.Combine(ContentRoot, relative.Replace('/', Path.DirectorySeparatorChar));

        public static T Load<T>(string relative)
        {
            var path = PathOf(relative);
            try
            {
                return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json);
            }
            catch (JsonException e)
            {
                throw new InvalidDataException($"{relative}: {e.Message}", e);
            }
        }

        private static readonly JsonDocumentOptions DocOptions = new()
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };

        /// <summary>
        /// Loads a character file whose art lives in a separate "skin" file: if the file has
        /// "skin": "duelist", data/skins/duelist.json is laid over it (skin values win), then the result
        /// is read as T. Swapping a character's look is then one line.
        /// </summary>
        public static T LoadWithSkin<T>(string relative, string skinOverride = null)
        {
            try
            {
                var baseNode = JsonNode.Parse(File.ReadAllText(PathOf(relative)), null, DocOptions).AsObject();
                var skin = skinOverride ?? Find(baseNode, "skin")?.GetValue<string>();
                if (!string.IsNullOrEmpty(skin))
                {
                    var skinNode = LoadSkinNode(skin, 0);
                    Merge(baseNode, skinNode);
                    baseNode["skin"] = skin;
                }
                return baseNode.Deserialize<T>(Json);
            }
            catch (JsonException e)
            {
                throw new InvalidDataException($"{relative} (+skin): {e.Message}", e);
            }
        }

        /// <summary>A skin file; one with "extends": "other" is laid over that skin first.</summary>
        private static JsonObject LoadSkinNode(string skin, int depth)
        {
            var skinPath = PathOf($"data/skins/{skin}.json");
            if (!File.Exists(skinPath)) throw new FileNotFoundException($"Skin '{skin}' not found: {skinPath}");
            var node = JsonNode.Parse(File.ReadAllText(skinPath), null, DocOptions).AsObject();
            var parent = Find(node, "extends")?.GetValue<string>();
            if (string.IsNullOrEmpty(parent) || depth > 4) return node;
            var baseSkin = LoadSkinNode(parent, depth + 1);
            Merge(baseSkin, node);
            return baseSkin;
        }

        private static JsonNode Find(JsonObject obj, string key)
        {
            foreach (var kv in obj)
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) return kv.Value;
            return null;
        }

        /// <summary>Deep merge: objects merge key by key (case-insensitive), anything else is replaced.</summary>
        private static void Merge(JsonObject target, JsonObject overlay)
        {
            foreach (var kv in overlay.ToList())
            {
                string existingKey = null;
                foreach (var t in target)
                    if (string.Equals(t.Key, kv.Key, StringComparison.OrdinalIgnoreCase)) { existingKey = t.Key; break; }

                if (existingKey != null && target[existingKey] is JsonObject to && kv.Value is JsonObject oo)
                {
                    Merge(to, oo);
                    continue;
                }
                if (existingKey != null) target.Remove(existingKey);
                target[kv.Key] = kv.Value?.DeepClone();
            }
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Characters: art (sprites + animations) is described separately from gameplay (body + stats),
    // so new sprites only need a new "sprites" section.
    // ---------------------------------------------------------------------------------------------

    public sealed class SpriteSetData
    {
        /// <summary>Folder under Content/sprites holding one sub-folder per animation.</summary>
        public string Folder { get; set; }
        /// <summary>Which way the art faces: 1 = right, -1 = left. The engine flips it as needed.</summary>
        public int Facing { get; set; } = 1;
        /// <summary>Feet point inside a frame, in pixels from the frame's top-left.</summary>
        public float[] Pivot { get; set; } = { 0, 0 };
        /// <summary>Logical animation name (used by code) -> how to play it.</summary>
        public Dictionary<string, AnimData> Animations { get; set; } = new();
        /// <summary>Draw size multiplier, for big variants that reuse normal art (bosses).</summary>
        public float Scale { get; set; } = 1f;
        /// <summary>Optional colour multiply [r, g, b] 0-255.</summary>
        public int[] Tint { get; set; }
    }

    public sealed class AnimData
    {
        /// <summary>Sub-folder with frame_000.png, frame_001.png ...</summary>
        public string Folder { get; set; }
        public float Fps { get; set; } = 12f;
        public bool Loop { get; set; } = true;
        /// <summary>Skip frame_000 (PixelLab's base pose) when it doesn't belong in the loop.</summary>
        public bool SkipFirst { get; set; }
        /// <summary>Only use this one frame (for placeholder poses like jump/fall).</summary>
        public int? HoldFrame { get; set; }
        /// <summary>Overrides the set's pivot for this animation (e.g. wider frames).</summary>
        public float[] Pivot { get; set; }
        /// <summary>Sprite sheet instead of a folder: path under Content/sprites, frame size and count.</summary>
        public string Sheet { get; set; }
        public int[] FrameSize { get; set; } = { 16, 16 };
        public int Count { get; set; }
        /// <summary>Only use frames [first, last] (inclusive, counting from 0) of a sheet, e.g. split one
        /// "Jump" strip into a rising and a falling animation.</summary>
        public int[] Frames { get; set; }
        /// <summary>Per frame, put the lowest drawn pixel on the feet point. For jump/fall art that PixelLab
        /// drew rising inside its frame, so the sprite stays on the collision box.</summary>
        public bool AlignFeet { get; set; }
        /// <summary>Moves the drawing by [x, y] pixels (x as if facing right), e.g. so a wall slide touches the wall.</summary>
        public float[] Offset { get; set; }
        /// <summary>The same per frame, for art that drifts inside its frames: [[x, y], ...] (added to offset).</summary>
        public float[][] Offsets { get; set; }
    }

    public sealed class AttackData
    {
        public string Id { get; set; }
        public string Anim { get; set; }
        /// <summary>Hitbox is live on these animation frames (inclusive).</summary>
        public int[] ActiveFrames { get; set; } = { 0, 0 };
        /// <summary>Relative to the feet, as if facing right.</summary>
        public RectData Hitbox { get; set; }
        public int Damage { get; set; } = 1;
        public float Knockback { get; set; } = 120f;
        public float Hitstop { get; set; } = 0.05f;
        /// <summary>Enemies: a sound (sounds.json) on the first live frame, the blow itself.</summary>
        public string Sound { get; set; }
        /// <summary>Forward speed added when the swing starts.</summary>
        public float Lunge { get; set; }
        /// <summary>Enemies: the animation frame the lunge comes on, after a wind-up you can see coming (-1 = at once).</summary>
        public int LungeFrame { get; set; } = -1;
        /// <summary>Enemies: keeps running through the wind-up instead of planting its feet.</summary>
        public bool CarryRun { get; set; }
        /// <summary>How much run speed the player keeps while swinging (0 = rooted).</summary>
        public float MoveControl { get; set; } = 0.2f;
        public bool AllowedInAir { get; set; } = true;
        /// <summary>Ranged attacks: id from projectiles.json, fired on FireFrame from Muzzle (feet-relative, facing right).</summary>
        public string Projectile { get; set; }
        public int FireFrame { get; set; }
        public float[] Muzzle { get; set; } = { 10, -30 };
        /// <summary>From this fraction of the animation on, a buffered attack can cancel into the next.</summary>
        public float CancelAt { get; set; } = 0.75f;
        /// <summary>How fast the swing plays: 1 = as drawn, 1.25 = a quarter faster (windup, hit and recovery alike).</summary>
        public float Speed { get; set; } = 1f;
        /// <summary>Hitting something with this attack bounces the hero up at this speed (down-air pogo). 0 = no bounce.</summary>
        public float Pogo { get; set; }
    }

    /// <summary>One entry of Content/data/maps.json: a selectable map.</summary>
    public sealed class MapData
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Subtitle { get; set; }
        /// <summary>Tile layout under Content, e.g. levels/arena.txt.</summary>
        public string Level { get; set; }
        /// <summary>Placeholder look painted in code: graveyard or crypt.</summary>
        public string Theme { get; set; } = "graveyard";
        /// <summary>Optional real art under Content: a 640x360 (or 320x180) background PNG ...</summary>
        public string Background { get; set; }
        /// <summary>... and tile PNGs for stone (solid), its top row, and one-way ledges.</summary>
        public string SolidTile { get; set; }
        public string SolidTopTile { get; set; }
        public string LedgeTile { get; set; }
        /// <summary>... or real art for a layered background, far to near (see ParallaxBackground).</summary>
        public List<MapLayerData> Layers { get; set; }
        /// <summary>A big scrolling map: its painted terrain, props and backdrops (see WorldArt), e.g. levels/abbey_art.json.</summary>
        public string World { get; set; }
        /// <summary>The line under "WAVE n" when the wave has none of its own, the same after the last wave, and what stands there once all waves are won.</summary>
        public string WaveLine { get; set; } = "THE SOULLESS STIR";
        public string EndlessLine { get; set; } = "THE NIGHT DOES NOT END";
        public string VictoryLine { get; set; } = "THE DEAD FALL SILENT";
    }

    public sealed class MapLayerData
    {
        public string Image { get; set; }
        /// <summary>Pixels it slides when the hero is at the map edge: 0 = fixed sky, 7 = close.</summary>
        public float Depth { get; set; }
        /// <summary>Pixels per second it floats sideways by itself (mist).</summary>
        public float Drift { get; set; }
        public bool Front { get; set; }
    }

    public sealed class MapFile
    {
        public List<MapData> Maps { get; set; } = new();
    }

    public sealed class PlayerData
    {
        public string Name { get; set; }
        /// <summary>The skin worn, and the skins the main menu offers.</summary>
        public string Skin { get; set; }
        public string[] Heroes { get; set; } = Array.Empty<string>();
        /// <summary>Optional painted bone rig (data/rigs/<name>.json) drawn instead of the sprites; the sprites still time the moves.</summary>
        public string Rig { get; set; }
        public SpriteSetData Sprites { get; set; }
        public RectData Body { get; set; }
        public int MaxHealth { get; set; } = 5;

        public float RunSpeed { get; set; } = 150f;
        public float GroundAccel { get; set; } = 1800f;
        public float GroundDecel { get; set; } = 2200f;
        public float AirAccel { get; set; } = 1200f;
        public float Gravity { get; set; } = 1100f;
        public float FallGravityMultiplier { get; set; } = 1.3f;
        public float MaxFallSpeed { get; set; } = 420f;
        public float JumpVelocity { get; set; } = 360f;
        public float JumpCutMultiplier { get; set; } = 0.45f;
        public float CoyoteTime { get; set; } = 0.1f;
        public float JumpBuffer { get; set; } = 0.12f;
        public float DropThroughTime { get; set; } = 0.2f;

        public float DashSpeed { get; set; } = 380f;
        public float DashTime { get; set; } = 0.18f;
        public float DashCooldown { get; set; } = 0.45f;
        /// <summary>A dash pressed up to this many seconds too early (cooldown, hitstop) still happens.</summary>
        public float DashBuffer { get; set; } = 0.12f;
        public int AirDashes { get; set; } = 1;
        /// <summary>Strength of the second jump in the air, as a part of jumpVelocity (only once he has earned it: PlayerController.DoubleJump).</summary>
        public float AirJump { get; set; } = 0.97f;
        /// <summary>The wings of the second jump, one clip ("beat"); the pivot is where they grow from his back.</summary>
        public SpriteSetData Wings { get; set; }
        /// <summary>Where on him that is, from the feet, as if he faced right.</summary>
        public float[] WingsAt { get; set; } = { -7f, -27f };
        /// <summary>If a dash would end inside an enemy (a big boss), it keeps going up to this many extra seconds.</summary>
        public float DashPhaseExtra { get; set; } = 0.25f;
        /// <summary>Short safety after a dash so you don't get bumped the instant you come out.</summary>
        public float DashAfterInvulnerability { get; set; } = 0.12f;
        /// <summary>Attack id that gives the dash its damage (0 until a boon raises it), and the seconds before a dash can cut again.</summary>
        public string DashAttack { get; set; }
        public float DashCutCooldown { get; set; } = 2.5f;

        /// <summary>Seconds of invulnerability after being hit (the hero blinks).</summary>
        public float HurtInvulnerability { get; set; } = 1.0f;
        /// <summary>How fast he is pushed back when his swing is caught on a shield.</summary>
        public float BlockedRecoil { get; set; } = 150f;
        /// <summary>Seconds without control after being hit.</summary>
        public float HurtStun { get; set; } = 0.3f;

        public Dictionary<string, AttackData> Attacks { get; set; } = new();

        /// <summary>Attack ids played in turn by repeated light-attack presses (down slash, up slash, thrust).</summary>
        public List<string> LightCombo { get; set; } = new() { "light" };
        /// <summary>After a combo swing ends, the next press within this many seconds continues the chain.</summary>
        public float ComboWindow { get; set; } = 0.35f;
        /// <summary>Light attack while holding up / in the air / in the air holding down.</summary>
        public string UpAttack { get; set; }
        public string AirAttack { get; set; }
        public string DownAirAttack { get; set; }

        /// <summary>Landing after falling at least this many pixels plays the hard landing and briefly roots the hero.</summary>
        public float HardLandingHeight { get; set; } = 120f;
        /// <summary>Slow-down while the run-stop (skid) animation plays, so he slides a little. 0 = groundDecel.</summary>
        public float SkidDecel { get; set; }
        /// <summary>Skin: true if the wall slide art faces the wall (hand on it), false if it leans away.</summary>
        public bool WallSlideFacesWall { get; set; }
        public float HardLandingStun { get; set; } = 0.15f;

        /// <summary>Wall slide / wall jump. WallSlideSpeed 0 turns it off.</summary>
        public float WallSlideSpeed { get; set; } = 70f;
        public float[] WallJumpVelocity { get; set; } = { 200f, 400f };
        /// <summary>Seconds after a wall jump during which steering is ignored, so the jump carries away from the wall.</summary>
        public float WallJumpLock { get; set; } = 0.15f;
        /// <summary>Seconds after leaving a wall during which a jump still kicks off it.</summary>
        public float WallCoyote { get; set; } = 0.12f;
        /// <summary>No new wall slide starts with a floor closer than this under the feet, in pixels.</summary>
        public float WallSlideMinHeight { get; set; } = 40f;

        /// <summary>Skin: his soul drives the dash, so it streams gold (WorldEffects).</summary>
        public bool SoulDash { get; set; }

        /// <summary>Getting onto a ledge he only just missed.</summary>
        public Player.MantleData Mantle { get; set; } = new();

        /// <summary>Soul Release settings (see Player/SoulOrb.cs).</summary>
        public Player.SoulData Soul { get; set; }
        public Player.AcidData Acid { get; set; } = new();
    }

    public sealed class EnemyData
    {
        public string Id { get; set; }
        public string Name { get; set; }
        /// <summary>Letter that places this enemy in a level file.</summary>
        public string Marker { get; set; }
        private SpriteSetData sprites;
        /// <summary>The art. With "looks" in the file it is the one named by "look".</summary>
        public SpriteSetData Sprites { get => Look != null && Looks != null && Looks.TryGetValue(Look, out var worn) ? worn : sprites; set => sprites = value; }
        /// <summary>Several sets of art for the same enemy, by name; "look" picks one, so old art stays one word away.</summary>
        public Dictionary<string, SpriteSetData> Looks { get; set; }
        public string Look { get; set; }
        public RectData Body { get; set; }
        public RectData Hurtbox { get; set; }
        public int MaxHealth { get; set; } = 3;
        public float MoveSpeed { get; set; } = 60f;
        public bool Flying { get; set; }
        /// <summary>For fliers: a ghost that drifts and attacks through walls and thick platforms (never out of the arena).</summary>
        public bool ThroughStone { get; set; }
        /// <summary>How easily hits push it (0 = immovable brute, 1 = normal).</summary>
        public float KnockbackScale { get; set; } = 1f;
        public float HoverHeight { get; set; }

        /// <summary>Hearts lost by just touching this enemy. 0 = harmless to touch: those with blows of their own hurt with these.</summary>
        public int ContactDamage { get; set; } = 1;
        /// <summary>How hard touching it throws the hero back.</summary>
        public float ContactKnockback { get; set; } = 160f;

        /// <summary>Which behaviour to run: "dummy" (stands still) or "chaser" (Ghoul: chase, jump, bite).</summary>
        public string Brain { get; set; } = "dummy";
        public float Gravity { get; set; } = 1100f;
        public float JumpVelocity { get; set; } = 420f;
        /// <summary>So many pixels higher than it jumps it can still pull itself up onto a ledge (0 = it can't).</summary>
        public float Climb { get; set; }
        /// <summary>The jump speed its ways are planned with: as if it jumped as high as it gets by climbing. 0 = it can't jump.</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public float NavJump => !CanJump ? 0f : Climb <= 0f ? JumpVelocity : System.MathF.Sqrt(JumpVelocity * JumpVelocity + 2f * Gravity * Climb);
        public float Accel { get; set; } = 900f;
        /// <summary>Starts an attack when the player is this close horizontally.</summary>
        public float AttackRange { get; set; } = 30f;
        /// <summary>Sideways speed when leaping to another platform while pathfinding (0 = 1.7x moveSpeed).</summary>
        public float LeapSpeed { get; set; }
        /// <summary>Crawler: how far it sees [sideways, up/down] in px. It only notices the hero inside this box.</summary>
        public float[] SightRange { get; set; } = { 170f, 40f };
        /// <summary>How far down it sees a hero below its platform (0 = as far as sightRange says).</summary>
        public float SightDown { get; set; }
        /// <summary>Crawler: seconds out of sight before it gives up and goes back to patrolling.</summary>
        public float LoseAggroTime { get; set; } = 1.8f;
        /// <summary>Patrol speed as a fraction of moveSpeed.</summary>
        public float PatrolSpeed { get; set; } = 0.6f;
        public float AttackCooldown { get; set; } = 1.0f;
        /// <summary>Chaser: a second attack, thrown straight out of a run from runAttackRange away (needs its animation).</summary>
        public AttackData RunAttack { get; set; }
        public float RunAttackRange { get; set; } = 64f;
        /// <summary>Chaser: wanders its platform until it sees the hero (sightRange ahead, sightBehind at its back), and only then runs.</summary>
        public bool NeedsSight { get; set; }
        /// <summary>Boss: the line under his name when he comes.</summary>
        public string BossLine { get; set; }
        public float SightBehind { get; set; } = 60f;
        /// <summary>Once it is after the hero it sees this much farther (1 = loses him right at the edge of its sight).</summary>
        public float AggroSight { get; set; } = 1.5f;
        /// <summary>Chaser: distance it keeps from the hero while its attack isn't ready (0 = just runs into him).</summary>
        public float Standoff { get; set; }
        /// <summary>Chaser with a standoff: speed while stepping back, as a fraction of moveSpeed.</summary>
        public float StalkSpeed { get; set; } = 0.6f;
        /// <summary>Seconds the body stays after the death animation before fading out.</summary>
        public float CorpseTime { get; set; } = 1.2f;
        /// <summary>Seconds it takes to rise out of the ground when spawned (cannot act meanwhile).</summary>
        public float SpawnTime { get; set; } = 0.6f;
        public AttackData Attack { get; set; }

        // Shieldbearer
        /// <summary>Its shield numbers (null = no shield).</summary>
        public ShieldData Shield { get; set; }

        /// <summary>The Hollow Seraph: her room, her moves and their timing (null for everyone else).</summary>
        public Enemies.SeraphData Seraph { get; set; }

        /// <summary>Ravager, Censer Nun, Bone Priest: their numbers (null for everyone else).</summary>
        public Enemies.RavagerData Ravager { get; set; }
        /// <summary>The Husks' other moves (null for everyone else).</summary>
        public Enemies.HuskData Husk { get; set; }
        /// <summary>Grave Crawler: what it does with a hero it has caught. Wraith: how it vanishes. (null for everyone else)</summary>
        public Enemies.GrabData Grab { get; set; }
        public Enemies.VeilData Veil { get; set; }
        public Enemies.HealData Heal { get; set; }
        public Enemies.SummonData Summon { get; set; }
        /// <summary>Art for climbing out of a grave when a Bone Priest calls it: a name from "effects" (null = just fades in).</summary>
        public string Rise { get; set; }
        /// <summary>That drawing gives only the light; the body coming up through the floor is its own.</summary>
        public bool RiseSelf { get; set; }
        /// <summary>A leap forward on level ground while it chases (null = never).</summary>
        public Enemies.HopData Hop { get; set; }
        /// <summary>Which light a nun's healing puts on it: a name from "effects" (null = by the size of its body).</summary>
        public string HealFx { get; set; }
        /// <summary>For fliers whose death art ends as a heap: the first frame that lies on the floor (0 = none). It waits for the floor.</summary>
        public int DeathLandFrame { get; set; }

        // Flier (Wraith)
        /// <summary>Where a flier hovers relative to the player before swooping (x is "behind/in front" distance, y up).</summary>
        public float[] HoverOffset { get; set; } = { 40, -36 };
        // Caster (Bone Caster)
        /// <summary>Range the caster tries to keep from the player [min, max].</summary>
        public float[] KeepDistance { get; set; } = { 110, 200 };
        public bool CanJump { get; set; } = true;
        /// <summary>Its blow goes this high over its head (pixels): it strikes at a hero standing on a ledge above it. 0 = only on its own level.</summary>
        public float AttackAbove { get; set; }
        /// <summary>Bosses get a big health bar at the top of the screen.</summary>
        public bool Boss { get; set; }
        /// <summary>Overrides how long this enemy chases a released soul (null = the soul's default).</summary>
        public float? LureTime { get; set; }
        /// <summary>Smoke it leaves behind that hurts (the Wraith).</summary>
        public Combat.TrailData Trail { get; set; }
        /// <summary>How it darts out of the way of swords and cutting dashes (null = never).</summary>
        public Enemies.DodgeData Dodge { get; set; }
    }

    /// <summary>
    /// A shield that stops every blow, except a dash that cuts, a pogo from above, a blow from below, and anything
    /// that lands while it swings its own sword or just after.
    /// </summary>
    public sealed class ShieldData
    {
        /// <summary>From this frame of its attack on, the guard is down.</summary>
        public int OpenFrame { get; set; } = 1;
        /// <summary>...up to this frame (later frames are guarded again until it ends).</summary>
        public int OpenTo { get; set; } = 99;
        /// <summary>Seconds without the hero swinging near it before it dares to strike.</summary>
        public float Calm { get; set; } = 0.6f;
        /// <summary>Seconds after its swing (or after being hit in it) before the shield is up again.</summary>
        public float Recover { get; set; } = 0.5f;
        /// <summary>With the hero this near (px) it raises the shield, once it knows about him.</summary>
        public float RaiseRange { get; set; } = 150f;
        /// <summary>Distance it likes to keep while it waits for its moment.</summary>
        public float Spacing { get; set; } = 72f;
        /// <summary>Seconds it watches the hero before it goes in [least, most].</summary>
        public float[] Wait { get; set; } = { 0.5f, 1.3f };
        /// <summary>Seconds it steps back after a swing [least, most].</summary>
        public float[] BackOff { get; set; } = { 0.5f, 1.1f };
        /// <summary>Speeds behind the shield, as parts of moveSpeed: going in, stepping back.</summary>
        public float Advance { get; set; } = 1f;
        public float Retreat { get; set; } = 0.75f;
        /// <summary>After this many blocked blows in a row it strikes back at once (0 = never).</summary>
        public int CounterAfter { get; set; } = 3;
    }

    public sealed class EnemyDataFile
    {
        public List<EnemyData> Enemies { get; set; } = new();
        /// <summary>Drawings that belong to no single enemy: healing light, opening graves.</summary>
        public Dictionary<string, SpriteSetData> Effects { get; set; } = new();
    }

    public sealed class ProjectileData
    {
        public string Id { get; set; }
        public SpriteSetData Sprites { get; set; }
        public float Speed { get; set; } = 160f;
        public int Damage { get; set; } = 1;
        public float Knockback { get; set; } = 120f;
        public float Lifetime { get; set; } = 3f;
        /// <summary>Hit box size, centred on the projectile.</summary>
        public float[] Size { get; set; } = { 10, 8 };
        /// <summary>Turn rate toward the player in degrees per second (0 = flies straight).</summary>
        public float Homing { get; set; }
        /// <summary>Flies through walls and thick platforms; only the arena's outer walls and ground stop it.</summary>
        public bool ThroughStone { get; set; }
    }

    public sealed class ProjectileDataFile
    {
        public List<ProjectileData> Projectiles { get; set; } = new();
    }
}