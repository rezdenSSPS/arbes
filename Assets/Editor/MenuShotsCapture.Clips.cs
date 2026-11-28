#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Media;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace AirsoftFPS.Editor
{
    // Video mode of MenuShotsCapture (-shotVideo 1): instead of three pictures, records short clips of the
    // same match for the menu background (MenuShowcase plays them):
    //   even n  over the shoulder of a fighting bot, the camera following it with a little hand-held sway
    //   odd n   a slow orbit around a fighting bot, looking past it at the enemy
    // While a clip records, the game runs on a fixed 30 fps clock (Time.captureFramerate), so the clip is
    // smooth however long a frame takes to render. Only then: the match timers (rounds) run on the network
    // clock, which keeps real time, so between clips the game runs in real time too. Saved as Assets/Resources/MenuClips/m<map>_g<mode>_<n>.mp4 (H.264, no audio).
    public static partial class MenuShotsCapture
    {
        const string CLIP_DIR = "Assets/Resources/MenuClips";
        const int CLIP_FPS = 30, CW = 1280, CH = 720, CSS = 2;
        const float CLIP_LEN = 6f;
        static readonly float[] CLIP_AT = { 8f, 17f };   // game seconds after the go

        static bool video;
        static int clipN, recFrames, lastFrame = -1;
        static MediaEncoder enc;
        static string encTemp, encPath;
        static Camera ccam;
        static RenderTexture cBig, cSmall;
        static Texture2D cFrame;
        static Health cA, cB;
        static Vector3 aEye, aim, smDir, camVel, camPos;
        static Quaternion camRot;
        static float side, orbitAng, noiseSeed;
        static bool aGone;   // the filmed bot died: the camera stays where it is (no jump to its respawn)

        static void TickClips(MatchNet mn)
        {
            if (Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            UpdateFiring();
            double t = Time.timeAsDouble - liveAt;
            if (enc == null)
            {
                if (clipN >= CLIP_AT.Length) { Finish("done " + clipN + " clips"); return; }
                if (t < CLIP_AT[clipN]) return;
                if (!StartClip(mn, clipN, t > CLIP_AT[clipN] + 3f) && t > CLIP_AT[clipN] + 35f)
                {
                    var why = new System.Text.StringBuilder();
                    foreach (var f in Bots()) why.Append(f.h.name).Append('=').Append(f.brain.DebugState).Append("; ");
                    Debug.Log("[Airsoft] Menu clip " + clipN + ": no fight worth filming, skipped (t " + t.ToString("0") + ", "
                              + (ObjectiveMode.Active is RoundMode rm ? "round " + rm.Round + " " + rm.RoundStage : "no rounds") + "; " + why + ")");
                    clipN++;
                }
                return;
            }
            StepCamera(mn, Time.deltaTime);
            RenderFrame();
            if (++recFrames >= CLIP_LEN * CLIP_FPS) { StopClip(); clipN++; }
        }

        static bool StartClip(MatchNet mn, int n, bool anyFight)
        {
            if (!FindFight(mn, anyFight, out var a, out var b)) return false;
            cA = a.h; cB = b.h; aGone = false;
            aEye = a.eye;
            aim = b.h.transform.position + Vector3.up * 1.25f;
            smDir = Flat(aim - aEye);
            noiseSeed = Random.value * 100f;
            camVel = Vector3.zero;
            orbitAng = 0f;
            // the side of the bot that has room for the camera
            bool clear = false;
            foreach (float s in new[] { 1f, -1f })
            {
                side = s;
                orbitAng = n % 2 == 1 ? 28f * s : 0f;
                Vector3 p = Desired(n);
                if (Blocked(aEye + Vector3.up * 0.15f, p, out _) || !Sees(p, cB)) continue;
                clear = true; break;
            }
            if (!clear) return false;
            camPos = Desired(n);
            camRot = Quaternion.LookRotation(LookAt(n) - camPos);

            var pcam = Me().GetComponent<FPSController>().playerCamera;
            var go = new GameObject("MenuClipCam");
            ccam = go.AddComponent<Camera>();
            ccam.CopyFrom(pcam);
            ccam.fieldOfView = n % 2 == 0 ? 46f : 54f;
            var urp = go.AddComponent<UniversalAdditionalCameraData>();
            urp.renderPostProcessing = true;
            urp.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            go.transform.SetPositionAndRotation(camPos, camRot);
            if (cBig == null)
            {
                cBig = new RenderTexture(CW * CSS, CH * CSS, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
                cSmall = new RenderTexture(CW, CH, 0, RenderTextureFormat.ARGB32);
                cFrame = new Texture2D(CW, CH, TextureFormat.RGBA32, false);
            }

            var h264 = new H264EncoderAttributes { gopSize = 30, numConsecutiveBFrames = 2, profile = VideoEncodingProfile.H264High };
            var attr = new VideoTrackEncoderAttributes(h264)
            {
                frameRate = new MediaRational(CLIP_FPS), width = CW, height = CH, includeAlpha = false,
                bitRateMode = VideoBitrateMode.Medium, targetBitRate = 3_000_000,
            };
            encPath = $"{CLIP_DIR}/m{mapIndex}_g{(int)mode}_{n}.mp4";
            encTemp = Path.Combine(Path.GetTempPath(), $"menuclip_m{mapIndex}_g{(int)mode}_{n}.mp4");
            if (File.Exists(encTemp)) File.Delete(encTemp);
            enc = new MediaEncoder(encTemp, attr);
            recFrames = 0;
            Time.captureFramerate = CLIP_FPS;
            Debug.Log($"[Airsoft] Menu clip {n}: filming {cA.name} vs {cB.name}");
            return true;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.forward; }

        // Where the camera wants to be this frame.
        static Vector3 Desired(int n)
        {
            Vector3 right = Vector3.Cross(Vector3.up, smDir);
            if (n % 2 == 0)
                return aEye - smDir * 2.0f + right * (0.85f * side) + Vector3.up * 0.12f;
            Vector3 back = Quaternion.Euler(0f, orbitAng, 0f) * -smDir;
            return aEye + back * 3.6f + Vector3.up * 1.15f;
        }

        static Vector3 LookAt(int n) => Vector3.Lerp(aEye, aim, n % 2 == 0 ? 0.8f : 0.5f);

        static bool Blocked(Vector3 from, Vector3 to, out float dist)
        {
            Vector3 off = to - from;
            dist = off.magnitude;
            if (Physics.SphereCast(from, 0.25f, off.normalized, out RaycastHit hit, off.magnitude, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<Health>() == null)
            { dist = Mathf.Max(0.3f, hit.distance - 0.1f); return true; }
            return false;
        }

        static void StepCamera(MatchNet mn, float dt)
        {
            int n = clipN;
            // the filmed bot: follow it while it lives; its target: a new enemy in sight once that one is down
            if (cA == null || cA.isDead.Value) aGone = true;
            if (!aGone) aEye = cA.transform.position + Vector3.up * 1.6f;
            if (cB == null || cB.isDead.Value || cB.IsOut)
            {
                Health best = null; float bd = 40f;
                foreach (var f in Bots())
                {
                    if (cA == null || f.h == cA || !Enemies(mn, cA, f.h)) continue;
                    float d = Vector3.Distance(aEye, f.eye);
                    if (d < bd && Sees(aEye, f.h)) { bd = d; best = f.h; }
                }
                if (best != null) cB = best;
            }
            if (cB != null && !cB.isDead.Value) aim = Vector3.Lerp(aim, cB.transform.position + Vector3.up * 1.25f, 1f - Mathf.Exp(-dt * 3f));
            smDir = Vector3.Slerp(smDir, Flat(aim - aEye), 1f - Mathf.Exp(-dt * 1.5f));
            if (n % 2 == 1) orbitAng -= side * 7.5f * dt;

            Vector3 want = Desired(n);
            Vector3 from = aEye + Vector3.up * 0.15f;
            if (Blocked(from, want, out float dist)) want = from + (want - from).normalized * dist;
            camPos = Vector3.SmoothDamp(camPos, want, ref camVel, n % 2 == 0 ? 0.22f : 0.4f, Mathf.Infinity, dt);
            var look = Quaternion.LookRotation(LookAt(n) - camPos);
            camRot = Quaternion.Slerp(camRot, look, 1f - Mathf.Exp(-dt * (n % 2 == 0 ? 5f : 3f)));
            // a little hand-held sway
            float tt = Time.time * 0.6f + noiseSeed;
            var sway = Quaternion.Euler((Mathf.PerlinNoise(tt, 0.3f) - 0.5f) * 1.1f, (Mathf.PerlinNoise(0.7f, tt) - 0.5f) * 1.1f, 0f);
            ccam.transform.SetPositionAndRotation(camPos, camRot * sway);
        }

        static void RenderFrame()
        {
            var prev = ccam.targetTexture;
            ccam.targetTexture = cBig;
            ccam.Render();
            ccam.targetTexture = prev;
            Graphics.Blit(cBig, cSmall);
            RenderTexture.active = cSmall;
            cFrame.ReadPixels(new Rect(0, 0, CW, CH), 0, 0);
            cFrame.Apply();
            RenderTexture.active = null;
            enc.AddFrame(cFrame);
        }

        static void StopClip()
        {
            Time.captureFramerate = 0;
            if (enc == null) return;
            enc.Dispose();
            enc = null;
            if (ccam != null) Object.Destroy(ccam.gameObject);
            ccam = null;
            if (File.Exists(encPath)) File.Delete(encPath);
            File.Move(encTemp, encPath);
            Debug.Log($"[Airsoft] Menu clip {encPath} ({recFrames} frames, {new FileInfo(encPath).Length / 1024} KB)");
        }
    }
}
#endif
