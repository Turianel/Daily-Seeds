using DailySeeds.Core;
using UnityEngine;

namespace DailySeeds.Run
{
    /// <summary>
    /// Counts damage, sleep, meals and drinks of the local character by sampling its state a few times a second, not
    /// by hooking each source: food, water and damage come from dozens of places (and from other mods' items), and
    /// every one of them shows up as a change of limb health, hunger, thirst or the sleeping flag.
    /// A rise or drop that goes on over consecutive samples counts once (a meal of several items, a burst of hits).
    /// </summary>
    internal static class VitalsTracker
    {
        private const float SampleSeconds = 0.25f;
        private const float DamageThreshold = 0.5f;
        private const float NeedThreshold = 1.5f;

        private static Body _body;
        private static float _timer;
        private static float _lastGameSeconds;
        private static float[] _health;
        private static bool[] _broken, _lost;
        private static float _hunger, _thirst;
        private static bool _sleeping, _hurting, _eating, _drinking;

        /// <summary>Every frame from RunTracker while a seeded run is active.</summary>
        public static void Tick(Body body, bool generating)
        {
            if (body == null || generating || !body.alive || body.limbs == null)
            {
                _body = null; // start a new baseline when play resumes (new layer, loaded save, revival)
                return;
            }
            _timer -= Time.unscaledDeltaTime;
            if (_timer > 0f && body == _body) return;
            _timer = SampleSeconds;

            float now = RunClock.GameSeconds;
            if (body != _body || _health == null || _health.Length != body.limbs.Length)
            {
                Baseline(body, now);
                return;
            }

            VitalsTotals v = RunContext.Current.Vitals;
            float dropped = 0f;
            for (int i = 0; i < body.limbs.Length; i++)
            {
                Limb limb = body.limbs[i];
                if (limb == null) continue;
                if (limb.dismembered && !_lost[i]) v.LimbsLost++;
                if (limb.broken && !_broken[i]) v.BonesBroken++;
                float health = limb.skinHealth + limb.muscleHealth;
                if (!limb.dismembered && !_lost[i] && health < _health[i]) dropped += _health[i] - health;
                _health[i] = health;
                _broken[i] = limb.broken;
                _lost[i] = limb.dismembered;
            }
            bool hurting = dropped > DamageThreshold;
            if (hurting)
            {
                v.Damage += dropped;
                if (!_hurting) v.Hits++;
            }
            _hurting = hurting;

            float ate = body.hunger - _hunger, drank = body.thirst - _thirst;
            bool eating = ate > NeedThreshold, drinking = drank > NeedThreshold;
            if (eating)
            {
                v.FoodEaten += ate;
                if (!_eating) v.Meals++;
            }
            if (drinking)
            {
                v.WaterDrunk += drank;
                if (!_drinking) v.Drinks++;
            }
            _eating = eating;
            _drinking = drinking;
            _hunger = body.hunger;
            _thirst = body.thirst;

            if (body.sleeping)
            {
                if (!_sleeping) v.Sleeps++;
                v.SleepGameSeconds += Mathf.Max(0f, now - _lastGameSeconds);
            }
            _sleeping = body.sleeping;
            _lastGameSeconds = now;
        }

        private static void Baseline(Body body, float now)
        {
            _body = body;
            int n = body.limbs.Length;
            _health = new float[n];
            _broken = new bool[n];
            _lost = new bool[n];
            for (int i = 0; i < n; i++)
            {
                Limb limb = body.limbs[i];
                if (limb == null) continue;
                _health[i] = limb.skinHealth + limb.muscleHealth;
                _broken[i] = limb.broken;
                _lost[i] = limb.dismembered;
            }
            _hunger = body.hunger;
            _thirst = body.thirst;
            _sleeping = body.sleeping;
            _hurting = _eating = _drinking = false;
            _lastGameSeconds = now;
        }
    }
}
