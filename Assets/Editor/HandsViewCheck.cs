#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AirsoftFPS.Editor
{
    // Play-mode look at the first-person hands (ViewmodelHands): a private training session, then each of a
    // few weapons at rest, mid-reload and mid-inspect, rendered by the player camera without the HUD. Checks
    // both hands are built and on screen, and puts the shots on one sheet, Logs/Hands_sheet.png, plus
    // close-ups of the screen's lower right quarter (where the hands are), four a sheet: Logs/Hands_close_<n>.png.
    //
    // Batch (graphics on, no -quit: it exits itself):
    //   Unity -batchmode -projectPath <p> -executeMethod AirsoftFPS.Editor.HandsViewCheck.RunBatch -logFile <log>
    public static class HandsViewCheck
    {
        static int stage, fails, passes, shot;
        static double stageStart, runStart, waitFor;
        static bool batch;
        static readonly System.Text.StringBuilder log = new System.Text.StringBuilder();
        const BindingFlags ANY = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int SW = 640, SH = 360, COLS = 4;
        const int CW = 960, CH = 540;                // close-up tile = the lower right quarter of a 1920x1080 view

        // weapon model, pose (0 rest, 1 reload at u, 2 inspect at u), u
        static readonly (string model, int pose, float u)[] Shots =
        {
            ("Pistol", 0, 0f), ("Uzi", 0, 0f), ("AK47", 0, 0f), ("SniperRifle", 0, 0f),
            ("Pistol", 1, 0.2f), ("AK47", 1, 0.2f), ("Shotgun", 1, 0.8f), ("AK47", 2, 0.65f),
            ("Revolver", 0, 0f), ("P90", 0, 0f), ("Rifle", 0, 0f), ("Shotgun", 0, 0f),
            ("BoltRifle", 0, 0f), ("BoltRifle", 1, 0.83f), ("SniperRifle", 1, 0.2f), ("P90", 1, 0.2f),
        };
        static readonly List<Texture2D> pics = new List<Texture2D>();
        static readonly List<Texture2D> closeUps = new List<Texture2D>();

        public static void RunBatch() { batch = true; Run(); }

        [MenuItem("Tools/Airsoft/Play Check: Hands View")]
        static void Run()
        {
            stage = 0; fails = passes = 0; shot = 0;
            pics.Clear(); closeUps.Clear();
            log.Clear();
            log.AppendLine("[Airsoft] Play check: first-person hands");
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

        // Every weapon counts as owned while the check runs (in memory; the profile's own list is put back).
        static List<string> savedOwned;
        static void OwnAll(bool on)
        {
            var owned = PlayerProfile.Data.owned;
            if (on)
            {
                savedOwned = new List<string>(owned);
                foreach (var w in WeaponData.GetAllWeapons()) if (!owned.Contains(w.weaponName)) owned.Add(w.weaponName);
            }
            else if (savedOwned != null) { owned.Clear(); owned.AddRange(savedOwned); savedOwned = null; PlayerProfile.Save(); }
        }

        static void Next() { stage++; stageStart = EditorApplication.timeSinceStartup; }
        static double InStage => EditorApplication.timeSinceStartup - stageStart;

        static void Finish(string why = null)
        {
            OwnAll(false);
            if (why != null) { fails++; log.AppendLine("  FAIL " + why); }
            log.AppendLine($"  => {passes} passed, {fails} failed");
            if (fails == 0) Debug.Log(log.ToString()); else Debug.LogError(log.ToString());
            EditorApplication.update -= Tick;
            if (batch) EditorApplication.Exit(fails == 0 ? 0 : 1);
            else EditorApplication.isPlaying = false;
        }

        static Transform Me()
        {
            var nm = NetworkManager.Singleton;
            return nm != null && nm.LocalClient != null && nm.LocalClient.PlayerObject != null ? nm.LocalClient.PlayerObject.transform : null;
        }

        static Texture2D Render(Camera cam, int w, int h)
        {
            var rt = new RenderTexture(w, h, 24) { antiAliasing = 4 };
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prev;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            rt.Release();
            return tex;
        }

        static void SaveSheet(List<Texture2D> tiles, int from, int count, int cols, int w, int h, string path)
        {
            int rows = (count + cols - 1) / cols;
            var sheet = new Texture2D(w * cols, h * rows, TextureFormat.RGB24, false);
            for (int i = 0; i < count; i++)
                sheet.SetPixels(i % cols * w, (rows - 1 - i / cols) * h, w, h, tiles[from + i].GetPixels());
            sheet.Apply();
            System.IO.File.WriteAllBytes(path, sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
            log.AppendLine("  saved " + path);
        }

        // Is any piece of this hand inside the view? (Its palm centre sits just past the corner on most guns.)
        static int PiecesInView(Transform hand, Camera cam)
        {
            int n = 0;
            foreach (var r in hand.GetComponentsInChildren<Renderer>())
            {
                Vector3 vp = cam.WorldToViewportPoint(r.bounds.center);
                if (vp.z > 0f && vp.x > 0f && vp.x < 1f && vp.y > 0f && vp.y < 1f) n++;
            }
            return n;
        }

        static void Tick()
        {
            if (EditorApplication.timeSinceStartup - runStart > 180) { Finish("timed out in stage " + stage); return; }
            if (!EditorApplication.isPlaying) return;
            var nm = NetworkManager.Singleton;
            try
            {
                switch (stage)
                {
                    case 0:
                    {
                        if (InStage < 2) return;
                        var ui = UnityEngine.Object.FindAnyObjectByType<NetworkUI>();
                        typeof(NetworkUI).GetMethod("OnTraining", ANY).Invoke(ui, null);
                        Next(); break;
                    }
                    case 1:
                    {
                        if (TrainingRange.Active == null || Me() == null) { if (InStage > 60) Finish("the range never came up"); return; }
                        if (InStage < 1.5) return;
                        Me().GetComponent<Health>().spawnProtectedUntil.Value = nm.ServerTime.Time + 600;
                        // hide the range's own panel: only the hands matter here
                        var wc = Me().GetComponent<WeaponController>();
                        var hands = wc.GetComponent<ViewmodelHands>();
                        Check(hands != null, "the owner has viewmodel hands");
                        OwnAll(true);
                        Next(); break;
                    }
                    case 2:
                    {
                        // set up the next shot
                        if (shot >= Shots.Length) { stage = 4; return; }
                        var s = Shots[shot];
                        var wc = Me().GetComponent<WeaponController>();
                        int idx = Array.FindIndex(wc.weapons, w => w.model == s.model);
                        typeof(WeaponController).GetMethod("SwitchToWeapon", ANY).Invoke(wc, new object[] { idx });
                        typeof(WeaponController).GetField("switchLower", ANY).SetValue(wc, 0f);
                        waitFor = 0.4;
                        if (s.pose == 1)
                        {
                            typeof(WeaponController).GetField("ammoInMag", ANY).SetValue(wc, 0);
                            typeof(WeaponController).GetField("ammoReserve", ANY).SetValue(wc, 999);
                            typeof(WeaponController).GetMethod("StartReload", ANY).Invoke(wc, null);
                            waitFor = wc.weapons[idx].reloadTime * s.u;
                        }
                        else if (s.pose == 2)
                        {
                            waitFor = 0.3;   // let the switch settle, then inspect
                        }
                        Next(); break;
                    }
                    case 3:
                    {
                        var s = Shots[shot];
                        var wc = Me().GetComponent<WeaponController>();
                        var hands = wc.GetComponent<ViewmodelHands>();
                        if (s.pose == 2 && !hands.Inspecting && InStage >= waitFor && InStage < waitFor + 0.2) { hands.StartInspect(); stageStart = EditorApplication.timeSinceStartup; waitFor = ViewmodelHands.INSPECT_SECONDS * s.u; return; }
                        if (InStage < waitFor) return;
                        var cam = Me().GetComponent<FPSController>().playerCamera;
                        if (wc.CurrentWeapon.model != s.model) Check(false, $"{s.model} should be in hand, not {wc.CurrentWeapon.model}");
                        pics.Add(Render(cam, SW, SH));
                        var full = Render(cam, CW * 2, CH * 2);
                        var close = new Texture2D(CW, CH, TextureFormat.RGB24, false);
                        close.SetPixels(full.GetPixels(CW, 0, CW, CH));
                        closeUps.Add(close);
                        UnityEngine.Object.DestroyImmediate(full);
                        // both hands visible at rest
                        if (s.pose == 0)
                        {
                            var l = FindDeep(wc.transform, "VMHand");
                            var r = FindDeep(wc.transform, "VMHandR");
                            bool both = l != null && l.gameObject.activeInHierarchy && r != null && r.gameObject.activeInHierarchy;
                            Check(both, s.model + ": both hands on the gun");
                            if (both)
                            {
                                int nl = PiecesInView(l, cam), nr = PiecesInView(r, cam);
                                Check(nl > 0 && nr > 0, $"{s.model}: both hands in view (left {nl} pieces, right {nr})");
                            }
                        }
                        shot++;
                        stage = 2; stageStart = EditorApplication.timeSinceStartup;
                        break;
                    }
                    case 4:
                        SaveSheet(pics, 0, pics.Count, COLS, SW, SH, "Logs/Hands_sheet.png");
                        for (int i = 0; i < closeUps.Count; i += 4)
                            SaveSheet(closeUps, i, Mathf.Min(4, closeUps.Count - i), 2, CW, CH, $"Logs/Hands_close_{i / 4 + 1}.png");
                        Finish();
                        break;
                }
            }
            catch (Exception e) { Finish("exception: " + e); }
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t) { var f = FindDeep(c, name); if (f != null) return f; }
            return null;
        }
    }
}
#endif
