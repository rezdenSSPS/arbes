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
    // Play-mode check of TRAINING: the menu button hosts a private session (loopback only) and loads
    // Town as a one-player FFA without bots or clock; the range stands its targets in sight of the start
    // line and puts you there; a BB fired at a target knocks it down (and it stands up again); the
    // walkthrough ticks off steps; leaving restores the lobby settings it borrowed. Saves the view to
    // Logs/Training_range.png.
    //
    // Batch (graphics on, no -quit: it exits itself):
    //   Unity -batchmode -projectPath <p> -executeMethod AirsoftFPS.Editor.TrainingCheck.RunBatch -logFile <log>
    public static class TrainingCheck
    {
        static int stage, fails, passes, savedBots;
        static string savedMode;
        static double stageStart, runStart;
        static bool batch;
        static readonly System.Text.StringBuilder log = new System.Text.StringBuilder();
        const BindingFlags ANY = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        public static void RunBatch() { batch = true; Run(); }

        [MenuItem("Tools/Airsoft/Play Check: Training")]
        static void Run()
        {
            stage = 0; fails = passes = 0;
            log.Clear();
            log.AppendLine("[Airsoft] Play check: training");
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
            if (batch) EditorApplication.Exit(fails == 0 ? 0 : 1);
            else EditorApplication.isPlaying = false;
        }

        static Transform Me()
        {
            var nm = NetworkManager.Singleton;
            return nm != null && nm.LocalClient != null && nm.LocalClient.PlayerObject != null ? nm.LocalClient.PlayerObject.transform : null;
        }

        // Aim the player's camera at a world point (yaw on the body, pitch on the camera holder).
        static void AimAt(Transform me, Vector3 p)
        {
            var fps = me.GetComponent<FPSController>();
            Vector3 eye = fps.playerCamera.transform.position;
            Vector3 d = p - eye;
            me.rotation = Quaternion.LookRotation(new Vector3(d.x, 0f, d.z));
            float pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
            typeof(FPSController).GetField("xRotation", ANY).SetValue(fps, pitch);
            fps.cameraHolder.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        static Collider nearest;

        static void Tick()
        {
            if (EditorApplication.timeSinceStartup - runStart > 180) { Finish("timed out in stage " + stage); return; }
            if (!EditorApplication.isPlaying) return;
            var nm = NetworkManager.Singleton;
            var mn = MatchNet.Instance;
            try
            {
                switch (stage)
                {
                    case 0:
                    {
                        if (InStage < 2) return;
                        var ui = UnityEngine.Object.FindAnyObjectByType<NetworkUI>();
                        Check(ui != null, "main menu is up");
                        savedBots = mn != null ? mn.BotsWanted : -1;
                        savedMode = mn != null ? mn.Mode.ToString() : "";
                        typeof(NetworkUI).GetMethod("OnTraining", ANY).Invoke(ui, null);   // = clicking TRAINING
                        Next(); break;
                    }
                    case 1:
                    {
                        var range = TrainingRange.Active;
                        if (range == null || Me() == null) { if (InStage > 60) Finish("the range never came up"); return; }
                        var utp = nm.GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
                        Check(utp.ConnectionData.ServerListenAddress == "127.0.0.1", "private session: listens on this computer only");
                        Check(mn.Training && mn.Mode == MatchNet.GameModeType.FreeForAll, "training is a one-player FFA");
                        Check(SceneManager.GetActiveScene().name == MapCatalog.SceneOf(MatchNet.TRAINING_MAP), "the range is in Town");
                        Check(mn.Roster.Count == 1, "no bots (roster " + mn.Roster.Count + ")");
                        Check(!mn.UsesTimeLimit && mn.TimeLeft < 0f, "no match clock");
                        Check(range.TargetCount >= 5, "targets standing: " + range.TargetCount);
                        Vector3 p = Me().position;
                        Check(Mathf.Abs(p.x + 36f) < 1.5f && Mathf.Abs(p.z - 0.4f) < 1.5f, $"you start at the west end of the street ({p.x:0.0}, {p.z:0.0})");
                        Me().GetComponent<Health>().spawnProtectedUntil.Value = nm.ServerTime.Time + 600;
                        Next(); break;
                    }
                    case 2:
                    {
                        if (InStage < 1) return;
                        HudViewCheck.SaveView("Logs/Training_range.png");
                        // shoot the nearest target in the chest
                        var me = Me();
                        nearest = null; float best = 1e9f;
                        foreach (var c in UnityEngine.Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None))
                            if (TrainingRange.IsTargetCollider(c))
                            {
                                float d = Vector3.Distance(c.bounds.center, me.position);
                                if (d < best) { best = d; nearest = c; }
                            }
                        Check(nearest != null, $"nearest target {best:0} m away");
                        AimAt(me, nearest.bounds.center + Vector3.up * 0.1f);
                        var wc = me.GetComponent<WeaponController>();
                        typeof(WeaponController).GetMethod("FireBBs", ANY).Invoke(wc, new object[] { wc.CurrentWeapon });
                        Next(); break;
                    }
                    case 3:
                    {
                        var range = TrainingRange.Active;
                        if (range.Hits < 1) { if (InStage > 3) Finish("the BB never knocked the target down"); return; }
                        Check(true, "a BB knocked the target down");
                        Check(!nearest.enabled, "a fallen target can't be hit again until it stands up");
                        Next(); break;
                    }
                    case 4:
                    {
                        if (!nearest.enabled) { if (InStage > 5) Finish("the target never stood up"); return; }
                        Check(true, $"the target stood up again after {InStage:0.0} s");
                        // step 1 (move): walk 4 m
                        var me = Me();
                        me.GetComponent<FPSController>().Teleport(me.position + me.forward * 4f, me.eulerAngles.y);
                        Next(); break;
                    }
                    case 5:
                        if (TrainingRange.Active.StepIndex < 1) { if (InStage > 4) Finish("step 1 (move) never ticked"); return; }
                        Check(true, "walkthrough: MOVE ticked, on to " + (TrainingRange.Active.StepIndex + 1));
                        nm.Shutdown();   // = leaving from the pause menu
                        Next(); break;
                    case 6:
                        if (mn.Training) { if (InStage > 6) Finish("training never ended"); return; }
                        Check(mn.BotsWanted == savedBots && mn.Mode.ToString() == savedMode, $"lobby settings back (bots {mn.BotsWanted}, {mn.Mode})");
                        Finish();
                        break;
                }
            }
            catch (Exception e) { Finish("exception: " + e); }
        }
    }
}
#endif
