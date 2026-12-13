using System.Collections.Generic;
using System.Globalization;
using DailySeeds.Core;
using UnityEngine;

namespace DailySeeds.Determinism
{
    /// <summary>
    /// Hashes of a freshly generated layer. Two players (or two attempts) on the same seed must get
    /// identical tile hashes; this is the primary tool for verifying determinism.
    /// Liquids are hashed separately because FluidManager simulates them on a real-time timer.
    /// </summary>
    internal static class WorldFingerprint
    {
        private const ulong FnvPrime = 1099511628211UL;

        public static string HashBlocks(WorldGeneration w)
        {
            ushort[,] blocks = w != null ? w.worldBlocks : null;
            if (blocks == null) return "none";

            int width = blocks.GetLength(0);
            int height = blocks.GetLength(1);
            ulong h = SeedMath.Mix(SeedMath.Fnv1a64("blocks"), width, height);
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    h ^= blocks[x, y];
                    h *= FnvPrime;
                }
            }
            return SeedMath.ToHex(h);
        }

        public static string HashFluid()
        {
            byte[,] fluid = FluidManager.main != null ? FluidManager.main.fluid : null;
            if (fluid == null) return "none";
            ulong h = SeedMath.Fnv1a64("fluid");
            int fw = fluid.GetLength(0);
            int fh = fluid.GetLength(1);
            for (int x = 0; x < fw; x++)
            {
                for (int y = 0; y < fh; y++)
                {
                    h ^= fluid[x, y];
                    h *= FnvPrime;
                }
            }
            return SeedMath.ToHex(h);
        }

        /// <summary>
        /// Order-independent hashes of item ids and building entity names: with positions rounded to
        /// whole units, and without positions (robust to small physics nudges).
        /// </summary>
        public static void HashEntities(out string withPositions, out string namesOnly, out int count)
        {
            List<string> keys = CollectEntityKeys();
            keys.Sort(System.StringComparer.Ordinal);
            count = keys.Count;

            var names = new List<string>(keys.Count);
            ulong h = SeedMath.Fnv1a64("entities");
            foreach (string k in keys)
            {
                h = SeedMath.Mix(h, k);
                names.Add(k.Substring(0, k.IndexOf('@')));
            }
            names.Sort(System.StringComparer.Ordinal);
            ulong n = SeedMath.Fnv1a64("names");
            foreach (string k in names) n = SeedMath.Mix(n, k);

            withPositions = SeedMath.ToHex(h);
            namesOnly = SeedMath.ToHex(n);
        }

        /// <summary>Objects that come from the player's path, not from the world: the pod left by a drill.</summary>
        private static readonly HashSet<string> PathObjects = new HashSet<string>(System.StringComparer.Ordinal)
        {
            "drillpodbroken", "highpowereddrillpodbroken"
        };

        /// <summary>World objects; not what the player carries (inventory differs by path) nor path objects.</summary>
        public static List<string> CollectEntityKeys()
        {
            var keys = new List<string>();
            Transform player = PlayerCamera.main != null && PlayerCamera.main.body != null ? PlayerCamera.main.body.transform : null;
            foreach (Item item in Item.allItems)
            {
                if (item == null) continue;
                if (player != null && item.transform.IsChildOf(player)) continue;
                keys.Add("I:" + item.id + "@" + Cell(item.transform.position));
            }
            foreach (BuildingEntity be in Object.FindObjectsOfType<BuildingEntity>())
            {
                string name = StripClone(be.gameObject.name);
                if (PathObjects.Contains(name)) continue;
                keys.Add("B:" + name + "@" + Cell(be.transform.position));
            }
            return keys;
        }

        private static string Cell(Vector3 p)
        {
            return Mathf.RoundToInt(p.x).ToString(CultureInfo.InvariantCulture) + ","
                 + Mathf.RoundToInt(p.y).ToString(CultureInfo.InvariantCulture);
        }

        private static string StripClone(string name)
        {
            return name.EndsWith("(Clone)") ? name.Substring(0, name.Length - 7) : name;
        }
    }
}
