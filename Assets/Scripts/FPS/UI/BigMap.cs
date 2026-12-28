using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;
using static AirsoftFPS.UIKit;

namespace AirsoftFPS
{
    // Full-screen map on M (press again, or Esc / pause, to close). The same top-down shot of the arena
    // as the minimap (Minimap.ArenaTexture), always north-up: you (an arrow the way you face), your
    // teammates (dots, as on the minimap: nobody in FFA) and the mode's objectives (control points, flags,
    // bomb sites, the planted bomb) from ObjectiveMode.MapMarkers. You keep moving while it is open.
    public class BigMap : MonoBehaviour
    {
        const float MapPx = 600f;   // on-screen size of the arena (ArenaHalf * 2 metres)
        const float Ppm = MapPx / (Minimap.ArenaHalf * 2f);
        const float Edge = MapPx * 0.5f - 6f;

        public static bool IsOpen { get; private set; }

        GameObject panel;
        RawImage map;
        RectTransform arrow, dotLayer, markerLayer;
        TextMeshProUGUI title, modeText;
        GameObject mateRow, objRow;
        float scanTimer;
        readonly List<FPSController> players = new List<FPSController>();
        readonly List<Health> bots = new List<Health>();
        readonly List<Image> dots = new List<Image>();
        readonly List<(Image bg, TextMeshProUGUI letter)> markers = new List<(Image, TextMeshProUGUI)>();
        readonly List<ObjectiveMode.MapMarker> markerData = new List<ObjectiveMode.MapMarker>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => IsOpen = false;

        public static BigMap Create(Transform hudRoot)
        {
            var holder = Rect(hudRoot, "BigMap").Fill();
            // its own sorting layer: over every HUD widget (objective widgets, kill feed, ...) but under
            // the pause / results screens, which hide the HUD anyway
            var c = holder.gameObject.AddComponent<Canvas>();
            c.overrideSorting = true;
            c.sortingOrder = 40;
            var bm = holder.gameObject.AddComponent<BigMap>();
            bm.Build(holder);
            return bm;
        }

        void Build(RectTransform holder)
        {
            panel = Rect(holder, "Panel").Fill().gameObject;
            Box(panel.transform, "Scrim", Scrim(0.82f)).rectTransform.Fill();

            var frame = Card(panel.transform, "Map", Hex("#20251C"), LineStrong, 1.5f);
            frame.rectTransform.At(0.5f, 0.5f, 0, -14, MapPx + 4, MapPx + 4);
            var clip = Rect(frame.transform, "Clip").Fill(2, 2, 2, 2);
            clip.gameObject.AddComponent<RectMask2D>();
            map = new GameObject("Arena", typeof(RectTransform)).AddComponent<RawImage>();
            map.transform.SetParent(clip, false);
            map.raycastTarget = false;
            map.color = new Color(0.86f, 0.88f, 0.84f, 1f);
            map.rectTransform.Fill();
            markerLayer = Rect(clip, "Objectives").Fill();
            dotLayer = Rect(clip, "Mates").Fill();

            arrow = Rect(clip, "You").At(0.5f, 0.5f, 0, 0, 30, 30);
            UIPoly.Create(arrow, "Outline", A(Ground, 0.9f),
                new Vector2(15, 0), new Vector2(29, 29), new Vector2(15, 22), new Vector2(1, 29)).At(0.5f, 0.5f, 0, 0, 30, 30);
            UIPoly.Create(arrow, "Arrow", Accent,
                new Vector2(15, 4), new Vector2(25, 25), new Vector2(15, 19), new Vector2(5, 25)).At(0.5f, 0.5f, 0, 0, 30, 30);

            // north mark on the top edge
            var n = Box(frame.transform, "North", A(Ground, 0.92f));
            n.sprite = DiscSprite;
            n.rectTransform.At(0.5f, 1f, 0, 0, 24, 24);
            Label(n.transform, "N", F.BodyBold, 12, Accent, TextAlignmentOptions.Center).rectTransform.Fill();

            // the side column: map, mode, legend, how to close
            var side = VCol(panel.transform, "Info", 6, TextAnchor.UpperLeft);
            side.GetComponent<RectTransform>().At(0.5f, 0.5f, MapPx * 0.5f + 40 + 120, 40, 240, 300);
            title = Label(side.transform, "", F.CondBlack, 34, Fg, TextAlignmentOptions.MidlineLeft, 0.02f);
            title.LE(-1, 36);
            modeText = Label(side.transform, "", F.BodyBold, 12, Accent, TextAlignmentOptions.MidlineLeft, 0.16f);
            modeText.LE(-1, 16);
            Spacer(side.transform, -1, 14, 0);
            LegendRow(side.transform, "YOU", r => UIPoly.Create(r, "Arrow", Accent,
                new Vector2(9, 1), new Vector2(16, 16), new Vector2(9, 12), new Vector2(2, 16)).At(0.5f, 0.5f, 0, 0, 18, 18));
            mateRow = LegendRow(side.transform, "TEAMMATES", r =>
            {
                var d = Box(r, "Dot", Fg); d.sprite = DiscSprite; d.rectTransform.At(0.5f, 0.5f, 0, 0, 12, 12);
            });
            objRow = LegendRow(side.transform, "OBJECTIVES", r =>
            {
                var d = Box(r, "Disc", Accent); d.sprite = DiscSprite; d.rectTransform.At(0.5f, 0.5f, 0, 0, 18, 18);
            });
            Spacer(side.transform, -1, 14, 0);
            var keys = HRow(side.transform, "Close", 8, TextAnchor.MiddleLeft);
            keys.LE(-1, 22);
            KeyCap(keys.transform, "M", 11, Fg, LineStrong);
            Label(keys.transform, "CLOSE", F.BodyBold, 11, Muted, TextAlignmentOptions.MidlineLeft, 0.14f).LE(80, 22);
            panel.SetActive(false);
        }

        void OnDisable()
        {
            // pause / results / killcam hide the HUD: the map closes with it
            IsOpen = false;
            if (panel != null) panel.SetActive(false);
        }

        void Update()
        {
            var nm = NetworkManager.Singleton;
            var me = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
            var kb = Keyboard.current;
            if (kb != null && kb.mKey.wasPressedThisFrame && !HUDManager.InputBlocked && me != null) IsOpen = !IsOpen;
            if (me == null || Minimap.ArenaTexture == null) IsOpen = false;
            if (panel.activeSelf != IsOpen) panel.SetActive(IsOpen);
            if (!IsOpen) return;

            map.texture = Minimap.ArenaTexture;
            var mn = MatchNet.Instance;
            var mode = mn != null ? mn.Mode : MatchNet.GameModeType.Coop;
            title.text = MapCatalog.NameOf(MapCatalog.IndexOfScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name)).ToUpperInvariant();
            modeText.text = ModeName(mode).ToUpperInvariant();
            mateRow.SetActive(MatchNet.IsTeamMode(mode) || mode == MatchNet.GameModeType.Coop);

            Vector3 p = me.transform.position;
            arrow.anchoredPosition = Clamp(ToMap(p));
            arrow.localRotation = Quaternion.Euler(0, 0, -me.transform.eulerAngles.y);
            UpdateMates(nm, me, mn, mode);
            UpdateObjectives();
        }

        static GameObject LegendRow(Transform parent, string text, System.Action<RectTransform> icon)
        {
            var row = HRow(parent, "Legend", 10, TextAnchor.MiddleLeft);
            row.LE(-1, 22);
            icon(Rect(row.transform, "Icon").LE(22, 22));
            Label(row.transform, text, F.BodyBold, 12, TextSoft, TextAlignmentOptions.MidlineLeft, 0.12f).LE(180, 22);
            return row.gameObject;
        }

        static Vector2 ToMap(Vector3 w) => new Vector2(w.x, w.z) * Ppm;
        static Vector2 Clamp(Vector2 v) => new Vector2(Mathf.Clamp(v.x, -Edge, Edge), Mathf.Clamp(v.y, -Edge, Edge));

        void UpdateMates(NetworkManager nm, NetworkObject me, MatchNet mn, MatchNet.GameModeType mode)
        {
            scanTimer -= Time.unscaledDeltaTime;
            if (scanTimer <= 0f)
            {
                scanTimer = 0.5f;
                players.Clear();
                players.AddRange(FindObjectsByType<FPSController>());
                bots.Clear();
                foreach (var bh in FindObjectsByType<Health>())
                    if (bh.IsSpawned && bh.IsBot) bots.Add(bh);
            }
            bool team = MatchNet.IsTeamMode(mode);
            int myTeam = mn != null ? mn.TeamOf(me.OwnerClientId) : 0;
            int used = 0;
            foreach (var pl in players)
            {
                if (pl == null || pl.NetworkObject == me || !pl.IsSpawned) continue;
                int t = 0;
                if (team)
                {
                    t = mn.TeamOf(pl.OwnerClientId);
                    if (t == 0 || t != myTeam) continue;
                }
                else if (mode != MatchNet.GameModeType.Coop) continue;
                var h = pl.GetComponent<Health>();
                if (h != null && h.isDead.Value) continue;
                Place(used++, pl.transform.position, t != 0 ? TeamColor(t) : Fg);
            }
            if (team)
                foreach (var b in bots)
                {
                    if (b == null || !b.IsSpawned || b.isDead.Value) continue;
                    int t = mn.TeamOf(b.MatchId);
                    if (t == 0 || t != myTeam) continue;
                    Place(used++, b.transform.position, TeamColor(t));
                }
            for (int i = 0; i < dots.Count; i++) dots[i].gameObject.SetActive(i < used);
        }

        void Place(int i, Vector3 world, Color c)
        {
            while (dots.Count <= i)
            {
                var outer = Box(dotLayer, "Mate", A(Ground, 0.9f));
                outer.sprite = DiscSprite;
                outer.rectTransform.At(0.5f, 0.5f, 0, 0, 16, 16);
                var inner = Box(outer.transform, "Fill", Fg);
                inner.sprite = DiscSprite;
                inner.rectTransform.Fill(3, 3, 3, 3);
                dots.Add(outer);
            }
            var d = dots[i];
            d.rectTransform.anchoredPosition = Clamp(ToMap(world));
            d.transform.GetChild(0).GetComponent<Image>().color = c;
        }

        void UpdateObjectives()
        {
            markerData.Clear();
            ObjectiveMode.Active?.MapMarkers(markerData);
            for (int i = 0; i < markerData.Count; i++)
            {
                while (markers.Count <= i)
                {
                    var bg = Box(markerLayer, "Objective", Fg);
                    bg.sprite = DiscSprite;
                    bg.rectTransform.At(0.5f, 0.5f, 0, 0, 30, 30);
                    var ring = Box(bg.transform, "Ring", A(Ground, 0.9f));
                    ring.sprite = RingSprite;
                    ring.rectTransform.Fill(-2, -2, -2, -2);
                    var l = Label(bg.transform, "", F.CondBlack, 17, Ground, TextAlignmentOptions.Center);
                    l.rectTransform.Fill();
                    markers.Add((bg, l));
                }
                var m = markerData[i];
                var v = markers[i];
                v.bg.color = m.color;
                v.letter.text = m.letter;
                v.letter.color = m.color.grayscale > 0.55f ? Ground : Fg;
                v.bg.rectTransform.anchoredPosition = Clamp(ToMap(m.pos));
                float s = m.pulse && Mathf.Repeat(Time.unscaledTime, 0.8f) < 0.4f ? 1.18f : 1f;
                v.bg.rectTransform.localScale = new Vector3(s, s, 1f);
            }
            for (int i = 0; i < markers.Count; i++) markers[i].bg.gameObject.SetActive(i < markerData.Count);
            objRow.SetActive(markerData.Count > 0);
        }
    }
}
