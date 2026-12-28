using System;
using System.Collections.Generic;
using UnityEngine;

namespace AirsoftFPS
{
    // Weapon finishes unlocked by level: each recolours a replica's furniture (polymer / wood parts) and
    // some its metal too, on top of the factory finish (AirsoftGuns.Paint). Brass rounds and parts the
    // finishes don't know keep their colours. Chosen per weapon in the Armory, saved in the profile
    // (ProfileData.finishes). Shown on your own first-person replica and in the Armory; the other players
    // see the factory finish (nothing new goes over the network).
    public static class WeaponSkins
    {
        public struct Skin
        {
            public string name;
            public int level;          // player level that unlocks it
            public string body;        // furniture colour (null = keep)
            public string metal;       // metal colour (null = keep)
            public float metalSmooth, metalMetallic;
        }

        public static readonly Skin[] All =
        {
            new Skin { name = "Factory",  level = 1 },
            new Skin { name = "Desert",   level = 3,  body = "#B29C74" },
            new Skin { name = "Woodland", level = 5,  body = "#56633D" },
            new Skin { name = "Urban",    level = 7,  body = "#5A5F65", metal = "#3A3D41", metalSmooth = 0.45f, metalMetallic = 0.55f },
            new Skin { name = "Arctic",   level = 10, body = "#E2E5E8", metal = "#9BA1A7", metalSmooth = 0.5f, metalMetallic = 0.5f },
            new Skin { name = "Crimson",  level = 13, body = "#8E211B", metal = "#26282B", metalSmooth = 0.6f, metalMetallic = 0.65f },
            new Skin { name = "Midnight", level = 16, body = "#1B2236", metal = "#2C3754", metalSmooth = 0.7f, metalMetallic = 0.7f },
            new Skin { name = "Gold",     level = 20, body = "#151515", metal = "#D4A23C", metalSmooth = 0.85f, metalMetallic = 0.95f },
        };

        public static Color Swatch(int i)
        {
            var s = All[Mathf.Clamp(i, 0, All.Length - 1)];
            return UIKit.Hex(s.metal != null && s.name == "Gold" ? s.metal : s.body ?? "#2B2D30");
        }

        public static bool Unlocked(int i) => i >= 0 && i < All.Length && PlayerProfile.Level >= All[i].level;

        // The finish this weapon wears (Factory when none was picked, or the picked one is locked again
        // after switching to another account).
        public static int Chosen(string weapon)
        {
            if (string.IsNullOrEmpty(weapon)) return 0;
            foreach (var f in PlayerProfile.Data.finishes)
                if (f.weapon == weapon)
                {
                    int i = Array.FindIndex(All, s => s.name == f.finish);
                    return Unlocked(i) ? i : 0;
                }
            return 0;
        }

        public static void Choose(string weapon, int i)
        {
            if (string.IsNullOrEmpty(weapon) || !Unlocked(i)) return;
            var list = PlayerProfile.Data.finishes;
            list.RemoveAll(f => f.weapon == weapon);
            if (i > 0) list.Add(new WeaponFinish { weapon = weapon, finish = All[i].name });
            PlayerProfile.Save();
        }

        // "Desert weapon finish" lines for the level-up box on the results screen.
        public static List<string> UnlocksAt(int level)
        {
            var list = new List<string>();
            foreach (var s in All) if (s.level == level && level > 1) list.Add(s.name + " weapon finish");
            return list;
        }
    }

    [Serializable]
    public class WeaponFinish { public string weapon; public string finish; }
}
