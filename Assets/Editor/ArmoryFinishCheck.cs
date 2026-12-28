#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AirsoftFPS.Editor
{
    // Play-mode check of the weapon finishes (WeaponSkins) and the Expert bot difficulty:
    // finishes unlock by level, a locked one can't be chosen, a chosen one is saved per weapon and
    // repaints the Armory replica (its furniture takes the finish colour), level-ups list new finishes,
    // and Expert bots react faster and aim better than Hard ones. The profile's own finishes are put
    // back at the end. Saves the Armory's spinning replicas to Logs/ArmoryFinishes.png.
    //
    // Batch (graphics on, no -quit: it exits itself):
    //   Unity -batchmode -projectPath <p> -executeMethod AirsoftFPS.Editor.ArmoryFinishCheck.RunBatch -logFile <log>
    public static class ArmoryFinishCheck
    {
        static int stage, fails, passes;
        static double stageStart, runStart;
        static bool batch;
        static List<WeaponFinish> saved;
        static int savedXp;
        static readonly System.Text.StringBuilder log = new System.Text.StringBuilder();
        const BindingFlags ANY = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        public static void RunBatch() { batch = true; Run(); }

        [MenuItem("Tools/Airsoft/Play Check: Weapon Finishes")]
        static void Run()
        {
            stage = 0; fails = passes = 0;
            log.Clear();
            log.AppendLine("[Airsoft] Play check: weapon finishes + Expert bots");
            EditorSceneManager.OpenScene("Assets/Scenes/AirsoftLobby.unity", OpenSceneMode.Single);
            runStart = stageStart = EditorApplication.timeSinceStartup;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.isPlaying = true;
        }

        static void Check(bool ok, string what)
        {
            if (ok) passes++; else fails++;
            log.AppendLine((ok ? "  PASS " : "  FAIL ") + what);
        }

        static void Next() { stage++; stageStart = EditorApplication.timeSinceStartup; }
        static double InStage => EditorApplication.timeSinceStartup - stageStart;

        static void Finish(string why = null)
        {
            if (why != null) { fails++; log.AppendLine("  FAIL " + why); }
            if (saved != null)
            {
                var d = PlayerProfile.Data;
                d.finishes.Clear();
                d.finishes.AddRange(saved);
                d.totalXp = savedXp;
                PlayerProfile.Save();
            }
            log.AppendLine($"  => {passes} passed, {fails} failed");
            if (fails == 0) Debug.Log(log.ToString()); else Debug.LogError(log.ToString());
            EditorApplication.update -= Tick;
            if (batch) EditorApplication.Exit(fails == 0 ? 0 : 1);
            else EditorApplication.isPlaying = false;
        }

        static bool Near(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.03f;

        // Does any renderer of the Armory replica i wear colour c?
        static bool Wears(int i, Color c)
        {
            var spinners = (List<Transform>)typeof(ShopShowcase).GetField("spinners", ANY).GetValue(null);
            if (i >= spinners.Count || spinners[i] == null) return false;
            foreach (var r in spinners[i].GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m != null && m.HasProperty("_BaseColor") && Near(m.GetColor("_BaseColor"), c)) return true;
            return false;
        }

        static void SaveTexture(Texture t, string path)
        {
            var rt = t as RenderTexture;
            if (rt == null) return;
            var cam = (Camera)typeof(ShopShowcase).GetField("cam", ANY).GetValue(null);
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            // on a dark ground, like the shop cards
            var px = tex.GetPixels();
            var bg = UIKit.Hex("#1B1D1A");
            for (int k = 0; k < px.Length; k++) px[k] = Color.Lerp(bg, new Color(px[k].r, px[k].g, px[k].b), px[k].a);
            tex.SetPixels(px);
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            log.AppendLine("  saved " + path);
        }

        static void Tick()
        {
            if (EditorApplication.timeSinceStartup - runStart > 90) { Finish("timed out in stage " + stage); return; }
            if (!EditorApplication.isPlaying) return;
            try
            {
                switch (stage)
                {
                    case 0:
                    {
                        if (InStage < 2) return;
                        var d = PlayerProfile.Data;
                        saved = new List<WeaponFinish>(d.finishes);
                        savedXp = d.totalXp;
                        d.totalXp = PlayerProfile.XpAtLevel(12);   // level 12: up to Arctic (10), not Crimson (13)
                        d.finishes.Clear();
                        var all = WeaponData.GetAllWeapons();
                        string uzi = Array.Find(all, w => w.model == "Uzi")?.weaponName;
                        int uziIdx = Array.FindIndex(all, w => w.model == "Uzi");
                        Check(uzi != null, "the Uzi is in the Armory (index " + uziIdx + ")");

                        Check(WeaponSkins.Chosen(uzi) == 0, "no choice yet: Factory");
                        Check(WeaponSkins.Unlocked(4) && !WeaponSkins.Unlocked(5), "level 12: Arctic unlocked, Crimson locked");
                        WeaponSkins.Choose(uzi, 5);
                        Check(WeaponSkins.Chosen(uzi) == 0, "a locked finish can't be chosen");
                        WeaponSkins.Choose(uzi, 1);
                        Check(WeaponSkins.Chosen(uzi) == 1, "Desert chosen for the Uzi");
                        Check(d.finishes.Count == 1, "saved in the profile");

                        _ = ShopShowcase.Texture;   // builds the stage
                        ShopShowcase.Show(true);
                        SaveTexture(ShopShowcase.Texture, "Logs/ArmoryBefore.png");
                        ShopShowcase.Repaint(uziIdx);
                        Check(Wears(uziIdx, UIKit.Hex("#B29C74")), "the Armory Uzi is repainted Desert");

                        // a few more for the picture, then the factory finish again for the Uzi
                        for (int i = 0; i < all.Length && i < 10; i++)
                        {
                            int f = i % 5;   // Factory, Desert, Woodland, Urban, Arctic
                            WeaponSkins.Choose(all[i].weaponName, f);
                            ShopShowcase.Repaint(i);
                        }
                        Check(!WeaponSkins.UnlocksAt(5).TrueForAll(s => !s.Contains("Woodland")), "reaching level 5 lists the Woodland finish");
                        d.totalXp = PlayerProfile.XpAtLevel(2);
                        Check(WeaponSkins.Chosen(all[4].weaponName) == 0, "back at level 2 a locked choice falls back to Factory");
                        d.totalXp = PlayerProfile.XpAtLevel(12);

                        // Expert bots
                        Check(MatchNet.BOT_DIFFICULTY_NAMES.Length == 4 && MatchNet.BOT_DIFFICULTY_NAMES[3] == "Expert", "lobby offers EXPERT");
                        var forM = typeof(BotBrain).GetMethod("For", ANY);
                        object hard = forM.Invoke(null, new object[] { MatchNet.BotDifficulty.Hard });
                        object expert = forM.Invoke(null, new object[] { MatchNet.BotDifficulty.Expert });
                        float F(object s, string f) => (float)s.GetType().GetField(f).GetValue(s);
                        Check(F(expert, "reaction") < F(hard, "reaction") && F(expert, "spread") < F(hard, "spread")
                              && F(expert, "accuracy") > F(hard, "accuracy"), "Expert: faster and more accurate than Hard");
                        Next(); break;
                    }
                    case 1:
                    {
                        if (InStage < 0.5) return;
                        SaveTexture(ShopShowcase.Texture, "Logs/ArmoryFinishes.png");
                        // the Armory window itself, with the finish swatches on the cards
                        var t = typeof(ShopUI).GetNestedType("ShopPanel", ANY);
                        var panel = t != null ? UnityEngine.Object.FindAnyObjectByType(t, FindObjectsInactive.Include) : null;
                        Check(panel != null, "the Armory window exists in the menu");
                        if (panel != null) t.GetMethod("Open").Invoke(panel, null);
                        Next(); break;
                    }
                    case 2:
                        if (InStage < 1) return;
                        HudViewCheck.SaveView("Logs/ArmoryPanel.png");
                        ShopShowcase.Show(false);
                        Finish();
                        break;
                }
            }
            catch (Exception e) { Finish("exception: " + e); }
        }
    }
}
#endif
