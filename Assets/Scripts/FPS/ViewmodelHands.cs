using System.Collections.Generic;
using UnityEngine;

namespace AirsoftFPS
{
    // First-person hands (owner only, purely visual): low-poly gloved hands that always hold the replica.
    // The right hand stays on the pistol grip; the left hand rests on the fore-end (handguns: wrapped round
    // the right hand), leaves it to reload and comes back, and steadies the gun while you inspect it (T). Driven by WeaponController.LateUpdate, which asks
    // Animate() for an extra pose of the weapon holder each frame.
    //
    // Everything is a pure function of the reload progress (0..1 of WeaponData.reloadTime) or the inspect
    // time, so a cancelled reload (switch, death) or inspect just stops drawing: the gun gets its full mesh
    // back and the hand and the loose parts are hidden.
    //
    // The hand and the loose parts live in the current weapon slot's space (child of the slot, so they follow
    // recoil, bob and the reload tilt). Magazines are cut out of the gun mesh by material / object name
    // (Pistol, Uzi, P90, AK, L96); a gun without a separate magazine gets a small proxy part instead
    // (a stripper clip for the M14 / bolt rifle, shells for the shotgun, a speedloader for the revolver).
    [DisallowMultipleComponent]
    public class ViewmodelHands : MonoBehaviour
    {
        public const float INSPECT_SECONDS = 2.6f;

        enum Kind { Mag, TopClip, Shells, Revolver }

        // Per gun model, in slot space at the model's reference length (scaled for other lengths, e.g. RPK).
        class Spec
        {
            public Kind kind = Kind.Mag;
            public float refLen = 0.5f;
            public string takeMat, takeObj;           // the magazine inside the gun mesh (material / object name)
            public Vector3 magOut = Vector3.down;     // pull-out direction of the magazine
            public Vector3 magCenter, magSize;        // proxy mag / clip seat / shell port / cylinder centre
            public Vector3 support;                   // where the hand steadies the gun (inspect, pump)
            public Vector3 charge;                    // slide / charging handle / bolt (rack after a reload)
            public bool hasCharge;
            public Vector3 tiltPos, tiltRot;          // holder offset while reloading (camera space / euler)
            public Vector3 grip;                      // middle of the pistol grip / the stock's wrist behind the trigger (right hand)
            public float rake = 18f;                  // grip angle from vertical (degrees, bottom backwards)
            public bool twoHand;                      // handguns: the left hand wraps the right one
            public Vector3? fore;                     // where the left hand rests on long guns (default: support)
        }

        static Spec SpecFor(string model)
        {
            switch (model)
            {
                case "Pistol":
                    return new Spec { refLen = 0.22f, takeMat = "Magazine", magOut = new Vector3(0f, -1f, -0.22f),
                        magCenter = new Vector3(0f, -0.06f, 0.05f), magSize = new Vector3(0.016f, 0.09f, 0.045f),
                        support = new Vector3(0f, -0.03f, 0.075f), charge = new Vector3(0f, 0.03f, 0.075f), hasCharge = true,
                        grip = new Vector3(0f, -0.06f, 0.008f), rake = 18f, twoHand = true,
                        tiltPos = new Vector3(-0.14f, 0.17f, -0.02f), tiltRot = new Vector3(-4f, -22f, -24f) };
                case "Revolver":
                    return new Spec { kind = Kind.Revolver, refLen = 0.3f,
                        magCenter = new Vector3(0f, 0f, 0.152f), magSize = new Vector3(0.05f, 0.05f, 0.065f),
                        support = new Vector3(0f, -0.03f, 0.14f), charge = new Vector3(0f, 0f, 0.152f),
                        grip = new Vector3(0f, -0.05f, 0.005f), rake = 25f, twoHand = true,
                        tiltPos = new Vector3(-0.14f, 0.17f, -0.02f), tiltRot = new Vector3(-22f, -16f, -40f) };
                case "Uzi":
                    return new Spec { refLen = 0.36f, takeObj = "Cube", magOut = Vector3.down,
                        magCenter = new Vector3(0f, -0.095f, 0.096f), magSize = new Vector3(0.02f, 0.13f, 0.044f),
                        support = new Vector3(0f, 0.01f, 0.24f), charge = new Vector3(0f, 0.065f, 0.21f), hasCharge = true,
                        grip = new Vector3(0f, -0.05f, 0f), rake = 6f, twoHand = false,
                        tiltPos = new Vector3(-0.14f, 0.16f, -0.02f), tiltRot = new Vector3(-8f, -14f, -30f) };
                case "P90":
                    return new Spec { refLen = 0.5f, takeMat = "Material.004", magOut = new Vector3(0f, 1f, -0.15f),
                        magCenter = new Vector3(0f, -0.008f, 0.07f), magSize = new Vector3(0.06f, 0.02f, 0.26f),
                        support = new Vector3(0f, -0.06f, 0.22f), charge = new Vector3(0f, 0.04f, 0.2f),
                        grip = new Vector3(0f, -0.05f, 0.04f), rake = 10f, twoHand = false,
                        tiltPos = new Vector3(-0.15f, 0.16f, -0.12f), tiltRot = new Vector3(-6f, -10f, 26f) };
                case "Shotgun":
                    return new Spec { kind = Kind.Shells, refLen = 0.85f,
                        magCenter = new Vector3(0f, -0.03f, 0.40f), magSize = new Vector3(0.019f, 0.019f, 0.06f),
                        support = new Vector3(0f, -0.005f, 0.64f), charge = new Vector3(0f, -0.005f, 0.64f), hasCharge = true,
                        grip = new Vector3(0f, -0.022f, 0.19f), rake = 25f, twoHand = false,
                        tiltPos = new Vector3(-0.16f, 0.14f, -0.28f), tiltRot = new Vector3(-6f, -12f, -42f) };
                case "AK47":
                    return new Spec { refLen = 0.68f, takeObj = "Cube.001", magOut = new Vector3(0f, -1f, 0.35f),
                        magCenter = new Vector3(0f, -0.08f, 0.09f), magSize = new Vector3(0.03f, 0.16f, 0.06f),
                        support = new Vector3(0f, 0.0f, 0.22f), charge = new Vector3(0.03f, 0.05f, 0.05f),
                        grip = new Vector3(0f, -0.05f, -0.03f), rake = 18f, twoHand = false,
                        tiltPos = new Vector3(-0.17f, 0.2f, -0.16f), tiltRot = new Vector3(-8f, -12f, -30f) };
                case "Rifle":
                    return new Spec { kind = Kind.TopClip, refLen = 0.9f,
                        magCenter = new Vector3(0f, 0.012f, 0.36f), magSize = new Vector3(0.014f, 0.03f, 0.055f),
                        support = new Vector3(0f, -0.01f, 0.62f), charge = new Vector3(0.02f, 0.02f, 0.33f),
                        grip = new Vector3(0f, -0.022f, 0.19f), rake = 28f, twoHand = false, fore = new Vector3(0f, -0.01f, 0.38f),
                        tiltPos = new Vector3(-0.15f, 0.13f, -0.3f), tiltRot = new Vector3(-4f, -10f, 26f) };
                case "BoltRifle":
                    return new Spec { kind = Kind.TopClip, refLen = 0.95f,
                        magCenter = new Vector3(0f, 0.016f, 0.43f), magSize = new Vector3(0.014f, 0.03f, 0.055f),
                        support = new Vector3(0f, -0.02f, 0.62f), charge = new Vector3(0.022f, 0.022f, 0.38f), hasCharge = true,
                        grip = new Vector3(0f, -0.028f, 0.215f), rake = 28f, twoHand = false, fore = new Vector3(0f, -0.02f, 0.40f),
                        tiltPos = new Vector3(-0.15f, 0.13f, -0.3f), tiltRot = new Vector3(-4f, -10f, 26f) };
                case "SniperRifle":
                    return new Spec { refLen = 1.0f, takeMat = "Magazine", magOut = Vector3.down,
                        magCenter = new Vector3(0f, -0.07f, 0.225f), magSize = new Vector3(0.02f, 0.05f, 0.06f),
                        support = new Vector3(0f, -0.03f, 0.40f), charge = new Vector3(0.02f, 0.012f, 0.13f), hasCharge = true,
                        grip = new Vector3(0f, -0.05f, 0.035f), rake = 20f, twoHand = false, fore = new Vector3(0f, -0.03f, 0.32f),
                        tiltPos = new Vector3(-0.16f, 0.17f, -0.26f), tiltRot = new Vector3(-6f, -10f, -28f) };
            }
            return null;
        }

        // A hand pose (slot space): palm centre, rotation (+Z fingers, +Y back of the hand, +X thumb side),
        // grip 0 = open hand .. 1 = fist.
        struct Key
        {
            public float u, grip;
            public Vector3 p;
            public Quaternion r;
            public bool cam;     // p is in camera space (off-screen spots)
            public bool idle;    // the resting pose on the gun (start / end of a reload)
            public Key(float u, Vector3 p, Quaternion r, float grip) { this.u = u; this.p = p; this.r = r; this.grip = grip; cam = false; idle = false; }
            public static Key Cam(float u, Vector3 p, Quaternion r, float grip) => new Key(u, p, r, grip) { cam = true };
            public static Key Idle(float u) => new Key(u, Vector3.zero, Quaternion.identity, 0.6f) { idle = true };
        }

        // camera space: below the bottom edge of the screen (hand away / fetching a fresh mag), the shoulder
        static readonly Vector3 OFF_CAM = new Vector3(-0.1f, -0.5f, 0.25f);
        static readonly Vector3 FETCH_CAM = new Vector3(0.0f, -0.46f, 0.38f);
        static readonly Vector3 SHOULDER_CAM = new Vector3(-0.1f, -0.75f, 0.12f);
        static readonly Vector3 SHOULDER_R_CAM = new Vector3(0.3f, -0.72f, 0.05f);

        class Rig
        {
            public Transform slot;
            public Spec spec;
            public Kind kind;
            public float k = 1f;              // model length / spec reference length
            public bool rack;                 // slide / charging handle / bolt after the reload
            public MeshFilter[] mfs;          // gun pieces whose mesh is swapped while the mag is out
            public Mesh[] full, cut;
            public Transform oldMag, newMag;  // Mag: the pulled one (drops away) and the fresh one
            public Transform item;            // TopClip: clip; Shells: shell; Revolver: speedloader
            public Transform loaderRounds;    // Revolver: the speedloader's rounds (stay in the cylinder)
            public Transform[] casings;       // Revolver: empty shells falling out
            public Vector3 magCenter, magOut, support, charge, pivot, grip, fore;
            public float magHalfLen;
            public Vector3 holdPos;           // the carried part, in hand space
            public Quaternion holdRot = Quaternion.identity;
            public Key[] reload;
            public bool meshCut;
        }

        // reload timeline (fractions of the reload time); the mag goes in at 0.55 (reload_in sound), rack at 0.85
        const float U_GRIP = 0.13f, U_RELEASE = 0.30f, U_FETCH = 0.40f, U_SEAT = 0.56f;
        const int SHELLS = 3;

        static readonly Color GloveCol = new Color(0.42f, 0.44f, 0.36f);
        static readonly Color SuedeCol = new Color(0.64f, 0.56f, 0.44f);
        static readonly Color CuffCol = new Color(0.27f, 0.28f, 0.24f);
        static readonly Color StrapCol = new Color(0.17f, 0.175f, 0.16f);
        static readonly Color SleeveCol = new Color(0.46f, 0.45f, 0.35f);

        static readonly Color SleeveCuffCol = new Color(0.33f, 0.33f, 0.26f);

        static Material s_glove, s_suede, s_cuff, s_strap, s_sleeve, s_sleeveCuff, s_magMat, s_brass, s_shellRed, s_black;
        static Mesh s_box;
        static readonly Dictionary<string, Mesh> s_rounded = new Dictionary<string, Mesh>();
        static readonly Dictionary<long, Mesh> s_prisms = new Dictionary<long, Mesh>();

        WeaponData[] weapons;
        Rig[] rigs;
        int cur = -1;
        float inspectT = -1f;

        // One gloved hand: palm, three-joint fingers and thumb, cuff and a sleeve aimed at the shoulder.
        class HandRig
        {
            public Transform root, sleeve, thumbA, thumbB, thumbC;
            public readonly Transform[] fingerA = new Transform[4], fingerB = new Transform[4], fingerC = new Transform[4];
            public Vector3 shoulderCam;
        }

        HandRig L, R;                  // L: support hand (reloads, inspect, fore-end); R: trigger hand on the grip
        Transform camT;
        Transform hand => L.root;
        readonly List<Mesh> ownedMeshes = new List<Mesh>();

        public bool Inspecting => inspectT >= 0f;

        // Has this weapon slot a hand rig (otherwise WeaponController keeps its plain reload dip)?
        public bool Has(int weapon) => rigs != null && weapon >= 0 && weapon < rigs.Length && rigs[weapon] != null;

        public void StartInspect()
        {
            if (cur >= 0 && rigs != null && rigs[cur] != null && inspectT < 0f) inspectT = 0f;
        }

        public void CancelInspect() => inspectT = -1f;

        // ───────── setup ─────────

        public void Init(Transform weaponHolder, WeaponData[] weaponList)
        {
            weapons = weaponList;
            camT = weaponHolder.parent != null ? weaponHolder.parent : weaponHolder;
            rigs = new Rig[weapons.Length];
            L = BuildHand("VMHand", false);
            R = BuildHand("VMHandR", true);
            for (int i = 0; i < weapons.Length && i < weaponHolder.childCount; i++)
            {
                var slot = weaponHolder.GetChild(i);
                Transform model = null;
                foreach (Transform c in slot) if (c.name.StartsWith("GunModel_")) { model = c; break; }
                var spec = SpecFor(weapons[i].model);
                if (model == null || spec == null) continue;
                try { rigs[i] = BuildRig(slot, model, spec, weapons[i]); }
                catch (System.Exception e) { Debug.LogWarning("[Airsoft] viewmodel hand rig " + weapons[i].model + ": " + e.Message); }
            }
            hand.gameObject.SetActive(false);
            R.root.gameObject.SetActive(false);
        }

        Rig BuildRig(Transform slot, Transform model, Spec spec, WeaponData w)
        {
            var r = new Rig { slot = slot, spec = spec, kind = spec.kind, k = w.modelLength / spec.refLen };
            r.magOut = spec.magOut.normalized;
            r.magCenter = spec.magCenter * r.k;
            r.support = spec.support * r.k;
            r.charge = spec.charge * r.k;
            r.grip = spec.grip * r.k;
            r.fore = (spec.fore ?? spec.support) * r.k;
            r.rack = spec.hasCharge && AirsoftAudio.ShotKind(w) != "aeg";
            r.pivot = new Vector3(0f, 0f, w.modelLength * 0.35f);
            Vector3 magSize = spec.magSize * r.k;

            if (r.kind == Kind.Mag)
            {
                Mesh magMesh = null;
                Material[] magMats = null;
                if (!string.IsNullOrEmpty(spec.takeMat) || !string.IsNullOrEmpty(spec.takeObj))
                    magMesh = CutMagazine(r, model, spec, out magMats, ref magSize);
                r.oldMag = MagObject(slot, "MagOld", magMesh, magMats, magSize);
                r.newMag = MagObject(slot, "MagNew", magMesh, magMats, magSize);
                r.magHalfLen = 0.5f * (Mathf.Abs(r.magOut.x) * magSize.x + Mathf.Abs(r.magOut.y) * magSize.y + Mathf.Abs(r.magOut.z) * magSize.z);
            }
            else if (r.kind == Kind.TopClip) r.item = ClipObject(slot, magSize);
            else if (r.kind == Kind.Shells) r.item = ShellObject(slot, r.k);
            else
            {
                r.item = SpeedloaderObject(slot, out r.loaderRounds);
                r.casings = new Transform[6];
                for (int i = 0; i < 6; i++)
                {
                    var c = Part(slot, "Casing", PrismMesh(6, 0.0045f, 0.026f), Brass());
                    c.gameObject.SetActive(false);
                    r.casings[i] = c;
                }
            }

            BuildReloadKeys(r, magSize);
            return r;
        }

        // Cut the magazine out of the gun mesh: triangles of the given material / object become a separate
        // mesh (centred on the magazine, slot space); the gun swaps to the cut mesh while the mag is out.
        Mesh CutMagazine(Rig r, Transform model, Spec spec, out Material[] mats, ref Vector3 magSize)
        {
            mats = null;
            var mfs = new List<MeshFilter>();
            var fulls = new List<Mesh>();
            var cuts = new List<Mesh>();
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            var matList = new List<Material>();
            var subTris = new List<List<int>>();
            Vector3 mn = Vector3.one * 1e6f, mx = -Vector3.one * 1e6f;
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                var src = mf.sharedMesh;
                var rend = mf.GetComponent<Renderer>();
                if (src == null || !src.isReadable || rend == null) continue;
                if (!string.IsNullOrEmpty(spec.takeObj) && mf.name != spec.takeObj) continue;
                var srcMats = rend.sharedMaterials;
                var M = r.slot.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                var v = src.vertices;
                var n = src.normals;
                var uv = src.uv;
                var cut = Instantiate(src);
                cut.name = src.name + "_nomag";
                bool any = false;
                int baseV = verts.Count;
                for (int s = 0; s < src.subMeshCount; s++)
                {
                    string matName = s < srcMats.Length && srcMats[s] != null ? srcMats[s].name : "";
                    bool take = string.IsNullOrEmpty(spec.takeMat) || matName.StartsWith(spec.takeMat);
                    var t = src.GetTriangles(s);
                    if (!take) continue;
                    any = true;
                    cut.SetTriangles(new int[0], s);
                    var list = new List<int>(t.Length);
                    foreach (int idx in t) list.Add(baseV + idx);
                    subTris.Add(list);
                    matList.Add(s < srcMats.Length ? srcMats[s] : null);
                }
                if (!any) { Destroy(cut); continue; }
                for (int i = 0; i < v.Length; i++)
                {
                    verts.Add(M.MultiplyPoint3x4(v[i]));
                    norms.Add(n != null && n.Length == v.Length ? M.MultiplyVector(n[i]).normalized : Vector3.up);
                    uvs.Add(uv != null && uv.Length == v.Length ? uv[i] : Vector2.zero);
                }
                foreach (var list in subTris)
                    foreach (int idx in list)
                        if (idx >= baseV) { mn = Vector3.Min(mn, verts[idx]); mx = Vector3.Max(mx, verts[idx]); }
                ownedMeshes.Add(cut);
                mfs.Add(mf); fulls.Add(src); cuts.Add(cut);
            }
            if (mfs.Count == 0 || subTris.Count == 0) return null;

            r.mfs = mfs.ToArray(); r.full = fulls.ToArray(); r.cut = cuts.ToArray();
            r.magCenter = (mn + mx) * 0.5f;
            magSize = mx - mn;
            for (int i = 0; i < verts.Count; i++) verts[i] -= r.magCenter;
            var mesh = new Mesh { name = "VMMag" };
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = subTris.Count;
            for (int s = 0; s < subTris.Count; s++) mesh.SetTriangles(subTris[s], s);
            mesh.RecalculateBounds();
            ownedMeshes.Add(mesh);
            mats = matList.ToArray();
            return mesh;
        }

        Transform MagObject(Transform slot, string name, Mesh mesh, Material[] mats, Vector3 size)
        {
            Transform t;
            if (mesh != null)
            {
                t = new GameObject(name).transform;
                t.SetParent(slot, false);
                t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = t.gameObject.AddComponent<MeshRenderer>();
                mr.sharedMaterials = mats;
                Quiet(mr);
            }
            else
            {
                t = new GameObject(name).transform;
                t.SetParent(slot, false);
                var body = Part(t, "Body", BoxMesh(), MagMat());
                body.localScale = size;
                var plate = Part(t, "Plate", BoxMesh(), Black());
                plate.localScale = new Vector3(size.x * 1.15f, 0.006f, size.z * 1.1f);
                plate.localPosition = new Vector3(0f, -size.y * 0.5f, 0f);
            }
            t.gameObject.SetActive(false);
            return t;
        }

        // An M1-style stripper clip with a row of brass rounds (pushed down into the receiver).
        Transform ClipObject(Transform slot, Vector3 size)
        {
            var t = new GameObject("Clip").transform;
            t.SetParent(slot, false);
            var body = Part(t, "Body", BoxMesh(), MagMat());
            body.localScale = new Vector3(size.x, size.y * 0.75f, size.z);
            for (int i = 0; i < 5; i++)
            {
                var rd = Part(t, "Round", PrismMesh(6, size.x * 0.33f, size.x * 0.9f), Brass());
                rd.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                rd.localPosition = new Vector3(0f, size.y * 0.37f, Mathf.Lerp(-size.z * 0.4f, size.z * 0.4f, i / 4f));
            }
            t.gameObject.SetActive(false);
            return t;
        }

        Transform ShellObject(Transform slot, float k)
        {
            var t = new GameObject("Shell").transform;
            t.SetParent(slot, false);
            var body = Part(t, "Hull", PrismMesh(8, 0.0095f, 0.05f), ShellRed());
            body.localPosition = new Vector3(0f, 0f, -0.02f);
            var head = Part(t, "Head", PrismMesh(8, 0.0102f, 0.012f), Brass());
            head.localPosition = new Vector3(0f, 0f, -0.032f);
            t.gameObject.SetActive(false);
            return t;
        }

        // Six rounds around a black knob, rounds pointing +Z.
        Transform SpeedloaderObject(Transform slot, out Transform rounds)
        {
            var t = new GameObject("Speedloader").transform;
            t.SetParent(slot, false);
            var hub = Part(t, "Hub", PrismMesh(6, 0.016f, 0.012f), Black());
            hub.localPosition = new Vector3(0f, 0f, -0.016f);
            var knob = Part(t, "Knob", PrismMesh(6, 0.006f, 0.012f), Black());
            knob.localPosition = new Vector3(0f, 0f, -0.028f);
            rounds = new GameObject("Rounds").transform;
            rounds.SetParent(t, false);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                var rd = Part(rounds, "Round", PrismMesh(6, 0.0042f, 0.026f), Brass());
                rd.localPosition = new Vector3(Mathf.Cos(a) * 0.0105f, Mathf.Sin(a) * 0.0105f, -0.004f);
            }
            t.gameObject.SetActive(false);
            return t;
        }

        // ───────── the glove ─────────

        // A tactical glove on a sleeve, built from smooth shapes: the palm with a suede patch and the thumb's
        // muscle, a hard knuckle guard with a ridge per knuckle, skinned three-joint fingers with padded backs
        // and suede tips, a gauntlet cuff with a velcro strap, and a tapered sleeve with an elastic cuff
        // and a fold, aimed at the shoulder.
        HandRig BuildHand(string name, bool right)
        {
            var h = new HandRig { shoulderCam = right ? SHOULDER_R_CAM : SHOULDER_CAM };
            var hand = new GameObject(name).transform;
            hand.SetParent(transform, false);
            h.root = hand;
            Transform RB(Transform p, string n, Vector3 c, Vector3 s, float rad, Material m, Vector3 euler = default)
            {
                var t = Part(p, n, RoundBoxMesh(s, rad), m);
                t.localPosition = c;
                t.localRotation = Quaternion.Euler(euler);
                return t;
            }
            Transform Shape(Transform p, string n, Mesh mesh, params Material[] mats)
            {
                var t = Part(p, n, Own(mesh), mats[0]);
                t.GetComponent<MeshRenderer>().sharedMaterials = mats;
                return t;
            }
            // palm (+Z fingers, +Y back of the hand, +X thumb side): one shape from the wrist to the knuckles
            Shape(hand, "Palm", Loft(new[] {
                    new Ring(-0.058f, 0.0280f, 0.0170f), new Ring(-0.046f, 0.0310f, 0.0168f), new Ring(-0.030f, 0.0365f, 0.0160f),
                    new Ring(-0.012f, 0.0395f, 0.0152f), new Ring(0.008f, 0.0408f, 0.0148f), new Ring(0.026f, 0.0410f, 0.0142f),
                    new Ring(0.038f, 0.0402f, 0.0128f), new Ring(0.046f, 0.0380f, 0.0100f), new Ring(0.050f, 0.0340f, 0.0060f) },
                24, 2.7f, (z, sn) => sn < -0.5f && z > -0.040f && z < 0.040f), Glove(), Suede());
            // the muscle at the base of the thumb
            Shape(hand, "Thenar", Loft(Ellipsoid(0.0185f, 0.0150f, 0.036f), 18, 2f, (z, sn) => sn < -0.35f && Mathf.Abs(z) < 0.030f), Glove(), Suede())
                .SetLocalPositionAndRotation(new Vector3(0.024f, -0.0045f, -0.014f), Quaternion.Euler(0f, 18f, 0f));
            RB(hand, "BackPad", new Vector3(0f, 0.0135f, -0.012f), new Vector3(0.048f, 0.006f, 0.042f), 0.003f, Cuff());
            RB(hand, "KnuckleGuard", new Vector3(0f, 0.0128f, 0.028f), new Vector3(0.066f, 0.008f, 0.022f), 0.004f, Cuff());
            // cuff (gauntlet, round at the back so the sleeve can turn about the wrist) and the velcro strap with its tab
            Shape(hand, "Cuff", Loft(new[] {
                    new Ring(-0.100f, 0.0100f, 0.0080f), new Ring(-0.096f, 0.0200f, 0.0165f), new Ring(-0.088f, 0.0275f, 0.0225f),
                    new Ring(-0.076f, 0.0315f, 0.0250f), new Ring(-0.062f, 0.0330f, 0.0245f), new Ring(-0.048f, 0.0340f, 0.0225f),
                    new Ring(-0.043f, 0.0335f, 0.0205f), new Ring(-0.041f, 0.0310f, 0.0180f) }, 22, 2.2f, null), Cuff());
            Shape(hand, "Strap", Loft(new[] {
                    new Ring(-0.0625f, 0.0325f, 0.0240f), new Ring(-0.0615f, 0.0350f, 0.0264f), new Ring(-0.0555f, 0.0356f, 0.0262f),
                    new Ring(-0.0485f, 0.0358f, 0.0247f), new Ring(-0.0475f, 0.0335f, 0.0220f) }, 22, 2.2f, null), Strap());
            RB(hand, "StrapTab", new Vector3(-0.010f, 0.0262f, -0.055f), new Vector3(0.020f, 0.0045f, 0.017f), 0.002f, Strap(), new Vector3(-5f, 0f, 4f));
            var sleeve = new GameObject("Forearm").transform;      // aimed at the shoulder every frame (wrist bends)
            sleeve.SetParent(hand, false);
            sleeve.localPosition = new Vector3(0f, 0.003f, -0.075f);
            h.sleeve = sleeve;
            // elastic sleeve cuff over the glove's gauntlet, then the sleeve (long enough to leave the screen) with a fold
            Part(sleeve, "SleeveCuff", Own(TubeMesh(new[] { 0.014f, 0.009f, 0.0f, -0.012f, -0.024f, -0.03f },
                                                 new[] { 0.033f, 0.0385f, 0.040f, 0.040f, 0.0385f, 0.036f }, 0.86f, true)), SleeveCuff());
            Part(sleeve, "Sleeve", Own(TubeMesh(new[] { -0.024f, -0.05f, -0.07f, -0.083f, -0.097f, -0.13f, -0.3f, -0.6f, -1.2f },
                                             new[] { 0.0365f, 0.040f, 0.0425f, 0.0455f, 0.0435f, 0.0445f, 0.047f, 0.050f, 0.054f }, 0.88f, false)), Sleeve());

            float[] fx = { 0.0295f, 0.0098f, -0.0102f, -0.0295f };    // index .. pinky (thumb side = +X)
            float[] l1 = { 0.042f, 0.046f, 0.043f, 0.034f };          // proximal
            float[] l2 = { 0.036f, 0.040f, 0.037f, 0.030f };          // middle + distal
            float[] fz = { 0.043f, 0.045f, 0.044f, 0.039f };
            float[] fw = { 0.0192f, 0.0196f, 0.0188f, 0.0168f };      // finger width
            for (int i = 0; i < 4; i++)
            {
                float w = fw[i];
                var f = BuildFinger(hand, "Finger", i, new Vector3(fx[i], -0.0015f, fz[i]), w, l1[i], l2[i] * 0.57f, l2[i] * 0.43f, 1f);
                f[0].localRotation = Quaternion.Euler(0f, Splay[i], 0f);
                RB(f[0], "Pad", new Vector3(0f, w * 0.44f, l1[i] * 0.52f), new Vector3(w * 0.62f, 0.005f, l1[i] * 0.5f), 0.0024f, Cuff());
                RB(f[0], "Ridge", new Vector3(0f, w * 0.45f, -0.004f), new Vector3(w * 0.84f, 0.0095f, 0.015f), 0.0045f, Strap());   // knuckle guard ridge
                h.fingerA[i] = f[0]; h.fingerB[i] = f[1]; h.fingerC[i] = f[2];
            }
            var th = BuildFinger(hand, "Thumb", 0, new Vector3(0.032f, -0.006f, -0.022f), 0.0212f, 0.042f, 0.020f, 0.016f, 1.18f);
            Transform thumbA = th[0], thumbB = th[1], thumbC = th[2];
            h.thumbA = thumbA; h.thumbB = thumbB; h.thumbC = thumbC;
            if (right) hand.localScale = new Vector3(-1f, 1f, 1f);   // the right hand is the left one mirrored
            SetGrip(h, 0.3f);
            return h;
        }

        Mesh Own(Mesh m) { ownedMeshes.Add(m); return m; }

        // One finger as a single skin over three joints, so it bends without gaps: slightly thicker at the
        // joints, a round tip, suede on the underside of the last joint. `root` = extra thickness at its base.
        Transform[] BuildFinger(Transform hand, string name, int i, Vector3 at, float w, float la, float lb, float lc, float root)
        {
            var a = new GameObject(name + "A" + i).transform;
            a.SetParent(hand, false);
            a.localPosition = at;
            var b = new GameObject(name + "B" + i).transform;
            b.SetParent(a, false);
            b.localPosition = new Vector3(0f, 0f, la);
            var c = new GameObject(name + "C" + i).transform;
            c.SetParent(b, false);
            c.localPosition = new Vector3(0f, 0f, lb);

            float h = w * 0.5f, j1 = la, j2 = la + lb, end = la + lb + lc + 0.003f;
            var rings = new List<Ring>();
            void Add(float z, float k) => rings.Add(new Ring(z, h * k, h * k * 1.02f));
            Add(-0.016f, 0.55f * root); Add(-0.013f, 0.85f * root); Add(-0.007f, 1.0f * root); Add(0.002f, 1.0f * Mathf.Lerp(1f, root, 0.7f));
            Add(la * 0.35f, 0.97f * Mathf.Lerp(1f, root, 0.35f)); Add(la * 0.65f, 0.94f);
            foreach (float d in new[] { -0.0065f, -0.0035f, 0f, 0.0035f, 0.0065f }) Add(j1 + d, 0.985f - Mathf.Abs(d) * 5f);
            foreach (float d in new[] { -0.0055f, -0.003f, 0f, 0.003f, 0.0055f }) Add(j2 + d, 0.935f - Mathf.Abs(d) * 5f);
            float tip = h * 0.88f, z0 = Mathf.Max(end - tip, j2 + 0.0065f);
            foreach (float deg in new[] { 0f, 22f, 42f, 60f, 75f, 86f })
                rings.Add(new Ring(Mathf.Lerp(z0, end, Mathf.Sin(deg * Mathf.Deg2Rad)), tip * Mathf.Cos(deg * Mathf.Deg2Rad), tip * Mathf.Cos(deg * Mathf.Deg2Rad)));
            var mesh = Own(Loft(rings.ToArray(), 16, 2.15f, (z, sn) => sn < -0.2f && z > j2 - 0.002f && z < z0 + tip * 0.8f));

            var verts = mesh.vertices;
            var weights = new BoneWeight[verts.Length];
            for (int k = 0; k < verts.Length; k++)
            {
                float z = verts[k].z;
                bool last = z > (j1 + j2) * 0.5f;
                float t = Mathf.SmoothStep(0f, 1f, last ? Mathf.InverseLerp(j2 - 0.006f, j2 + 0.006f, z) : Mathf.InverseLerp(j1 - 0.007f, j1 + 0.007f, z));
                weights[k] = new BoneWeight { boneIndex0 = last ? 1 : 0, weight0 = 1f - t, boneIndex1 = last ? 2 : 1, weight1 = t };
            }
            mesh.boneWeights = weights;
            mesh.bindposes = new[] { Matrix4x4.identity, Matrix4x4.Translate(new Vector3(0f, 0f, -j1)), Matrix4x4.Translate(new Vector3(0f, 0f, -j2)) };

            var go = new GameObject(name + "Skin" + i);
            go.transform.SetParent(a, false);
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            smr.bones = new[] { a, b, c };
            smr.rootBone = a;
            smr.quality = SkinQuality.Bone2;      // whatever the graphics preset says
            smr.updateWhenOffscreen = true;       // right bounds in every pose
            smr.sharedMaterials = new[] { Glove(), Suede() };
            Quiet(smr);
            return new[] { a, b, c };
        }

        static readonly float[] Splay = { 4f, 1f, -2f, -6f };

        void SetGrip(float g) => SetGrip(L, g);

        // grip 0 = open hand .. 1 = fist; the middle and last finger joints share the curl (the last a bit less)
        static void SetGrip(HandRig h, float g)
        {
            g = Mathf.Clamp01(g);
            for (int i = 0; i < 4; i++)
            {
                float extra = i * 4f;   // the little finger curls a bit more
                h.fingerA[i].localRotation = Quaternion.Euler(Mathf.Lerp(6f, 72f + extra, g), Mathf.Lerp(Splay[i], 0f, g), 0f);
                h.fingerB[i].localRotation = Quaternion.Euler(Mathf.Lerp(6f, 66f, g), 0f, 0f);
                h.fingerC[i].localRotation = Quaternion.Euler(Mathf.Lerp(4f, 42f + extra * 0.5f, g), 0f, 0f);
            }
            h.thumbA.localRotation = Quaternion.Euler(Mathf.Lerp(12f, 34f, g), Mathf.Lerp(48f, 18f, g), Mathf.Lerp(-20f, -45f, g));
            h.thumbB.localRotation = Quaternion.Euler(Mathf.Lerp(4f, 24f, g), 0f, 0f);
            h.thumbC.localRotation = Quaternion.Euler(Mathf.Lerp(4f, 26f, g), 0f, 0f);
        }

        // ───────── keyframes ─────────

        static float Ease(float t) => t * t * (3f - 2f * t);
        static float Seg(float u, float a, float b) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, u));
        static float Bump(float u, float at, float width)
        {
            float x = (u - at) / width;
            return x <= 0f || x >= 1f ? 0f : Mathf.Sin(x * Mathf.PI);
        }

        // A key in slot space (camera-space spots converted, the resting key = the idle pose on the gun).
        void Resolve(Rig rig, Key k, out Vector3 p, out Quaternion r, out float g)
        {
            if (k.idle) { IdleLeft(rig, out p, out r, out g); return; }
            p = k.cam ? rig.slot.InverseTransformPoint(camT.TransformPoint(k.p)) : k.p;
            r = k.r; g = k.grip;
        }

        void Eval(Rig rig, Key[] keys, float u, out Vector3 p, out Quaternion r, out float g)
        {
            if (u <= keys[0].u) { Resolve(rig, keys[0], out p, out r, out g); return; }
            for (int i = 0; i < keys.Length - 1; i++)
            {
                var a = keys[i]; var b = keys[i + 1];
                if (u > b.u) continue;
                float t = Ease(Mathf.InverseLerp(a.u, b.u, u));
                Resolve(rig, a, out var pa, out var ra, out var ga);
                Resolve(rig, b, out var pb, out var rb, out var gb);
                p = Vector3.Lerp(pa, pb, t);
                r = Quaternion.Slerp(ra, rb, t);
                g = Mathf.Lerp(ga, gb, t);
                return;
            }
            Resolve(rig, keys[keys.Length - 1], out p, out r, out g);
        }

        // ───────── resting poses (both hands on the gun) ─────────

        // Right hand around the pistol grip: back of the hand to the right, fingers across the front of the
        // grip, thumb up (it is the mirrored left hand, so its thumb side is -X).
        void IdleRight(Rig rig, out Vector3 p, out Quaternion q)
        {
            float rk = rig.spec.rake * Mathf.Deg2Rad;
            Vector3 fingers = new Vector3(0f, -Mathf.Sin(rk), Mathf.Cos(rk));
            q = Look(fingers, Vector3.right);
            p = rig.grip + Vector3.right * 0.03f - fingers * 0.024f;
        }

        // Left hand: under the fore-end (long guns) or wrapped round the right hand (handguns).
        void IdleLeft(Rig rig, out Vector3 p, out Quaternion q, out float g)
        {
            if (rig.spec.twoHand)
            {
                q = Look(Vector3.right * 0.55f + Vector3.forward * 0.5f + Vector3.down * 0.4f, Vector3.left + Vector3.down * 0.25f);
                p = rig.grip + new Vector3(-0.04f, -0.012f, 0.012f);
                g = 0.65f;
                return;
            }
            q = Look(Vector3.right * 0.85f + Vector3.forward * 0.25f + Vector3.up * 0.35f, Vector3.down + Vector3.left * 0.45f);
            p = rig.fore + new Vector3(-0.012f, -0.04f, 0f);
            g = 0.6f;
        }

        void PlaceRight(Rig rig)
        {
            if (R.root.parent != rig.slot) R.root.SetParent(rig.slot, false);
            IdleRight(rig, out var p, out var q);
            R.root.localPosition = p;
            R.root.localRotation = q;
            SetGrip(R, 0.8f);
            if (!R.root.gameObject.activeSelf) R.root.gameObject.SetActive(true);
        }

        void PlaceIdleLeft(Rig rig)
        {
            IdleLeft(rig, out var p, out var q, out var g);
            hand.localPosition = p;
            hand.localRotation = q;
            SetGrip(g);
            if (!hand.gameObject.activeSelf) hand.gameObject.SetActive(true);
        }

        static Quaternion Look(Vector3 fingers, Vector3 back) => Quaternion.LookRotation(fingers.normalized, back.normalized);

        void BuildReloadKeys(Rig r, Vector3 magSize)
        {
            var keys = new List<Key>();
            switch (r.kind)
            {
                case Kind.Mag:
                {
                    Vector3 o = r.magOut, up = -o;
                    bool top = o.y > 0.5f;                                   // P90: the mag comes off the top
                    Vector3 fwd = Vector3.ProjectOnPlane(Vector3.forward, up).normalized;
                    Quaternion rg = top ? Look(fwd, Vector3.up * 0.6f + Vector3.left) : Look(fwd * 0.85f + up * 0.5f, Vector3.left);
                    Vector3 grip = r.magCenter + Vector3.left * (magSize.x * 0.5f + 0.019f) + o * (r.magHalfLen * (top ? 0f : 0.35f))
                                   - fwd * 0.02f + (top ? Vector3.up * 0.01f : Vector3.zero);
                    Vector3 pulled = grip + o * (r.magHalfLen * 2f + 0.025f) + Vector3.left * 0.015f;
                    Vector3 below = grip + o * (r.magHalfLen * 2f + 0.02f);
                    keys.Add(Key.Cam(0f, OFF_CAM, rg, 0.35f));
                    keys.Add(new Key(U_GRIP - 0.04f, grip + o * 0.025f + Vector3.left * 0.03f, rg, 0.2f));
                    keys.Add(new Key(U_GRIP, grip, rg, 0.8f));
                    keys.Add(new Key(U_RELEASE, pulled, rg * Quaternion.Euler(0f, 0f, -12f), 0.8f));
                    keys.Add(new Key(U_RELEASE + 0.03f, pulled + o * 0.03f + Vector3.left * 0.03f, rg * Quaternion.Euler(0f, 0f, -12f), 0.35f));
                    keys.Add(Key.Cam(U_FETCH, FETCH_CAM, rg, 0.8f));
                    keys.Add(new Key(U_SEAT - 0.07f, below, rg, 0.8f));
                    keys.Add(new Key(U_SEAT, grip, rg, 0.8f));
                    keys.Add(new Key(U_SEAT + 0.04f, grip - o * 0.006f, rg, 0.35f));      // slap it home
                    keys.Add(new Key(U_SEAT + 0.09f, grip + o * 0.04f + Vector3.left * 0.04f, rg, 0.3f));
                    r.holdRot = Quaternion.Inverse(rg);
                    r.holdPos = Quaternion.Inverse(rg) * (r.magCenter - grip);
                    AddRackOrLeave(r, keys, rg);
                    break;
                }
                case Kind.TopClip:
                {
                    Quaternion rc = Look(new Vector3(0.8f, -0.3f, 0.5f), new Vector3(-0.3f, 1f, 0f));
                    Vector3 seat = r.magCenter;
                    Vector3 hold = new Vector3(0.015f, -0.03f, 0.06f);          // clip under the finger tips
                    Vector3 above = seat + Vector3.up * 0.075f;
                    keys.Add(Key.Cam(0f, OFF_CAM, rc, 0.55f));
                    keys.Add(new Key(0.16f, HandFor(above, rc, hold), rc, 0.55f));
                    keys.Add(new Key(0.40f, HandFor(above - Vector3.up * 0.02f, rc, hold), rc, 0.55f));
                    keys.Add(new Key(U_SEAT - 0.02f, HandFor(seat, rc, hold), rc, 0.6f));
                    keys.Add(new Key(U_SEAT + 0.06f, HandFor(seat + Vector3.up * 0.05f + Vector3.left * 0.03f, rc, hold), rc, 0.3f));
                    r.holdRot = Quaternion.Inverse(rc);
                    r.holdPos = hold;
                    AddRackOrLeave(r, keys, rc);
                    break;
                }
                case Kind.Shells:
                {
                    Quaternion rs = Look(Vector3.forward + Vector3.up * 0.2f, Vector3.down + Vector3.left * 0.5f);
                    Vector3 port = r.magCenter;
                    Vector3 hold = new Vector3(0.01f, -0.028f, 0.05f);          // shell lying on the finger tips
                    float u0 = 0.10f, u1 = 0.70f, c = (u1 - u0) / SHELLS;
                    keys.Add(Key.Cam(0f, OFF_CAM, rs, 0.4f));
                    for (int i = 0; i < SHELLS; i++)
                    {
                        float s = u0 + i * c;
                        Vector3 entry = port + Vector3.down * 0.05f + Vector3.back * 0.02f;
                        keys.Add(new Key(s + c * 0.35f, HandFor(entry, rs, hold), rs, 0.45f));
                        keys.Add(new Key(s + c * 0.6f, HandFor(port + Vector3.forward * 0.02f, rs, hold), rs, 0.5f));
                        keys.Add(new Key(s + c * 0.95f, HandFor(port + new Vector3(-0.04f, -0.13f, -0.04f), rs, hold), rs, 0.45f));
                    }
                    r.holdRot = Quaternion.Inverse(rs);
                    r.holdPos = hold;
                    // pump: hand under the fore-end, rack it back and forward
                    Quaternion rp = Look(Vector3.right + Vector3.up * 0.2f, Vector3.down + Vector3.left * 0.3f);
                    Vector3 fe = r.charge + new Vector3(-0.006f, -0.034f, 0f);
                    keys.Add(new Key(0.76f, fe, rp, 0.35f));
                    keys.Add(new Key(0.79f, fe, rp, 0.85f));
                    keys.Add(new Key(0.85f, fe + Vector3.back * 0.075f, rp, 0.85f));
                    keys.Add(new Key(0.90f, fe, rp, 0.85f));
                    keys.Add(new Key(0.93f, fe, rp, 0.4f));
                    keys.Add(Key.Cam(1f, OFF_CAM, rp, 0.4f));
                    break;
                }
                case Kind.Revolver:
                {
                    Vector3 cyl = r.magCenter;
                    Quaternion rpush = Look(Vector3.up, Vector3.forward + Vector3.left * 0.6f);   // palm pushing back on the ejector
                    Quaternion rl = Look(new Vector3(0.4f, 0.85f, 0.3f), new Vector3(-0.85f, 0.4f, 0f));   // from below-left, rounds at the finger tips
                    Vector3 push = cyl + new Vector3(-0.03f, -0.06f, 0.075f);
                    Vector3 hold = new Vector3(0f, -0.005f, 0.085f);
                    keys.Add(Key.Cam(0f, OFF_CAM, rpush, 0.3f));
                    keys.Add(new Key(0.14f, push + Vector3.forward * 0.02f, rpush, 0.25f));
                    keys.Add(new Key(0.24f, push + Vector3.back * 0.012f, rpush, 0.25f));     // ejector: casings drop out
                    keys.Add(new Key(0.30f, push + new Vector3(-0.03f, -0.05f, 0.02f), rpush, 0.3f));
                    keys.Add(Key.Cam(0.40f, FETCH_CAM, rl, 0.55f));
                    keys.Add(new Key(0.50f, HandFor(cyl + Vector3.left * 0.06f, rl, hold), rl, 0.55f));
                    keys.Add(new Key(0.58f, HandFor(cyl + Vector3.left * 0.03f, rl, hold), rl, 0.55f));   // rounds in
                    keys.Add(new Key(0.64f, HandFor(cyl + Vector3.left * 0.03f, rl, hold), rl * Quaternion.Euler(0f, 0f, 35f), 0.55f));   // twist
                    keys.Add(new Key(0.72f, HandFor(cyl + Vector3.left * 0.09f + Vector3.down * 0.03f, rl, hold), rl, 0.55f));
                    keys.Add(Key.Cam(0.86f, OFF_CAM, rl, 0.4f));
                    keys.Add(Key.Cam(1f, OFF_CAM, rl, 0.4f));
                    r.holdRot = Quaternion.Inverse(rl) * Quaternion.LookRotation(Vector3.right, Vector3.up);
                    r.holdPos = hold;
                    break;
                }
            }
            // the hand starts from and goes back to its place on the gun
            if (keys.Count > 0 && keys[0].cam && keys[0].u <= 0f) keys[0] = Key.Idle(0f);
            int last = keys.Count - 1;
            if (last > 0 && keys[last].cam && keys[last].u >= 1f) keys[last] = Key.Idle(1f);
            r.reload = keys.ToArray();
        }

        // Where the hand must be for the part it holds (hand-space offset `hold`) to sit at `at`.
        static Vector3 HandFor(Vector3 at, Quaternion handRot, Vector3 hold) => at - handRot * hold;

        // After the mag is in: rack the slide / charging handle / bolt (gas, spring guns), or just leave.
        void AddRackOrLeave(Rig r, List<Key> keys, Quaternion rest)
        {
            if (!r.rack) { keys.Add(Key.Cam(0.82f, OFF_CAM, rest, 0.35f)); keys.Add(Key.Cam(1f, OFF_CAM, rest, 0.35f)); return; }
            Quaternion ro = Look(Vector3.right * 0.8f + Vector3.forward * 0.6f + Vector3.down * 0.3f, Vector3.up + Vector3.left * 0.25f);   // overhand
            Vector3 at = r.charge + new Vector3(-0.012f, 0.032f, 0f);
            keys.Add(new Key(0.74f, at + Vector3.up * 0.02f + Vector3.forward * 0.01f, ro, 0.3f));
            keys.Add(new Key(0.79f, at, ro, 0.75f));
            keys.Add(new Key(0.85f, at + Vector3.back * 0.04f, ro, 0.75f));
            keys.Add(new Key(0.88f, at + Vector3.back * 0.035f + Vector3.up * 0.02f, ro, 0.3f));
            keys.Add(Key.Cam(1f, OFF_CAM, ro, 0.3f));
        }

        // ───────── per frame ─────────

        // Extra holder pose for this frame (camera space position offset, local rotation applied after
        // baseRot) and the hand / loose parts. reloadU = reload progress 0..1, or < 0 when not reloading.
        public void Animate(int weapon, float reloadU, Quaternion baseRot, out Vector3 dPos, out Quaternion dRot)
        {
            dPos = Vector3.zero;
            dRot = Quaternion.identity;
            if (rigs == null) return;
            if (weapon != cur)
            {
                if (cur >= 0 && cur < rigs.Length) ResetRig(rigs[cur]);
                cur = weapon;
                inspectT = -1f;
                var rr = cur >= 0 && cur < rigs.Length ? rigs[cur] : null;
                if (rr != null) { hand.SetParent(rr.slot, false); R.root.SetParent(rr.slot, false); }
            }
            var r = cur >= 0 && cur < rigs.Length ? rigs[cur] : null;
            if (r == null) { hand.gameObject.SetActive(false); R.root.gameObject.SetActive(false); return; }
            PlaceRight(r);   // the trigger hand never leaves the grip

            if (reloadU >= 0f) inspectT = -1f;
            if (inspectT >= 0f)
            {
                inspectT += Time.deltaTime;
                if (inspectT >= INSPECT_SECONDS) inspectT = -1f;
            }

            Vector3 pos = Vector3.zero, euler = Vector3.zero;
            if (reloadU >= 0f) ReloadPose(r, Mathf.Clamp01(reloadU), out pos, out euler);
            else if (inspectT >= 0f) InspectPose(r, inspectT / INSPECT_SECONDS, out pos, out euler);
            else { ResetRig(r); PlaceIdleLeft(r); return; }   // resting: both hands on the gun

            dRot = Quaternion.Euler(euler);
            // rotate about the gun's middle rather than the grip
            dPos = pos + baseRot * (r.pivot - dRot * r.pivot);
        }

        void PlaceHand(Rig r, float u)
        {
            Eval(r, r.reload, u, out var p, out var q, out var g);
            hand.localPosition = p;
            hand.localRotation = q;
            SetGrip(g);
            if (!hand.gameObject.activeSelf) hand.gameObject.SetActive(true);
            AimForearm();
        }

        // The forearm points from the wrist back to the shoulder (lower left, behind the camera), bending at
        // the wrist at most 80 degrees.
        void AimForearm() => AimForearm(L);

        void AimForearm(HandRig h)
        {
            Vector3 wrist = h.sleeve.position;
            Vector3 d = (camT.TransformPoint(h.shoulderCam) - wrist).normalized;
            Vector3 back = -h.root.forward;
            float ang = Vector3.Angle(back, d);
            if (ang > 80f) d = Vector3.Slerp(back, d, 80f / ang);
            h.sleeve.rotation = Quaternion.LookRotation(-d, h.root.up);
        }

        static void Show(Transform t, bool on)
        {
            if (t != null && t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
        }

        void Carry(Rig r, Transform t)
        {
            t.localPosition = hand.localPosition + hand.localRotation * r.holdPos;
            t.localRotation = hand.localRotation * r.holdRot;
        }

        void SetMagCut(Rig r, bool cut)
        {
            if (r.mfs == null || r.meshCut == cut) return;
            r.meshCut = cut;
            for (int i = 0; i < r.mfs.Length; i++)
                if (r.mfs[i] != null) r.mfs[i].sharedMesh = cut ? r.cut[i] : r.full[i];
        }

        void ResetRig(Rig r)
        {
            if (r == null) return;
            SetMagCut(r, false);
            Show(r.oldMag, false); Show(r.newMag, false); Show(r.item, false);
            if (r.loaderRounds != null) Show(r.loaderRounds, true);
            if (r.casings != null) foreach (var c in r.casings) Show(c, false);
        }

        void ReloadPose(Rig r, float u, out Vector3 pos, out Vector3 euler)
        {
            float rt = weapons[cur].reloadTime;
            PlaceHand(r, u);
            float endTilt = r.kind == Kind.Shells || r.rack ? 0.9f : 0.8f;
            float a = Seg(u, 0f, 0.12f) * (1f - Seg(u, endTilt, 1f));
            pos = r.spec.tiltPos * a;
            euler = r.spec.tiltRot * a;
            if (r.rack && r.kind != Kind.Revolver) euler.z *= 1f - Seg(u, 0.6f, 0.72f);   // level it for the slide / bolt

            switch (r.kind)
            {
                case Kind.Mag:
                {
                    SetMagCut(r, u >= U_GRIP && u < U_SEAT);
                    // the empty mag: in the hand, then dropped (falls away, tumbling)
                    if (u >= U_GRIP && u < U_RELEASE) { Show(r.oldMag, true); Carry(r, r.oldMag); }
                    else if (u >= U_RELEASE)
                    {
                        float t = (u - U_RELEASE) * rt;
                        Show(r.oldMag, t < 0.7f);
                        if (t < 0.7f)
                        {
                            Key rel = r.reload[3];
                            Vector3 p0 = rel.p + rel.r * r.holdPos;
                            Vector3 g = r.slot.InverseTransformDirection(Vector3.down) * 9.81f;
                            Vector3 v = r.magOut * 0.6f + Vector3.left * 0.25f;
                            r.oldMag.localPosition = p0 + v * t + 0.5f * g * t * t;
                            r.oldMag.localRotation = rel.r * r.holdRot * Quaternion.Euler(t * 260f, t * 60f, t * 120f);
                        }
                    }
                    else Show(r.oldMag, false);
                    bool carryNew = u >= U_FETCH - 0.02f && u < U_SEAT;
                    Show(r.newMag, carryNew);
                    if (carryNew) Carry(r, r.newMag);
                    float slap = Bump(u, U_SEAT - 0.01f, 0.08f);
                    pos += new Vector3(0f, 0.01f, 0f) * slap;
                    euler += new Vector3(-3.5f, 0f, 0f) * slap;
                    break;
                }
                case Kind.TopClip:
                {
                    bool carry = u < U_SEAT - 0.02f;
                    Show(r.item, carry);
                    if (carry) Carry(r, r.item);
                    float push = Bump(u, U_SEAT - 0.06f, 0.1f);
                    pos += new Vector3(0f, -0.008f, 0f) * push;
                    break;
                }
                case Kind.Shells:
                {
                    float u0 = 0.10f, c = (0.70f - u0) / SHELLS;
                    bool carry = false;
                    for (int i = 0; i < SHELLS; i++)
                    {
                        float s = u0 + i * c;
                        if (u >= s - c * 0.2f && u < s + c * 0.6f) carry = true;
                        pos += new Vector3(0f, 0.006f, 0f) * Bump(u, s + c * 0.5f, c * 0.2f);
                    }
                    if (u < u0) carry = u > 0.02f;
                    Show(r.item, carry);
                    if (carry) Carry(r, r.item);
                    float pump = Bump(u, 0.79f, 0.11f);
                    pos += new Vector3(0f, 0f, -0.012f) * pump;
                    break;
                }
                case Kind.Revolver:
                {
                    // casings drop out of the cylinder after the ejector push
                    float te = (u - 0.24f) * rt;
                    Vector3 g = r.slot.InverseTransformDirection(Vector3.down) * 9.81f;
                    for (int i = 0; i < r.casings.Length; i++)
                    {
                        float ti = te - i * 0.025f;
                        bool on = ti > 0f && ti < 0.6f;
                        Show(r.casings[i], on);
                        if (!on) continue;
                        float ang = i * Mathf.PI / 3f;
                        Vector3 p0 = r.magCenter + new Vector3(Mathf.Cos(ang) * 0.011f, Mathf.Sin(ang) * 0.011f, -0.03f);
                        Vector3 v = new Vector3(-0.25f + Mathf.Cos(ang) * 0.1f, 0.15f + Mathf.Sin(ang) * 0.1f, -0.35f);
                        r.casings[i].localPosition = p0 + v * ti + 0.5f * g * ti * ti;
                        r.casings[i].localRotation = Quaternion.Euler(ti * 400f + i * 30f, ti * 200f, 0f);
                    }
                    bool carry = u >= 0.38f && u < 0.86f;
                    Show(r.item, carry);
                    if (carry) Carry(r, r.item);
                    Show(r.loaderRounds, u < 0.64f);
                    // flick the cylinder shut at the end (rack sound at 0.85)
                    float flick = Bump(u, 0.8f, 0.1f);
                    euler += new Vector3(0f, 0f, 12f) * flick;
                    break;
                }
            }

            if (r.rack)
            {
                float tug = Bump(u, 0.8f, 0.08f);
                pos += new Vector3(0f, 0f, -0.012f) * tug;
                euler += new Vector3(-2f, 0f, 0f) * tug;
            }
        }

        void InspectPose(Rig r, float u, out Vector3 pos, out Vector3 euler)
        {
            ResetRig(r);
            float len = weapons[cur].modelLength;
            float lf = Mathf.InverseLerp(0.22f, 1f, len);
            float y1 = Mathf.Lerp(70f, 50f, lf);                 // long guns turn less
            float z = -Mathf.Lerp(0.06f, 0.26f, lf);
            // left side, drift; roll it over to show the top / right side (the hand steadies it), drift, back
            var p = new[] { Vector3.zero, new Vector3(-0.15f, 0.13f, z), new Vector3(-0.155f, 0.135f, z),
                            new Vector3(-0.14f, 0.12f, z), new Vector3(-0.14f, 0.125f, z), Vector3.zero };
            var e = new[] { Vector3.zero, new Vector3(-6f, -y1, -18f), new Vector3(-10f, -y1 - 6f, -24f),
                            new Vector3(-4f, -y1 * 0.85f, 120f), new Vector3(-8f, -y1 * 0.85f - 6f, 132f), Vector3.zero };
            var t = new[] { 0f, 0.17f, 0.42f, 0.6f, 0.82f, 1f };
            pos = Vector3.zero; euler = Vector3.zero;
            for (int i = 0; i < t.Length - 1; i++)
            {
                if (u > t[i + 1]) continue;
                float s = Ease(Mathf.InverseLerp(t[i], t[i + 1], u));
                pos = Vector3.Lerp(p[i], p[i + 1], s);
                euler = Quaternion.Slerp(Quaternion.Euler(e[i]), Quaternion.Euler(e[i + 1]), s).eulerAngles;
                break;
            }

            // the hand: palm up under the gun (in camera space, whatever way the gun is turned), from 0.44 to 0.92
            float w = Seg(u, 0.42f, 0.52f) * (1f - Seg(u, 0.84f, 0.94f));
            PlaceIdleLeft(r);   // turns the gun with it; from 0.42 it moves under the gun
            if (w <= 0f) return;
            pendingSupport = true;
            supportW = w;
        }

        bool pendingSupport;
        float supportW;

        // After the holder has its final pose for this frame (WeaponController calls this): put the inspect hand
        // under the gun's support point.
        public void LateHands()
        {
            var r = rigs != null && cur >= 0 && cur < rigs.Length ? rigs[cur] : null;
            if (r != null && pendingSupport)
            {
                Vector3 at = r.slot.TransformPoint(r.support) - camT.up * 0.04f;
                Quaternion q = Quaternion.LookRotation(camT.right * 0.9f + camT.forward * 0.35f + camT.up * 0.1f, -camT.up + camT.right * 0.2f);
                IdleLeft(r, out var ip, out var iq, out var ig);
                Vector3 from = r.slot.TransformPoint(ip);
                Quaternion fromQ = r.slot.rotation * iq;
                hand.SetPositionAndRotation(Vector3.Lerp(from, at, supportW), Quaternion.Slerp(fromQ, q, supportW));
                SetGrip(Mathf.Lerp(ig, 0.7f, supportW));
            }
            pendingSupport = false;
            // forearms point at the shoulders once the gun has its final pose for this frame
            if (L != null && hand.gameObject.activeSelf) AimForearm(L);
            if (R != null && R.root.gameObject.activeSelf) AimForearm(R);
        }

        void OnDestroy()
        {
            if (rigs != null) foreach (var r in rigs) if (r != null) SetMagCut(r, false);
            foreach (var m in ownedMeshes) if (m != null) Destroy(m);
        }

        // ───────── meshes / materials ─────────

        static Transform Part(Transform parent, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            Quiet(mr);
            return go.transform;
        }

        static void Quiet(Renderer mr)
        {
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }

        // Unit cube, one normal per face (flat shaded).
        static Mesh BoxMesh()
        {
            if (s_box != null) return s_box;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            Vector3[] dirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (var d in dirs)
            {
                Vector3 a = d.y != 0f ? Vector3.right : Vector3.up;
                Vector3 b = Vector3.Cross(d, a);
                int i0 = v.Count;
                v.Add((d - a - b) * 0.5f); v.Add((d - a + b) * 0.5f); v.Add((d + a + b) * 0.5f); v.Add((d + a - b) * 0.5f);
                for (int k = 0; k < 4; k++) n.Add(d);
                t.Add(i0); t.Add(i0 + 1); t.Add(i0 + 2); t.Add(i0); t.Add(i0 + 2); t.Add(i0 + 3);
            }
            s_box = new Mesh { name = "VMBox" };
            s_box.SetVertices(v); s_box.SetNormals(n); s_box.SetTriangles(t, 0);
            FixWinding(s_box);
            s_box.RecalculateBounds();
            return s_box;
        }

        // n-sided prism along +Z from 0 to len, flat shaded.
        static Mesh PrismMesh(int sides, float radius, float len)
        {
            long key = sides * 1000003L + Mathf.RoundToInt(radius * 1e5f) * 1009L + Mathf.RoundToInt(len * 1e5f);
            if (s_prisms.TryGetValue(key, out var m) && m != null) return m;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 p0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f) * radius, p1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f) * radius;
                Vector3 nn = new Vector3(Mathf.Cos((a0 + a1) * 0.5f), Mathf.Sin((a0 + a1) * 0.5f), 0f);
                int b = v.Count;
                v.Add(p0); v.Add(p1); v.Add(p1 + Vector3.forward * len); v.Add(p0 + Vector3.forward * len);
                for (int k = 0; k < 4; k++) n.Add(nn);
                t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b); t.Add(b + 2); t.Add(b + 3);
            }
            foreach (float z in new[] { 0f, len })
            {
                int c = v.Count;
                Vector3 nn = z == 0f ? Vector3.back : Vector3.forward;
                v.Add(new Vector3(0f, 0f, z)); n.Add(nn);
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides;
                    v.Add(new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, z)); n.Add(nn);
                }
                for (int i = 0; i < sides; i++) { t.Add(c); t.Add(c + 1 + i); t.Add(c + 1 + (i + 1) % sides); }
            }
            m = new Mesh { name = "VMPrism" };
            m.SetVertices(v); m.SetNormals(n); m.SetTriangles(t, 0);
            FixWinding(m);
            m.RecalculateBounds();
            s_prisms[key] = m;
            return m;
        }

        // Box of `size` with edges and corners rounded to radius `rad`, smooth shaded (a grid on each face,
        // pushed out onto the rounded surface). `m` grid steps across each rounded band.
        static Mesh RoundBoxMesh(Vector3 size, float rad, int m = 4)
        {
            rad = Mathf.Clamp(rad, 0f, 0.5f * Mathf.Min(size.x, Mathf.Min(size.y, size.z)));
            string key = $"{size.x * 1e4f:0}_{size.y * 1e4f:0}_{size.z * 1e4f:0}_{rad * 1e4f:0}_{m}";
            if (s_rounded.TryGetValue(key, out var cached) && cached != null) return cached;
            Vector3 h = size * 0.5f, inner = h - Vector3.one * rad;
            List<float> Coords(float hh, float ii)
            {
                var c = new List<float>();
                for (int k = 0; k <= m; k++) c.Add(-hh + (hh - ii) * k / m);
                if (ii > 1e-5f) c.Add(ii);
                for (int k = 1; k <= m; k++) c.Add(ii + (hh - ii) * k / m);
                return c;
            }
            var cs = new[] { Coords(h.x, inner.x), Coords(h.y, inner.y), Coords(h.z, inner.z) };
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            for (int axis = 0; axis < 3; axis++)
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    int ba = (axis + 1) % 3, ca = (axis + 2) % 3;
                    var cb = cs[ba]; var cc = cs[ca];
                    int b0 = v.Count;
                    for (int i = 0; i < cb.Count; i++)
                        for (int j = 0; j < cc.Count; j++)
                        {
                            Vector3 p = Vector3.zero;
                            p[axis] = sgn * h[axis]; p[ba] = cb[i]; p[ca] = cc[j];
                            Vector3 cl = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                            Vector3 d = p - cl;
                            Vector3 nn;
                            if (d.sqrMagnitude < 1e-14f) { nn = Vector3.zero; nn[axis] = sgn; }
                            else nn = d.normalized;
                            v.Add(cl + nn * rad);
                            n.Add(nn);
                        }
                    for (int i = 0; i < cb.Count - 1; i++)
                        for (int j = 0; j < cc.Count - 1; j++)
                        {
                            int a = b0 + i * cc.Count + j, b = a + cc.Count;
                            t.Add(a); t.Add(b); t.Add(b + 1);
                            t.Add(a); t.Add(b + 1); t.Add(a + 1);
                        }
                }
            var mesh = new Mesh { name = "VMRoundBox" };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetTriangles(t, 0);
            FixWinding(mesh);
            mesh.RecalculateBounds();
            s_rounded[key] = mesh;
            return mesh;
        }

        // A cross-section of a lofted shape: half width and half height at z.
        struct Ring
        {
            public float z, rx, ry;
            public Ring(float z, float rx, float ry) { this.z = z; this.rx = rx; this.ry = ry; }
        }

        static Ring[] Ellipsoid(float rx, float ry, float rz)
        {
            var list = new List<Ring>();
            for (int k = 0; k <= 10; k++)
            {
                float a = Mathf.Lerp(-84f, 84f, k / 10f) * Mathf.Deg2Rad;
                list.Add(new Ring(Mathf.Sin(a) * rz, Mathf.Cos(a) * rx, Mathf.Cos(a) * ry));
            }
            return list.ToArray();
        }

        // A closed smooth shape through the rings (z ascending); power 2 = oval sections, higher = squarer.
        // Faces for which patch(z, sine of the angle round the section: -1 = palm side) holds go to submesh 1.
        static Mesh Loft(Ring[] rings, int sides, float power, System.Func<float, float, bool> patch)
        {
            var v = new List<Vector3>(); var t0 = new List<int>(); var t1 = new List<int>();
            foreach (var g in rings)
                for (int s = 0; s < sides; s++)
                {
                    float a = s * Mathf.PI * 2f / sides, c = Mathf.Cos(a), n = Mathf.Sin(a);
                    v.Add(new Vector3(Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 2f / power) * g.rx,
                                      Mathf.Sign(n) * Mathf.Pow(Mathf.Abs(n), 2f / power) * g.ry, g.z));
                }
            for (int i = 0; i < rings.Length - 1; i++)
                for (int s = 0; s < sides; s++)
                {
                    int a = i * sides + s, a2 = i * sides + (s + 1) % sides, b = a + sides, b2 = a2 + sides;
                    float sn = Mathf.Sin((s + 0.5f) * Mathf.PI * 2f / sides);
                    var t = patch != null && patch((rings[i].z + rings[i + 1].z) * 0.5f, sn) ? t1 : t0;
                    t.Add(a); t.Add(a2); t.Add(b2);
                    t.Add(a); t.Add(b2); t.Add(b);
                }
            int first = v.Count; v.Add(new Vector3(0f, 0f, rings[0].z));
            int last = v.Count; v.Add(new Vector3(0f, 0f, rings[rings.Length - 1].z));
            int top = (rings.Length - 1) * sides;
            for (int s = 0; s < sides; s++)
            {
                int s2 = (s + 1) % sides;
                t0.Add(first); t0.Add(s2); t0.Add(s);
                t0.Add(last); t0.Add(top + s); t0.Add(top + s2);
            }
            var mesh = new Mesh { name = "VMLoft" };
            mesh.SetVertices(v);
            mesh.subMeshCount = patch != null ? 2 : 1;
            mesh.SetTriangles(t0, 0);
            if (patch != null) mesh.SetTriangles(t1, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // A smooth tube along Z through rings at z[i] with radius r[i] (oval: height = r * squash), outward
        // normals following the taper; capped at the first ring when capStart.
        static Mesh TubeMesh(float[] z, float[] r, float squash, bool capStart, int sides = 18)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i < z.Length; i++)
            {
                int i0 = Mathf.Max(0, i - 1), i1 = Mathf.Min(z.Length - 1, i + 1);
                float slope = (r[i1] - r[i0]) / (z[i1] - z[i0]);      // dr/dz
                for (int s = 0; s <= sides; s++)
                {
                    float a = s * Mathf.PI * 2f / sides;
                    float cx = Mathf.Cos(a), sy = Mathf.Sin(a);
                    v.Add(new Vector3(cx * r[i], sy * r[i] * squash, z[i]));
                    n.Add(new Vector3(cx, sy / squash, -slope).normalized);
                }
            }
            int row = sides + 1;
            for (int i = 0; i < z.Length - 1; i++)
                for (int s = 0; s < sides; s++)
                {
                    int a = i * row + s, b = a + row;
                    t.Add(a); t.Add(b); t.Add(b + 1);
                    t.Add(a); t.Add(b + 1); t.Add(a + 1);
                }
            if (capStart)
            {
                int c = v.Count;
                Vector3 nn = z[1] < z[0] ? Vector3.forward : Vector3.back;
                v.Add(new Vector3(0f, 0f, z[0])); n.Add(nn);
                for (int s = 0; s <= sides; s++) { v.Add(v[s]); n.Add(nn); }
                for (int s = 0; s < sides; s++) { t.Add(c); t.Add(c + 1 + s); t.Add(c + 2 + s); }
            }
            var mesh = new Mesh { name = "VMTube" };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetTriangles(t, 0);
            FixWinding(mesh);
            mesh.RecalculateBounds();
            return mesh;
        }

        // Make every triangle face along its vertex normal (Unity: clockwise = front), whatever order it was built in.
        static void FixWinding(Mesh m)
        {
            var v = m.vertices; var n = m.normals; var t = m.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                Vector3 face = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(face, n[t[i]]) < 0f) { int tmp = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = tmp; }
            }
            m.triangles = t;
        }

        static Material Mat(ref Material m, Color c, float smooth = 0.15f)
        {
            if (m == null)
            {
                m = AirsoftLook.MakeMat(c, null, "VMHand");
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            }
            return m;
        }

        static Material Glove() => Mat(ref s_glove, GloveCol);
        static Material Suede() => Mat(ref s_suede, SuedeCol, 0.05f);
        static Material Cuff() => Mat(ref s_cuff, CuffCol);
        static Material Strap() => Mat(ref s_strap, StrapCol);
        static Material Sleeve() => Mat(ref s_sleeve, SleeveCol, 0.05f);
        static Material SleeveCuff() => Mat(ref s_sleeveCuff, SleeveCuffCol, 0.05f);
        static Material MagMat() => Mat(ref s_magMat, new Color(0.13f, 0.13f, 0.14f), 0.3f);
        static Material Black() => Mat(ref s_black, new Color(0.07f, 0.07f, 0.075f), 0.3f);
        static Material Brass() => Mat(ref s_brass, new Color(0.78f, 0.6f, 0.25f), 0.55f);
        static Material ShellRed() => Mat(ref s_shellRed, new Color(0.62f, 0.1f, 0.08f), 0.35f);
    }
}
