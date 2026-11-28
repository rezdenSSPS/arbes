#if UNITY_EDITOR
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Video;

namespace AirsoftFPS.Editor
{
    // Play-mode check of the main-menu video background (MenuShowcase with Resources/MenuClips):
    // the clips load, one plays into its render texture (picture not black, frames advancing), and after
    // a clip the next one fades in (the slide index moves on, the new clip plays). Saves the frames it saw
    // to Temp/MenuVideoCheck_<n>.png.
    //
    // Batch (graphics on, no -quit: it exits itself):
    //   Unity -batchmode -projectPath <p> -executeMethod AirsoftFPS.Editor.MenuVideoCheck.RunBatch -logFile <log>
    public static class MenuVideoCheck
    {
        static int stage, fails, passes;
        static double stageStart, runStart;
        static bool batch;
        static MenuShowcase sc;
        static long firstFrame;
        static VideoClip firstClip;
        static int slides;
        static readonly System.Text.StringBuilder log = new System.Text.StringBuilder();
        const BindingFlags ANY = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        public static void RunBatch() { batch = true; Run(); }

        [MenuItem("Tools/Airsoft/Play Check: Menu Video")]
        static void Run()
        {
            stage = 0; fails = passes = 0; sc = null; slides = 0;
            log.Clear();
            log.AppendLine("[Airsoft] Play check: menu video");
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

        static T Field<T>(string name) => (T)typeof(MenuShowcase).GetField(name, ANY).GetValue(sc);

        // Mean brightness of a render texture; also saved as a PNG for a human look.
        static float Snapshot(RenderTexture rt, string file)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            float sum = 0f; int n = 0;
            var px = tex.GetPixels32();
            for (int i = 0; i < px.Length; i += 97) { sum += (px[i].r + px[i].g + px[i].b) / 765f; n++; }
            File.WriteAllBytes(file, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            return n > 0 ? sum / n : 0f;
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
                        sc = Object.FindAnyObjectByType<MenuShowcase>();
                        if (sc == null) { if (InStage > 10) Finish("no MenuShowcase in the menu"); return; }
                        Check(sc.Count >= 8, "clips loaded: " + sc.Count);
                        Check(sc.Current.clip != null, "video mode (not the still pictures)");
                        Next(); break;
                    case 1:
                    {
                        if (InStage < 2) return;
                        var vp = Field<VideoPlayer>("backVp");
                        Check(vp != null && vp.isPlaying, "the first clip plays");
                        firstFrame = vp != null ? vp.frame : -1;
                        firstClip = vp != null ? vp.clip : null;
                        slides = Field<int>("index");
                        float lum = Snapshot(vp.targetTexture, "Temp/MenuVideoCheck_0.png");
                        Check(lum > 0.08f, "picture is not black (mean " + lum.ToString("0.00") + ")");
                        Next(); break;
                    }
                    case 2:
                    {
                        if (InStage < 1) return;
                        var vp = Field<VideoPlayer>("backVp");
                        Check(vp.frame > firstFrame + 10, $"frames advance ({firstFrame} -> {vp.frame})");
                        Next(); break;
                    }
                    case 3:
                    {
                        // a clip lasts ~6 s: by now the next one has faded in
                        if (Field<int>("index") == slides) { if (InStage > 12) Finish("the next clip never came"); return; }
                        if (Field<bool>("fading")) return;
                        var vp = Field<VideoPlayer>("backVp");
                        Check(vp.isPlaying && vp.clip != firstClip, "the next clip plays after the cross-fade: " + (vp.clip != null ? vp.clip.name : "none"));
                        Next(); break;
                    }
                    case 4:
                    {
                        if (InStage < 0.7) return;
                        var vp = Field<VideoPlayer>("backVp");
                        float lum = Snapshot(vp.targetTexture, "Temp/MenuVideoCheck_1.png");
                        Check(lum > 0.08f, "second clip picture is not black (mean " + lum.ToString("0.00") + ")");
                        var front = Field<UnityEngine.UI.RawImage>("front");
                        Check(front.color.a < 0.01f, "the idle front layer is hidden");
                        Finish();
                        break;
                    }
                }
            }
            catch (System.Exception e) { Finish("exception: " + e); }
        }
    }
}
#endif
