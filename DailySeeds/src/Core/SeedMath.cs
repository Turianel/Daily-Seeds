using System.Text;

namespace DailySeeds.Core
{
    /// <summary>
    /// Stable, runtime-independent hashing helpers. Never use string.GetHashCode for seeds:
    /// it is not guaranteed to be stable between runtimes.
    /// </summary>
    internal static class SeedMath
    {
        private const ulong FnvOffset = 14695981039346656037UL;
        private const ulong FnvPrime = 1099511628211UL;

        public static ulong Fnv1a64(string text)
        {
            ulong hash = FnvOffset;
            foreach (byte b in Encoding.UTF8.GetBytes(text ?? string.Empty))
            {
                hash ^= b;
                hash *= FnvPrime;
            }
            return hash;
        }

        public static ulong SplitMix64(ulong x)
        {
            x += 0x9E3779B97F4A7C15UL;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            return x ^ (x >> 31);
        }

        public static ulong Mix(ulong seed, long value)
        {
            return SplitMix64(seed ^ SplitMix64(unchecked((ulong)value)));
        }

        public static ulong Mix(ulong seed, params long[] values)
        {
            ulong h = seed;
            foreach (long v in values) h = Mix(h, v);
            return h;
        }

        public static ulong Mix(ulong seed, string tag)
        {
            return SplitMix64(seed ^ Fnv1a64(tag));
        }

        /// <summary>Folds a 64-bit seed into the int accepted by UnityEngine.Random.InitState.</summary>
        public static int ToUnitySeed(ulong seed)
        {
            return unchecked((int)(seed ^ (seed >> 32)));
        }

        /// <summary>
        /// The world seed handed to QoL Unknown: a positive, non-zero int, because QoL takes
        /// the seed as text and 0 means "no seed".
        /// </summary>
        public static int ToWorldSeed(ulong runSeed)
        {
            int s = ToUnitySeed(SplitMix64(runSeed)) & int.MaxValue;
            return s == 0 ? 1 : s;
        }

        public static string ToHex(ulong value)
        {
            return value.ToString("x16");
        }
    }
}
