using System.Collections.Generic;
using UnityEngine;

namespace DailySeeds.Run
{
    public sealed class LoadoutItem
    {
        public string Id;
        public float Condition;
        /// <summary>Name of the parent object (slot, container item or limb) for context.</summary>
        public string Parent;
    }

    /// <summary>
    /// What the player actually carries at a given moment. It is recorded independently of any
    /// loadout mod, so the server can check Prepared-run rules (budget, allowed items) against the
    /// real inventory rather than trusting the loadout mod's own report.
    /// </summary>
    public sealed class LoadoutSnapshot
    {
        public float GameTime;
        public int Character;
        public int STR;
        public int RES;
        public int INT;
        public List<LoadoutItem> Items = new List<LoadoutItem>();

        public static LoadoutSnapshot Capture()
        {
            PlayerCamera cam = PlayerCamera.main;
            if (cam == null || cam.body == null) return null;
            Body body = cam.body;

            var snapshot = new LoadoutSnapshot
            {
                GameTime = WorldGeneration.TotalRunTime(),
                Character = body.charType
            };
            if (body.skills != null)
            {
                snapshot.STR = body.skills.STR;
                snapshot.RES = body.skills.RES;
                snapshot.INT = body.skills.INT;
            }

            Transform root = body.transform;
            foreach (Item item in Item.allItems)
            {
                if (item == null || !item.transform.IsChildOf(root)) continue;
                Transform parent = item.transform.parent;
                snapshot.Items.Add(new LoadoutItem
                {
                    Id = item.id,
                    Condition = Mathf.Round(item.condition * 100f) / 100f,
                    Parent = parent != null ? parent.name : null
                });
            }
            snapshot.Items.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            return snapshot;
        }
    }
}
