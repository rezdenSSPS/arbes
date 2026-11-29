#if UNITY_EDITOR
using System;
using System.Reflection;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AirsoftFPS.Editor
{
    // Play-mode check of the full-screen map (BigMap, M) and the results screen's second stats row:
    // host + 3 bots on one map / mode, the map opens with the arena picture, your arrow and the mode's
    // objectives; the host fires a few BBs (counted for accuracy); then the match is ended and the results
    // screen shows ACCURACY / BEST STREAK / TIMES HIT. Saves what it saw (HUD included) to
    // Logs/HudView_map.png and Logs/HudView_results.png.
    //
    // Batch (graphics on, no -quit: it exits itself):
    //   Unity -batchmode -projectPath <p> -executeMethod AirsoftFPS.Editor.HudViewCheck.RunBatch [-viewMode 6] [-viewMap 0] -logFile <log>
    public static class HudViewCheck
    {
        static int stage, fails, passes, savedBotFill, shotsBefore;
        static double stageStart, runStart;
        static bool batch;
        static MatchNet.GameModeType mode = MatchNet.GameModeType.Domination;
        static int mapIndex;
        static readonly System.Text.StringBuilder log = new System.Text.StringBuilder();
        const BindingFlags ANY = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        public static void RunBatch()
        {
            batch = true;
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++)
            {
                if (a[i] == "-viewMode") mode = (MatchNet.GameModeType)int.Parse(a[i + 1]);
                if (a[i] == "-viewMap") mapIndex = int.Parse(a[i + 1]);
            }
            Run();
        }

        [MenuItem("Tools/Airsoft/Play Check: Big Map + Results")]
        static void Run()
        {
            stage = 0; fails = passes = 0;
            savedBotFill = PlayerPrefs.GetInt("Airsoft.Bots", 0);
            log.Clear();
            log.AppendLine($"[Airsoft] Play check: big map + results ({mode}, map {mapIndex})");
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
            log.AppendLine($"  => {passes} passed, {fails} failed");
            if (fails == 0) Debug.Log(log.ToString()); else Debug.LogError(log.ToString());
            EditorApplication.update -= Tick;
            PlayerPrefs.SetInt("Airsoft.Bots", savedBotFill);
            PlayerPrefs.Save();
            if (batch) EditorApplication.Exit(fails == 0 ? 0 : 1);
            else EditorApplication.isPlaying = false;
        }

        static Transform Me()
        {
            var nm = NetworkManager.Singleton;
            return nm != null && nm.LocalClient != null && nm.LocalClient.PlayerObject != null ? nm.LocalClient.PlayerObject.transform : null;
        }

        // The game view as the player sees it: the player camera plus the overlay canvases (switched to
        // camera space for this one render).
        public static void SaveView(string path, int w = 1280, int h = 720)
        {
            var me = Me();
            Camera cam = me != null ? me.GetComponent<FPSController>().playerCamera : null;
            if (cam == null)
                foreach (var c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
                    if (c.isActiveAndEnabled && (cam == null || c.depth > cam.depth)) cam = c;
            if (cam == null) return;
            var rt = new RenderTexture(w, h, 24);
            var canvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None);
            var modes = new RenderMode[canvases.Length];
            var dists = new float[canvases.Length];
            for (int i = 0; i < canvases.Length; i++)
            {
                modes[i] = canvases[i].renderMode;
                dists[i] = canvases[i].planeDistance;
                if (canvases[i].isRootCanvas && modes[i] == RenderMode.ScreenSpaceOverlay)
                {
                    canvases[i].renderMode = RenderMode.ScreenSpaceCamera;
                    canvases[i].worldCamera = cam;
                    canvases[i].planeDistance = Mathf.Max(cam.nearClipPlane * 2f, 0.1f) + 0.01f * (100 - canvases[i].sortingOrder);
                }
            }
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            Canvas.ForceUpdateCanvases();
            cam.Render();
            cam.targetTexture = prev;
            for (int i = 0; i < canvases.Length; i++)
            {
                canvases[i].renderMode = modes[i];
                canvases[i].planeDistance = dists[i];
            }
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
            log.AppendLine("  saved " + path);
        }

        static void Tick()
        {
            if (EditorApplication.timeSinceStartup - runStart > 240) { Finish("timed out in stage " + stage); return; }
            if (!EditorApplication.isPlaying) return;
            var nm = NetworkManager.Singleton;
            var mn = MatchNet.Instance;
            try
            {
                switch (stage)
                {
                    case 0:
                        if (nm == null || InStage < 1) return;
                        var utp = nm.GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
                        if (utp != null) utp.SetConnectionData("127.0.0.1", (ushort)UnityEngine.Random.Range(20000, 40000));
                        nm.StartHost();
                        Next(); break;
                    case 1:
                        if (mn == null || mn.Roster.Count == 0 || InStage < 1) return;
                        mn.HostLockMap(mapIndex);
                        mn.HostSetMode(mode);
                        mn.HostSetBots(3);
                        if (!mn.LocalReady) mn.ToggleReady();
                        Next(); break;
                    case 2:
                        if (!mn.AllReady()) { if (InStage > 10) Finish("never ready"); return; }
                        mn.HostStartMatch();
                        Next(); break;
                    case 3:
                        if (SceneManager.GetActiveScene().name != MatchNet.CurrentMapScene || Me() == null || MatchIntro.Flying || MatchNet.IntroFrozen || InStage < 3)
                        { if (InStage > 60) Finish("arena never came up"); return; }
                        Me().GetComponent<Health>().spawnProtectedUntil.Value = nm.ServerTime.Time + 600;
                        Check(Minimap.ArenaTexture != null, "the arena was photographed (minimap / big map picture)");
                        Check(!BigMap.IsOpen, "big map starts closed");
                        typeof(BigMap).GetProperty("IsOpen", ANY).SetValue(null, true);   // = pressing M
                        Next(); break;
                    case 4:
                    {
                        if (InStage < 0.5) return;
                        var bm = UnityEngine.Object.FindAnyObjectByType<BigMap>();
                        var panel = bm != null ? (GameObject)typeof(BigMap).GetField("panel", ANY).GetValue(bm) : null;
                        Check(panel != null && panel.activeInHierarchy, "M opens the full-screen map");
                        var list = new System.Collections.Generic.List<ObjectiveMode.MapMarker>();
                        ObjectiveMode.Active?.MapMarkers(list);
                        bool wantsMarkers = mode == MatchNet.GameModeType.Domination || mode == MatchNet.GameModeType.CaptureTheFlag || mode == MatchNet.GameModeType.Bomb;
                        if (wantsMarkers) Check(list.Count >= 2, "objectives on the map: " + list.Count);
                        SaveView("Logs/HudView_map.png");
                        typeof(BigMap).GetProperty("IsOpen", ANY).SetValue(null, false);
                        // a few trigger pulls for the accuracy stat
                        shotsBefore = 0;
                        var wc = Me().GetComponent<WeaponController>();
                        var fire = typeof(WeaponController).GetMethod("FireBBs", ANY);
                        for (int i = 0; i < 5; i++) fire.Invoke(wc, new object[] { wc.CurrentWeapon });
                        Next(); break;
                    }
                    case 5:
                    {
                        if (InStage < 1) return;
                        // end the match: the host wins
                        typeof(MatchNet).GetMethod("EndMatch", ANY).Invoke(mn, new object[] { nm.LocalClientId, mn.TeamOf(nm.LocalClientId), false, false });
                        Next(); break;
                    }
                    case 6:
                    {
                        if (mn.CurrentPhase != MatchNet.Phase.Results || InStage < 2) { if (InStage > 10) Finish("no results screen"); return; }
                        var lm = PlayerProfile.LastMatch;
                        Check(lm != null && lm.completed, "the match was committed to the profile");
                        Check(lm != null && lm.shots >= 5, "trigger pulls counted: " + (lm != null ? lm.shots : -1));
                        var hud = UnityEngine.Object.FindAnyObjectByType<HUDManager>();
                        var stats = (System.Collections.IList)typeof(HUDManager).GetField("resStats", ANY).GetValue(hud);
                        Check(stats.Count == 6, "results: six stat cells");
                        if (stats.Count == 6)
                        {
                            var acc = (ValueTuple<TMPro.TextMeshProUGUI, TMPro.TextMeshProUGUI>)stats[3];
                            Check(acc.Item2.text == "ACCURACY" && acc.Item1.text.EndsWith("%"), "results: accuracy shown (" + acc.Item1.text + ")");
                            var st = (ValueTuple<TMPro.TextMeshProUGUI, TMPro.TextMeshProUGUI>)stats[4];
                            Check(st.Item2.text.StartsWith("BEST"), "results: best streak shown (" + st.Item1.text + ")");
                        }
                        Check(!BigMap.IsOpen, "big map closed on the results screen");
                        SaveView("Logs/HudView_results.png");
                        Finish();
                        break;
                    }
                }
            }
            catch (Exception e) { Finish("exception: " + e); }
        }
    }
}
#endif
