using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using static AirsoftFPS.UIKit;

namespace AirsoftFPS
{
    // Menu / lobby background: short video clips of real matches with bots (Resources/MenuClips, recorded
    // by the editor tool MenuShotsCapture in video mode: over a bot's shoulder, a slow orbit around a fight),
    // cross-faded one into the next with a gentle zoom. Without clips it falls back to a slideshow of still
    // frames (Resources/MenuShots) with slow pan-and-zoom. Each file name says the map and mode
    // (m<map>_g<mode>_<n>), so the menu can label what is on screen. Nothing to show = Create returns null.
    public class MenuShowcase : MonoBehaviour
    {
        const float SLIDE = 6.5f;   // seconds per picture
        const float FADE = 1.3f;    // cross-fade

        const int VW = 1280, VH = 720;   // video render textures (the clips' size)

        public struct Slide { public Texture2D tex; public VideoClip clip; public int map; public MatchNet.GameModeType mode; }

        // The picture on screen changed (map, mode): the menu updates its labels.
        public event Action<Slide> OnSlide;
        public Slide Current => slides.Count > 0 ? slides[order[index % order.Count]] : default;
        public int Count => slides.Count;

        static List<Slide> s_slides;
        readonly List<Slide> slides = new List<Slide>();
        readonly List<int> order = new List<int>();
        RawImage back, front;
        VideoPlayer backVp, frontVp;   // video mode: the player that draws into back / front
        bool preparing;
        RectTransform area;
        int index;
        float shownAt;
        Vector4 backPan, frontPan;   // (start x, start y, end x, end y) uv offsets, as fractions of the free room
        float backZoom, frontZoom;
        bool fading;
        float fadeFrom;   // age of the slide when its fade began

        bool IsVideo => slides.Count > 0 && slides[0].clip != null;

        // m<map>_g<mode>_<n>
        static bool ParseName(string name, out int map, out int mode)
        {
            var parts = name.Split('_');
            map = mode = 0;
            return parts.Length >= 2 && int.TryParse(parts[0].TrimStart('m'), out map) && int.TryParse(parts[1].TrimStart('g'), out mode);
        }

        static List<Slide> Load()
        {
            if (s_slides != null) return s_slides;
            s_slides = new List<Slide>();
            foreach (var c in Resources.LoadAll<VideoClip>("MenuClips"))
                if (ParseName(c.name, out int map, out int mode) && c.length > 2.5)
                    s_slides.Add(new Slide { clip = c, map = map, mode = (MatchNet.GameModeType)mode });
            if (s_slides.Count > 0) return s_slides;
            foreach (var t in Resources.LoadAll<Texture2D>("MenuShots"))
            {
                if (!ParseName(t.name, out int map, out int mode)) continue;
                t.wrapMode = TextureWrapMode.Clamp;
                s_slides.Add(new Slide { tex = t, map = map, mode = (MatchNet.GameModeType)mode });
            }
            return s_slides;
        }

        // Fills `parent` with the slideshow. dim: 0 = full colour (main menu art), up to 1 = hidden under
        // the ground colour (lobby: the pictures only breathe behind the panels).
        public static MenuShowcase Create(RectTransform parent, float dim, bool edgeFades)
        {
            var list = Load();
            if (list.Count == 0) return null;
            var root = Rect(parent, "Showcase").Fill();
            var sc = root.gameObject.AddComponent<MenuShowcase>();
            sc.area = root;
            sc.slides.AddRange(list);
            for (int i = 0; i < list.Count; i++) sc.order.Add(i);
            // shuffle, but never two pictures of the same match in a row
            for (int i = sc.order.Count - 1; i > 0; i--) { int j = UnityEngine.Random.Range(0, i + 1); (sc.order[i], sc.order[j]) = (sc.order[j], sc.order[i]); }
            for (int i = 1; i < sc.order.Count; i++)
                if (SameMatch(list[sc.order[i]], list[sc.order[i - 1]]))
                    for (int k = i + 1; k < sc.order.Count; k++)
                        if (!SameMatch(list[sc.order[k]], list[sc.order[i - 1]])) { (sc.order[i], sc.order[k]) = (sc.order[k], sc.order[i]); break; }

            sc.back = Raw(root, "Back");
            sc.front = Raw(root, "Front");
            if (sc.IsVideo)
            {
                sc.backVp = Player(sc.back);
                sc.frontVp = Player(sc.front);
            }
            if (dim > 0f) Box(root, "Dim", A(Ground, dim)).rectTransform.Fill();
            if (edgeFades)
            {
                // into the dark menu panel on the left, and darker at the bottom for the labels
                var l = Gradient(root, "FadeLeft", true, A(Ground, 0.95f), A(Ground, 0f));
                l.rectTransform.anchorMin = Vector2.zero; l.rectTransform.anchorMax = new Vector2(0.38f, 1f);
                l.rectTransform.offsetMin = l.rectTransform.offsetMax = Vector2.zero;
                var b = Gradient(root, "FadeBottom", false, A(Ground, 0.85f), A(Ground, 0f));
                b.rectTransform.anchorMin = Vector2.zero; b.rectTransform.anchorMax = new Vector2(1f, 0.32f);
                b.rectTransform.offsetMin = b.rectTransform.offsetMax = Vector2.zero;
                var t = Gradient(root, "FadeTop", false, A(Ground, 0f), A(Ground, 0.45f));
                t.rectTransform.anchorMin = new Vector2(0f, 0.8f); t.rectTransform.anchorMax = Vector2.one;
                t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;
            }
            sc.index = 0;
            if (sc.IsVideo) sc.Play(sc.backVp, sc.Current.clip);
            sc.Show(sc.back, ref sc.backPan, ref sc.backZoom, sc.Current.tex);
            sc.front.color = new Color(1, 1, 1, 0);
            sc.shownAt = Time.unscaledTime;
            return sc;
        }

        static bool SameMatch(Slide a, Slide b) => a.map == b.map && a.mode == b.mode;

        static RawImage Raw(Transform parent, string name)
        {
            var img = Rect(parent, name).Fill().gameObject.AddComponent<RawImage>();
            img.raycastTarget = false;
            return img;
        }

        // A two-colour ramp (from -> to): horizontal = left to right, otherwise bottom to top.
        // A muted, looping video player drawing into its own render texture, shown by img.
        static VideoPlayer Player(RawImage img)
        {
            var vp = img.gameObject.AddComponent<VideoPlayer>();
            vp.playOnAwake = false;
            vp.isLooping = true;   // a late cross-fade shows the clip again, never a frozen or black frame
            vp.audioOutputMode = VideoAudioOutputMode.None;
            vp.skipOnDrop = true;
            vp.waitForFirstFrame = true;
            vp.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;   // the pause menu sets timeScale 0
            vp.renderMode = VideoRenderMode.RenderTexture;
            vp.targetTexture = new RenderTexture(VW, VH, 0, RenderTextureFormat.ARGB32) { name = "MenuClip", wrapMode = TextureWrapMode.Clamp };
            img.texture = vp.targetTexture;
            return vp;
        }

        void Play(VideoPlayer vp, VideoClip clip)
        {
            if (vp.clip != clip) vp.clip = clip;
            vp.time = 0;
            vp.Play();
        }

        // Seconds a slide stays before the next one fades in (a clip: until its end, the fade included).
        float SlideTime => IsVideo ? Mathf.Max(2f, (float)Current.clip.length - FADE - 0.15f) : SLIDE;
        Slide Next => slides[order[(index + 1) % order.Count]];

        void OnDestroy()
        {
            foreach (var vp in new[] { backVp, frontVp })
                if (vp != null && vp.targetTexture != null) { vp.targetTexture.Release(); Destroy(vp.targetTexture); }
        }

        static RawImage Gradient(Transform parent, string name, bool horizontal, Color from, Color to)
        {
            var img = Rect(parent, name).gameObject.AddComponent<RawImage>();
            img.raycastTarget = false;
            const int n = 64;
            var tex = new Texture2D(horizontal ? n : 1, horizontal ? 1 : n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int i = 0; i < n; i++)
            {
                float u = i / (n - 1f);
                var c = Color.Lerp(from, to, u * u * (3f - 2f * u));
                if (horizontal) tex.SetPixel(i, 0, c); else tex.SetPixel(0, i, c);
            }
            tex.Apply();
            img.texture = tex;
            return img;
        }

        void Show(RawImage img, ref Vector4 pan, ref float zoom, Texture2D tex)
        {
            if (!IsVideo) img.texture = tex;
            img.color = Color.white;
            // video moves by itself: only a slow, slight push-in
            zoom = IsVideo ? UnityEngine.Random.Range(1.01f, 1.04f) : UnityEngine.Random.Range(1.05f, 1.12f);
            // drift from one side to the other (random direction), a little vertical too
            float sx = UnityEngine.Random.value < 0.5f ? 0.15f : 0.85f;
            float sy = UnityEngine.Random.Range(0.35f, 0.65f);
            pan = new Vector4(sx, sy, 1f - sx, UnityEngine.Random.Range(0.35f, 0.65f));
            OnSlide?.Invoke(Current);
        }

        // "Cover" the area with the picture, zoomed in by zoom (growing over the slide) and panned.
        void Frame(RawImage img, Vector4 pan, float zoom, float u)
        {
            if (img.texture == null) return;
            var r = area.rect;
            if (r.width < 1f || r.height < 1f) return;
            float aArea = r.width / r.height, aTex = img.texture.width / (float)img.texture.height;
            float w = 1f, h = 1f;
            if (aArea < aTex) w = aArea / aTex; else h = aTex / aArea;
            float z = zoom * (1f + (IsVideo ? 0.03f : 0.06f) * u);
            w /= z; h /= z;
            float e = u * u * (3f - 2f * u) * 0.6f + u * 0.4f;
            float px = Mathf.Lerp(pan.x, pan.z, e), py = Mathf.Lerp(pan.y, pan.w, e);
            img.uvRect = new Rect((1f - w) * px, (1f - h) * py, w, h);
        }

        void Update()
        {
            if (slides.Count == 0) return;
            float slide = SlideTime;
            float age = Time.unscaledTime - shownAt;
            float u = Mathf.Clamp01(age / (slide + FADE));
            Frame(back, backPan, backZoom, u);

            if (slides.Count < 2) return;
            bool video = IsVideo;
            // video: load the next clip a second ahead, so it is decoding when its fade starts
            if (video && !fading && !preparing && age >= slide - 1f)
            {
                preparing = true;
                frontVp.clip = Next.clip;
                frontVp.Prepare();
            }
            if (!fading && age >= slide && (!video || frontVp.isPrepared || age >= slide + 2f))
            {
                fading = true;
                index++;
                if (video) Play(frontVp, Current.clip);
                Show(front, ref frontPan, ref frontZoom, Current.tex);
                front.color = new Color(1, 1, 1, 0);
                fadeFrom = age;
            }
            if (fading)
            {
                float f = Mathf.Clamp01((age - fadeFrom) / FADE);
                front.color = new Color(1, 1, 1, f * f * (3f - 2f * f));
                Frame(front, frontPan, frontZoom, Mathf.Clamp01((age - fadeFrom) / (slide + FADE)));
                if (f >= 1f)
                {
                    // the front picture becomes the back one; its pan keeps going from where it is
                    (back, front) = (front, back);
                    (backVp, frontVp) = (frontVp, backVp);
                    (backPan, frontPan) = (frontPan, backPan);
                    (backZoom, frontZoom) = (frontZoom, backZoom);
                    back.transform.SetSiblingIndex(0);
                    front.color = new Color(1, 1, 1, 0);
                    if (frontVp != null) frontVp.Stop();
                    shownAt = Time.unscaledTime - FADE;
                    fading = preparing = false;
                }
            }
        }
    }
}
