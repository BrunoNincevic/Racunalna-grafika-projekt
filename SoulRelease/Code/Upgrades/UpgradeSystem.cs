using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SoulRelease.Data;
using SoulRelease.Player;

namespace SoulRelease.Upgrades
{
    // ---------------------------------------------------------------- data (Content/data/upgrades.json)

    public sealed class UpgradeEffect
    {
        /// <summary>
        /// Which number to change, as a path into player.json, e.g. "runSpeed", "attacks.light.damage",
        /// "soul.cooldown". Special stats: "heal" (restore hearts now).
        /// </summary>
        public string Stat { get; set; }
        /// <summary>"add" (default) or "mul".</summary>
        public string Op { get; set; } = "add";
        public float Value { get; set; }
    }

    public sealed class UpgradeData
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        /// <summary>common, rare or cursed... only changes the card colour and how often it appears.</summary>
        public string Rarity { get; set; } = "common";
        public float Weight { get; set; } = 1f;
        /// <summary>How many times it can be taken in one run (0 = unlimited).</summary>
        public int MaxStacks { get; set; } = 3;
        public List<UpgradeEffect> Effects { get; set; } = new();
        /// <summary>Optional: what it does when taken again (missing = the same as the first time). The description stays the same.</summary>
        public List<UpgradeEffect> AgainEffects { get; set; }
    }

    public sealed class UpgradeFileData
    {
        public int Choices { get; set; } = 3;
        /// <summary>Boons a run already has when it starts at this wave from the main menu.</summary>
        public Dictionary<string, string[]> StartBoons { get; set; } = new();
        public List<UpgradeData> Upgrades { get; set; } = new();
    }

    // ---------------------------------------------------------------- runtime

    /// <summary>
    /// Rolls upgrade offers and applies picked upgrades to the hero's data. New upgrades are only
    /// a JSON entry as long as they change existing numbers; truly new mechanics need a new special stat here.
    /// </summary>
    public sealed class UpgradeSystem
    {
        private readonly UpgradeFileData data;
        private readonly Random rng = new();
        private readonly Dictionary<string, int> stacks = new();

        public readonly List<UpgradeData> Taken = new();

        public UpgradeSystem(UpgradeFileData data) => this.data = data;

        public List<UpgradeData> RollOffer()
        {
            var pool = data.Upgrades.Where(u => u.MaxStacks <= 0 || Stacks(u.Id) < u.MaxStacks).ToList();
            var offer = new List<UpgradeData>();
            while (offer.Count < data.Choices && pool.Count > 0)
            {
                float total = pool.Sum(u => u.Weight);
                float roll = (float)rng.NextDouble() * total;
                var pick = pool[^1];
                foreach (var u in pool) { roll -= u.Weight; if (roll <= 0f) { pick = u; break; } }
                offer.Add(pick);
                pool.Remove(pick);
            }
            return offer;
        }

        public string[] StartBoons(int wave) => data.StartBoons.GetValueOrDefault(wave.ToString()) ?? Array.Empty<string>();

        public UpgradeData Find(string id) => data.Upgrades.FirstOrDefault(u => u.Id == id);

        public int Stacks(string id) => stacks.TryGetValue(id, out int n) ? n : 0;

        /// <summary>Applies an upgrade. Returns the stats it could not find (should be empty).</summary>
        public List<string> Apply(UpgradeData upgrade, PlayerController player)
        {
            var unknown = new List<string>();
            stacks[upgrade.Id] = Stacks(upgrade.Id) + 1;
            Taken.Add(upgrade);
            foreach (var e in Stacks(upgrade.Id) > 1 && upgrade.AgainEffects != null ? upgrade.AgainEffects : upgrade.Effects)
            {
                if (string.Equals(e.Stat, "heal", StringComparison.OrdinalIgnoreCase)) { player.Heal((int)e.Value); continue; }

                int before = player.Data.MaxHealth;
                if (!TryChange(player.Data, e)) unknown.Add($"{upgrade.Id}: {e.Stat}");
                if (player.Data.MaxHealth > before) player.Heal(player.Data.MaxHealth - before); // new hearts arrive full
            }
            return unknown;
        }

        /// <summary>Applies every upgrade (those with "againEffects" twice) and reports stats that don't exist (testing: --check-upgrades).</summary>
        public List<string> CheckAll(PlayerController player) =>
            data.Upgrades.Concat(data.Upgrades.Where(u => u.AgainEffects != null)).SelectMany(u => Apply(u, player)).ToList();

        /// <summary>Follows a dotted path (properties, then dictionary keys) and changes the number at the end.</summary>
        private static bool TryChange(object root, UpgradeEffect e)
        {
            var parts = e.Stat.Split('.');
            object obj = root;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                obj = Step(obj, parts[i]);
                if (obj == null) return false;
            }

            var prop = obj.GetType().GetProperty(parts[^1], BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (prop == null) return false;
            var value = prop.GetValue(obj);
            double current = Convert.ToDouble(value);
            double next = e.Op == "mul" ? current * e.Value : current + e.Value;

            if (prop.PropertyType == typeof(int)) prop.SetValue(obj, (int)Math.Round(next));
            else if (prop.PropertyType == typeof(float)) prop.SetValue(obj, (float)next);
            else if (prop.PropertyType == typeof(float?)) prop.SetValue(obj, (float?)next);
            else return false;
            return true;
        }

        private static object Step(object obj, string name)
        {
            if (obj is System.Collections.IDictionary dict)
            {
                foreach (var key in dict.Keys)
                    if (string.Equals(key.ToString(), name, StringComparison.OrdinalIgnoreCase)) return dict[key];
                return null;
            }
            var prop = obj.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            return prop?.GetValue(obj);
        }
    }
}
