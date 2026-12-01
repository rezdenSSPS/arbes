using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using static AirsoftFPS.UIKit;

namespace AirsoftFPS
{
    // TRAINING (MatchNet.Training.cs): the firing range in Town. Puts you at the west end of the main
    // street facing east and stands knock-down targets along it at 8-48 m (each with a distance sign;
    // a target that a car would hide moves sideways until you can see it). A BB that hits a target
    // (only your own BBs: BBProjectile reports them) knocks it flat for a moment. The panel on the left
    // walks you through the controls one step at a time and ticks each one off by itself.
    public class TrainingRange : MonoBehaviour
    {
        static readonly Vector3 LaneStart = new Vector3(-36f, 0f, 0.4f);   // Town: west end of the main street
        const float Yaw = 90f;                                          // facing east, down the street
        static readonly float[] Distances = { 8f, 13f, 19f, 26f, 35f, 48f };
        static readonly float[] Sides = { -2.2f, 1.8f, -0.8f, 2.6f, -1.6f, 0.6f };
        const float FAR = 24f;   // "a far target" for the aiming step

        static TrainingRange s_active;
        public static TrainingRange Active => s_active;

        class Target
        {
            public Transform pivot;
            public Collider col;
            public Renderer[] faces;
            public float distance;
            public float downUntil = -1f, fallT;
            public bool down;
        }

        struct Step { public string title, keys, how; }
        static readonly Step[] Steps =
        {
            new Step { title = "Move",               keys = "W A S D", how = "Walk a few steps in any direction." },
            new Step { title = "Sprint",             keys = "SHIFT",   how = "Hold Shift while moving. Sprint uses stamina." },
            new Step { title = "Jump and crouch",    keys = "SPACE · C", how = "Jump once, then crouch." },
            new Step { title = "Shoot",              keys = "LMB",     how = "Knock down 3 targets. BBs drop with distance and drift in the wind." },
            new Step { title = "Aim down sights",    keys = "RMB",     how = "Hold the right button and hit a target 25 m or more away." },
            new Step { title = "Reload",             keys = "R",       how = "Reload your replica." },
            new Step { title = "Smoke grenade",      keys = "G",       how = "Throw a smoke grenade down the range." },
            new Step { title = "Big map",            keys = "M",       how = "Open the full-screen map, then close it with M." },
        };

        readonly List<Target> targets = new List<Target>();
        int step, hits, farHits;
        float bestHit;
        Vector3 startPos;
        float sprintTime;
        bool jumped, crouched, reloaded, smoked, mapped;
        int smokeAtStart = -1;
        float stepDoneAt = -1f;

        // UI
        GameObject canvasGo;
        TextMeshProUGUI stepTitle, stepKeys, stepHow, counter, stats;
        readonly List<(TextMeshProUGUI label, Image tick)> list = new List<(TextMeshProUGUI, Image)>();

        Transform Me()
        {
            var nm = NetworkManager.Singleton;
            return nm != null && nm.LocalClient != null && nm.LocalClient.PlayerObject != null ? nm.LocalClient.PlayerObject.transform : null;
        }

        void Awake()
        {
            s_active = this;
            var me = Me();
            Vector3 pos = GroundAt(LaneStart);
            var fps = me != null ? me.GetComponent<FPSController>() : null;
            if (fps != null) fps.Teleport(pos + Vector3.up * 0.05f, Yaw);
            startPos = pos;
            BuildTargets(pos);
            BuildUi();
            var wc = me != null ? me.GetComponent<WeaponController>() : null;
            smokeAtStart = wc != null ? wc.CurrentSmoke : -1;
        }

        void OnDestroy()
        {
            if (s_active == this) s_active = null;
            if (canvasGo != null) Destroy(canvasGo);
        }

        static Vector3 GroundAt(Vector3 p)
        {
            if (Physics.Raycast(new Vector3(p.x, 60f, p.z), Vector3.down, out var hit, 120f, ~0, QueryTriggerInteraction.Ignore))
                return hit.point;
            return new Vector3(p.x, 0f, p.z);
        }

        // ───────────────────────── targets ─────────────────────────
        void BuildTargets(Vector3 from)
        {
            Vector3 fwd = Quaternion.Euler(0f, Yaw, 0f) * Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 eye = from + Vector3.up * 1.6f;
            var white = AirsoftLook.MakeMat(Hex("#EDEAE2"), null, "RangeTarget");
            var orange = AirsoftLook.MakeMat(Hex("#F26B1D"), null, "RangeRing");
            var post = AirsoftLook.MakeMat(Hex("#2B2D30"), null, "RangePost");
            var sign = AirsoftLook.MakeMat(Hex("#1D1F1C"), null, "RangeSign");
            for (int i = 0; i < Distances.Length; i++)
            {
                // the first spot (from a list of sideways offsets) the shooter can see
                Vector3 spot = Vector3.zero;
                bool found = false;
                foreach (float extra in new[] { 0f, 1.5f, -1.5f, 3f, -3f, 4.5f, -4.5f })
                {
                    Vector3 p = GroundAt(from + fwd * Distances[i] + right * (Sides[i] + extra));
                    Vector3 c = p + Vector3.up * 1.2f;
                    if (Physics.Linecast(eye, c, out var hit, ~0, QueryTriggerInteraction.Ignore) && (hit.point - c).sqrMagnitude > 0.5f) continue;
                    spot = p; found = true; break;
                }
                if (!found) continue;
                targets.Add(BuildTarget(spot, fwd, Distances[i], white, orange, post, sign));
            }
        }

        Target BuildTarget(Vector3 at, Vector3 fwd, float dist, Material white, Material orange, Material postMat, Material signMat)
        {
            var root = new GameObject("Target " + dist + " m").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(at, Quaternion.LookRotation(-fwd));   // the face looks back at the shooter

            // a stand: two legs and a cross bar, the plate hinged on the bar
            Prim(PrimitiveType.Cube, root, new Vector3(-0.32f, 0.2f, -0.05f), new Vector3(0.06f, 0.4f, 0.06f), postMat);
            Prim(PrimitiveType.Cube, root, new Vector3(0.32f, 0.2f, -0.05f), new Vector3(0.06f, 0.4f, 0.06f), postMat);
            Prim(PrimitiveType.Cube, root, new Vector3(0f, 0.42f, -0.05f), new Vector3(0.72f, 0.05f, 0.06f), postMat);

            var pivot = new GameObject("Hinge").transform;
            pivot.SetParent(root, false);
            pivot.localPosition = new Vector3(0f, 0.44f, -0.02f);
            // the silhouette: body and head, with an orange centre ring on the chest
            var body = Prim(PrimitiveType.Cube, pivot, new Vector3(0f, 0.5f, 0f), new Vector3(0.56f, 0.95f, 0.03f), white);
            var head = Prim(PrimitiveType.Cube, pivot, new Vector3(0f, 1.15f, 0f), new Vector3(0.28f, 0.3f, 0.03f), white);
            var ring = Prim(PrimitiveType.Cylinder, pivot, new Vector3(0f, 0.62f, 0.02f), new Vector3(0.26f, 0.005f, 0.26f), orange);
            ring.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var dot = Prim(PrimitiveType.Cylinder, pivot, new Vector3(0f, 0.62f, 0.025f), new Vector3(0.1f, 0.005f, 0.1f), white);
            dot.localRotation = Quaternion.Euler(90f, 0f, 0f);
            foreach (var t in new[] { ring, dot }) Destroy(t.GetComponent<Collider>());
            Destroy(head.GetComponent<Collider>());
            // one box collider over the whole plate (body + head)
            var bc = body.GetComponent<BoxCollider>();
            bc.center = new Vector3(0f, 0.12f, 0f);
            bc.size = new Vector3(1f, 1.3f / 0.95f, 1f);

            // distance sign on the ground in front of the target
            var board = Prim(PrimitiveType.Cube, root, new Vector3(-0.75f, 0.18f, 0.25f), new Vector3(0.5f, 0.3f, 0.04f), signMat);
            Destroy(board.GetComponent<Collider>());
            var tGo = new GameObject("Distance");
            tGo.transform.SetParent(board.parent, false);
            tGo.transform.localPosition = new Vector3(-0.75f, 0.18f, 0.275f);
            tGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);   // readable from the shooter
            var tmp = tGo.AddComponent<TextMeshPro>();
            ApplyFont(tmp, F.CondBlack);
            tmp.text = Mathf.RoundToInt(dist) + " m";
            tmp.fontSize = 2.2f;
            tmp.color = Hex("#F2EEE4");
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.rectTransform.sizeDelta = new Vector2(0.5f, 0.3f);
            tmp.textWrappingMode = TextWrappingModes.NoWrap;

            return new Target
            {
                pivot = pivot, col = bc, distance = dist,
                faces = new[] { body.GetComponent<Renderer>(), head.GetComponent<Renderer>() },
            };
        }

        static Transform Prim(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Material m)
        {
            var go = GameObject.CreatePrimitive(type);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = m;
            return go.transform;
        }

        // BBProjectile: one of your BBs hit something. A standing target goes down.
        public static void ReportHit(RaycastHit hit) => s_active?.OnHit(hit);

        void OnHit(RaycastHit hit)
        {
            foreach (var t in targets)
            {
                if (t.down || hit.collider != t.col) continue;
                t.down = true;
                t.fallT = 0f;
                t.downUntil = Time.time + 1.8f;
                t.col.enabled = false;
                hits++;
                var me = Me();
                float d = me != null ? Vector3.Distance(me.position, t.pivot.position) : t.distance;
                bestHit = Mathf.Max(bestHit, d);
                var wc = me != null ? me.GetComponent<WeaponController>() : null;
                if (d >= FAR && wc != null && wc.IsAiming) farHits++;
                AirsoftAudio.Play2D("hitmarker", 0.7f, AirsoftAudio.Bus.Sfx, 0.02f, 0.03f);
                return;
            }
        }

        void AnimateTargets(float dt)
        {
            foreach (var t in targets)
            {
                if (t.down && Time.time >= t.downUntil) { t.down = false; t.fallT = 1f; }
                // down: fall back fast; up again: rise slower
                float want = t.down ? 1f : 0f;
                t.fallT = Mathf.MoveTowards(t.fallT, want, dt * (t.down ? 8f : 3f));
                float e = t.down ? 1f - (1f - t.fallT) * (1f - t.fallT) : t.fallT * t.fallT * (3f - 2f * t.fallT);
                t.pivot.localRotation = Quaternion.Euler(-84f * e, 0f, 0f);
                if (!t.down && t.fallT <= 0f && !t.col.enabled) t.col.enabled = true;
            }
        }

        // ───────────────────────── steps ─────────────────────────
        bool StepDone(int i, Transform me)
        {
            var fps = me.GetComponent<FPSController>();
            var wc = me.GetComponent<WeaponController>();
            switch (i)
            {
                case 0:
                    Vector3 d = me.position - startPos; d.y = 0f;
                    return d.magnitude > 3f;
                case 1:
                    return sprintTime > 1f;
                case 2:
                    return jumped && crouched;
                case 3:
                    return hits >= 3;
                case 4:
                    return farHits >= 1;
                case 5:
                    return reloaded;
                case 6:
                    return smoked;
                case 7:
                    return mapped && !BigMap.IsOpen;
            }
            return false;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            AnimateTargets(dt);
            var me = Me();
            if (me == null) return;
            var fps = me.GetComponent<FPSController>();
            var wc = me.GetComponent<WeaponController>();
            if (fps != null)
            {
                if (fps.IsSprinting && fps.GroundSpeed > 1f) sprintTime += dt;
                if (!fps.Grounded) jumped = true;
                if (fps.IsCrouching) crouched = true;
            }
            if (wc != null)
            {
                if (wc.IsReloading) reloaded = true;
                if (smokeAtStart < 0) smokeAtStart = wc.CurrentSmoke;
                if (wc.CurrentSmoke < smokeAtStart) smoked = true;
            }
            if (BigMap.IsOpen) mapped = true;

            // the current step: once done, it stays ticked for a moment before the next one comes up
            if (step < Steps.Length)
            {
                if (stepDoneAt < 0f && StepDone(step, me))
                {
                    stepDoneAt = Time.unscaledTime;
                    AirsoftAudio.Play2D("ui_ready", 0.8f, AirsoftAudio.Bus.Ui);
                }
                if (stepDoneAt >= 0f && Time.unscaledTime - stepDoneAt > 0.9f)
                {
                    step++;
                    stepDoneAt = -1f;
                }
            }
            RefreshUi();
        }

        public int StepIndex => step;
        public int Hits => hits;
        public int TargetCount => targets.Count;
        public static bool IsTargetCollider(Collider c) => s_active != null && s_active.targets.Exists(t => t.col == c);

        // ───────────────────────── UI ─────────────────────────
        void BuildUi()
        {
            var canvas = UIKit.Canvas("TrainingCanvas", 11);
            canvasGo = canvas.gameObject;
            var root = canvas.transform;
            var card = Card(root, "Training", Scrim(0.8f), Line, 1f);
            card.rectTransform.At(0f, 0.5f, 24, -48, 320, 356);
            var col = VCol(card.transform, "Col", 4);
            col.padding = new RectOffset(18, 18, 14, 14);
            col.GetComponent<RectTransform>().Fill();

            var head = Rect(col.transform, "Head").LE(-1, 16);
            Caption(head, "TRAINING", 12, Accent, 0.2f).rectTransform.Fill();
            counter = Label(head, "", F.MonoBold, 11, Muted, TextAlignmentOptions.MidlineRight);
            counter.rectTransform.Fill();

            stepTitle = Label(col.transform, "", F.CondBlack, 28, Fg);
            stepTitle.LE(-1, 30);
            var keyRow = HRow(col.transform, "Keys", 8, TextAnchor.MiddleLeft);
            keyRow.LE(-1, 22);
            stepKeys = Label(keyRow.transform, "", F.MonoBold, 12, Ground, TextAlignmentOptions.Center, 0.06f);
            var chip = Box(keyRow.transform, "Chip", Accent);
            stepKeys.transform.SetParent(chip.transform, false);
            stepKeys.rectTransform.Fill(8, 0, 8, 0);
            chip.LE(90, 22);
            keyChip = chip;
            stepHow = Label(col.transform, "", F.Body, 13, TextSoft, TextAlignmentOptions.TopLeft).Wrap();
            stepHow.LE(-1, 32);

            Box(col.transform, "Sep", Line).LE(-1, 1);
            for (int i = 0; i < Steps.Length; i++)
            {
                var row = HRow(col.transform, "Step" + i, 8, TextAnchor.MiddleLeft);
                row.LE(-1, 16);
                var tick = Box(row.transform, "Tick", Line);
                tick.sprite = DiscSprite;
                tick.LE(10, 10);
                var l = Label(row.transform, (i + 1) + "  " + Steps[i].title.ToUpperInvariant(), F.BodyBold, 11, Muted, TextAlignmentOptions.MidlineLeft, 0.1f);
                l.LE(240, 16);
                list.Add((l, tick));
            }
            Box(col.transform, "Sep2", Line).LE(-1, 1);
            stats = Label(col.transform, "", F.Body, 12, TextSoft);
            stats.LE(-1, 16);
            var leave = HRow(col.transform, "Leave", 8, TextAnchor.MiddleLeft);
            leave.LE(-1, 18);
            KeyCap(leave.transform, "ESC", 10, Fg, LineStrong);
            Label(leave.transform, "PAUSE · LEAVE TRAINING", F.BodyBold, 10, Muted, TextAlignmentOptions.MidlineLeft, 0.12f).LE(200, 18);
        }

        Image keyChip;

        void RefreshUi()
        {
            bool done = step >= Steps.Length;
            int shown = Mathf.Min(step, Steps.Length - 1);
            counter.text = done ? "COMPLETE" : $"{step + 1} / {Steps.Length}";
            if (done)
            {
                stepTitle.text = "Well done!";
                stepKeys.text = "FREE PLAY";
                stepHow.text = "Keep shooting the targets as long as you like.";
            }
            else
            {
                stepTitle.text = Steps[shown].title;
                stepKeys.text = Steps[shown].keys;
                stepHow.text = Steps[shown].how + (stepDoneAt >= 0f ? "  <color=#" + ColorUtility.ToHtmlStringRGB(Ready) + "><b>DONE</b></color>" : "");
            }
            keyChip.LE(stepKeys.preferredWidth + 18, 22);
            keyChip.color = stepDoneAt >= 0f ? Ready : Accent;
            for (int i = 0; i < list.Count; i++)
            {
                bool ok = i < step || (i == step && stepDoneAt >= 0f);
                bool cur = i == step && !ok;
                list[i].tick.color = ok ? Ready : cur ? Accent : Line;
                list[i].label.color = ok ? TextSoft : cur ? Fg : Muted;
            }
            stats.text = $"Targets down: {hits}" + (bestHit > 0f ? $"  ·  longest hit {bestHit:0} m" : "");
        }
    }
}
