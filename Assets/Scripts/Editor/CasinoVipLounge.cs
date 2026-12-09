using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using D = CasinoDecor;

// Menu "Casino/18": the VIP lounge (Coin_VIP) of MainScene.
//  - Barriers: golden posts + red ropes, identical to those of the casino entrance (their materials and sizes are
//    read from the entrance posts). The old Fence_09 barriers (sunk into the floor) are hidden.
//  - The guard (Vigile_VIP) stands at the rope across the entrance: give him the VIP chip to get in (VipGate).
//  - A hookah next to the couch: hold E to inhale, release to blow the smoke out (Hookah).
// Can be run again: the lounge objects are rebuilt.
public static class CasinoVipLounge
{
    private const string MainPath = "Assets/Scenes/MainScene.unity";
    private const string RootName = "VIP_Lounge";
    private const string SmokeMatPath = "Assets/Casino/Materials/Hookah_Smoke.mat";
    private const string SmokeTex = "Assets/ithappy/Casino_Free/VFX/FX_Textures/Circle02.png";

    // lounge: north-east corner of the table games room
    private const float West = 1.45f, East = 7.2f, South = 10.4f, North = 12.7f;
    private const float GateLeft = 4.0f, GateRight = 5.0f;
    private const float RopeHeight = 0.82f, MaxSpan = 1.3f;

    private static readonly Vector3 GuardPos = new Vector3(3.55f, 0f, 10.05f);
    // The coffee table goes to the right of the couch: the space in front of the couch stays free from the gate
    // (in front of the gate it left only 0.4 m, too narrow to walk in).
    private static readonly Vector3 TablePos = new Vector3(6.3f, 0f, 11.4f);
    private static readonly Vector3 HookahPos = new Vector3(5.45f, 0f, 11.55f);   // between the couch and the table
    private static readonly Vector3 MouthpiecePos = new Vector3(5.97f, 0.87f, 11.4f);   // resting on the coffee table

    private static Material gold, rope;
    private static float postScale = 0.07f, postHalf = 0.45f, ballScale = 0.1f, footScale = 0.3f, ropeScale = 0.035f;

    [MenuItem("Casino/18 - VIP lounge: barriers, guard and hookah", false, 18)]
    public static void Install()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.OpenScene(MainPath, OpenSceneMode.Single);
        var all = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToList();

        var vip = all.FirstOrDefault(t => t.name == "Coin_VIP");
        if (vip == null) { EditorUtility.DisplayDialog("Casino", "Coin_VIP not found in MainScene.", "OK"); return; }
        foreach (var old in all.Where(t => t != null && t.name == RootName).ToList()) Object.DestroyImmediate(old.gameObject);
        all = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToList();   // without the old lounge

        ReadEntranceStyle(all);
        foreach (Transform t in vip)
            if (t.name.StartsWith("Fence_")) { Undo.RecordObject(t.gameObject, "Hide"); t.gameObject.SetActive(false); }

        var root = new GameObject(RootName).transform;
        root.SetParent(vip, false);

        MoveCoffeeTable(vip);
        var gate = BuildBarriers(root);
        PlaceGuard(all, gate);
        BuildHookah(root);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = root.gameObject;
        Debug.Log("[Casino] VIP lounge installed: barriers, guard at the gate, hookah.");
        EditorUtility.DisplayDialog("Casino",
            "VIP lounge ready!\n\n- Barriers like the entrance ones.\n- Give the VIP chip (bought at the ATM) to the guard to get in.\n" +
            "- Hookah next to the couch: hold E to inhale, release E to blow the smoke out.", "OK");
    }

    // The entrance posts (Poteau / Poteau_Boule / Poteau_Pied / Cordon): same materials and sizes.
    private static void ReadEntranceStyle(List<Transform> all)
    {
        Transform post = all.FirstOrDefault(t => t.name == "Poteau" || t.name == "Post");
        Transform ball = all.FirstOrDefault(t => t.name == "Poteau_Boule" || t.name == "Post_Ball");
        Transform foot = all.FirstOrDefault(t => t.name == "Poteau_Pied" || t.name == "Post_Leg");
        Transform cord = all.FirstOrDefault(t => t.name == "Cordon" || t.name == "Rope");
        gold = post != null ? post.GetComponent<Renderer>().sharedMaterial : AssetDatabase.LoadAssetAtPath<Material>("Assets/Casino/Materials/Or.mat");
        rope = cord != null ? cord.GetComponent<Renderer>().sharedMaterial : D.Mat("Red_Carpet", new Color(0.35f, 0.04f, 0.06f), 0f, 0.1f);
        if (post != null) { postScale = post.localScale.x; postHalf = post.localScale.y; }
        if (ball != null) ballScale = ball.localScale.x;
        if (foot != null) footScale = foot.localScale.x;
        if (cord != null) ropeScale = cord.localScale.x;
        Debug.Log("[Casino] VIP barriers copy the entrance posts: " + (post != null ? "found" : "not found, default style") + " (gold=" + (gold ? gold.name : "?") + ", rope=" + (rope ? rope.name : "?") + ")");
    }

    private static void MoveCoffeeTable(Transform vip)
    {
        var table = vip.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("Table_"));
        if (table == null) { Debug.LogWarning("[Casino] VIP coffee table (Table_01) not found."); return; }
        Undo.RecordObject(table, "Move table");
        table.position = new Vector3(TablePos.x, table.position.y, TablePos.z);
    }

    // ================================================================ barriers

    private class Gate { public Transform pivot, outside; public Collider blocker; }

    private static Gate BuildBarriers(Transform root)
    {
        var bar = D.Group(root, "Barriers");
        // south side: west corner -> gate, gate -> east wall; west side: south-west corner -> north wall
        Line(bar, new Vector3(West, 0f, South), new Vector3(GateLeft, 0f, South));
        Line(bar, new Vector3(GateRight, 0f, South), new Vector3(East, 0f, South));
        Line(bar, new Vector3(West, 0f, South), new Vector3(West, 0f, North), skipFirstPost: true);

        // the rope across the entrance: hooked on the left post, swings down when the guard opens
        var gate = new Gate();
        gate.pivot = new GameObject("Gate_Rope").transform;
        gate.pivot.SetParent(bar, false);
        gate.pivot.position = new Vector3(GateLeft, RopeHeight, South);
        float len = GateRight - GateLeft;
        var r = D.Prim(gate.pivot, PrimitiveType.Cylinder, "Cordon", Vector3.zero, new Vector3(ropeScale, len / 2f, ropeScale), rope);
        r.transform.localPosition = new Vector3(len / 2f, -0.06f, 0f);
        r.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        Object.DestroyImmediate(r.GetComponent<Collider>());
        gate.blocker = Blocker(bar, "Gate_Blocker", new Vector3(GateLeft, 0f, South), new Vector3(GateRight, 0f, South));
        gate.outside = new GameObject("VIP_Outside_Spot").transform;
        gate.outside.SetParent(root, false);
        gate.outside.SetPositionAndRotation(new Vector3((GateLeft + GateRight) / 2f, 0f, South - 0.8f), Quaternion.identity);
        return gate;
    }

    // posts every <= MaxSpan m from a to b, joined by ropes; an invisible wall along the line stops the player
    private static void Line(Transform parent, Vector3 a, Vector3 b, bool skipFirstPost = false)
    {
        int spans = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b) / MaxSpan));
        Vector3? prev = null;
        for (int i = 0; i <= spans; i++)
        {
            Vector3 p = Vector3.Lerp(a, b, (float)i / spans);
            if (!(i == 0 && skipFirstPost)) Post(parent, p);
            if (prev.HasValue)
            {
                Vector3 ra = prev.Value + Vector3.up * RopeHeight, rb = p + Vector3.up * RopeHeight;
                var c = D.Prim(parent, PrimitiveType.Cylinder, "Cordon", (ra + rb) / 2f - Vector3.up * 0.06f, new Vector3(ropeScale, Vector3.Distance(ra, rb) / 2f, ropeScale), rope);
                c.transform.rotation = Quaternion.FromToRotation(Vector3.up, rb - ra);
                Object.DestroyImmediate(c.GetComponent<Collider>());
            }
            prev = p;
        }
        Blocker(parent, "Barrier_Blocker", a, b);
    }

    private static void Post(Transform parent, Vector3 p)
    {
        D.Prim(parent, PrimitiveType.Cylinder, "Poteau", p + new Vector3(0f, postHalf, 0f), new Vector3(postScale, postHalf, postScale), gold);
        var top = D.Prim(parent, PrimitiveType.Sphere, "Poteau_Boule", p + new Vector3(0f, postHalf * 2f + ballScale * 0.3f, 0f), Vector3.one * ballScale, gold);
        Object.DestroyImmediate(top.GetComponent<Collider>());
        var foot = D.Prim(parent, PrimitiveType.Cylinder, "Poteau_Pied", p + new Vector3(0f, 0.015f, 0f), new Vector3(footScale, 0.015f, footScale), gold);
        Object.DestroyImmediate(foot.GetComponent<Collider>());
    }

    private static Collider Blocker(Transform parent, string name, Vector3 a, Vector3 b)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation((a + b) / 2f + Vector3.up * 0.6f, Quaternion.LookRotation(b - a));
        var box = go.AddComponent<BoxCollider>();
        box.size = new Vector3(0.12f, 1.2f, Vector3.Distance(a, b));
        return box;
    }

    // ================================================================ guard

    private static void PlaceGuard(List<Transform> all, Gate gate)
    {
        var guard = all.FirstOrDefault(t => t.name == "Vigile_VIP" || t.name == "VIP_Guard");
        if (guard == null) Debug.LogWarning("[Casino] VIP guard (Vigile_VIP) not found: the gate works, but nobody takes the chip.");
        else
        {
            Undo.RecordObject(guard, "Move guard");
            guard.SetPositionAndRotation(new Vector3(GuardPos.x, guard.position.y, GuardPos.z), Quaternion.Euler(0f, 180f, 0f));
            var npc = guard.GetComponent<NpcAnimator>();
            if (npc != null) { Undo.RecordObject(npc, "Guard"); npc.waypoints = null; }
        }

        var go = new GameObject("VIP_Gate");
        go.transform.SetParent(gate.pivot.parent.parent, false);
        var vg = go.AddComponent<VipGate>();
        vg.guard = guard;
        vg.gateRope = gate.pivot;
        vg.gateBlocker = gate.blocker;
        vg.outsideSpot = gate.outside;
        vg.areaMin = new Vector3(West + 0.15f, 0f, South + 0.15f);
        vg.areaMax = new Vector3(7.4f, 3f, 12.9f);
        var speech = CasinoGames.MakeText(go.transform, "Guard_Speech", "VIP lounge.\nVIP chip, please.", GuardPos + Vector3.up * 2.15f, Quaternion.identity, 0.9f, Color.white, new Vector2(1.6f, 0.45f));
        speech.alignment = TextAlignmentOptions.Center;
        speech.outlineWidth = 0.2f;
        speech.outlineColor = new Color32(0, 0, 0, 255);
        vg.speech = speech;
    }

    // ================================================================ hookah

    private static void BuildHookah(Transform root)
    {
        var glass = D.Mat("Hookah_Glass", new Color(0.08f, 0.22f, 0.42f), 0.3f, 0.95f);
        var brass = gold;
        var clay = D.Mat("Hookah_Clay", new Color(0.32f, 0.13f, 0.08f), 0f, 0.4f);
        var hoseMat = D.Mat("Hookah_Hose", new Color(0.05f, 0.04f, 0.04f), 0.1f, 0.6f);
        var foil = D.Mat("Hookah_Foil", new Color(0.75f, 0.75f, 0.78f), 1f, 0.7f);
        var coalMat = D.Emissive("Hookah_Coal", new Color(1f, 0.32f, 0.05f), 1.5f);

        var h = new GameObject("Hookah").transform;
        h.SetParent(root, false);
        h.SetPositionAndRotation(HookahPos, Quaternion.Euler(0f, 180f, 0f));   // hose port towards the table
        System.Func<PrimitiveType, string, Vector3, Vector3, Material, GameObject> part = (type, name, local, scale, m) =>
        {
            var go = D.Prim(h, type, name, h.TransformPoint(local), scale, m);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        };
        part(PrimitiveType.Sphere, "Vase", new Vector3(0f, 0.16f, 0f), new Vector3(0.28f, 0.3f, 0.28f), glass);
        part(PrimitiveType.Cylinder, "Neck", new Vector3(0f, 0.32f, 0f), new Vector3(0.09f, 0.025f, 0.09f), brass);
        part(PrimitiveType.Cylinder, "Stem", new Vector3(0f, 0.55f, 0f), new Vector3(0.045f, 0.22f, 0.045f), brass);
        part(PrimitiveType.Sphere, "Stem_Knob", new Vector3(0f, 0.45f, 0f), new Vector3(0.07f, 0.05f, 0.07f), brass);
        part(PrimitiveType.Cylinder, "Tray", new Vector3(0f, 0.64f, 0f), new Vector3(0.24f, 0.006f, 0.24f), brass);
        part(PrimitiveType.Cylinder, "Bowl", new Vector3(0f, 0.8f, 0f), new Vector3(0.085f, 0.04f, 0.085f), clay);
        part(PrimitiveType.Cylinder, "Bowl_Rim", new Vector3(0f, 0.845f, 0f), new Vector3(0.11f, 0.012f, 0.11f), clay);
        part(PrimitiveType.Cylinder, "Foil", new Vector3(0f, 0.858f, 0f), new Vector3(0.1f, 0.002f, 0.1f), foil);
        var coals = new List<Renderer>();
        foreach (var o in new[] { new Vector3(-0.025f, 0f, 0.01f), new Vector3(0.022f, 0f, 0.015f), new Vector3(0f, 0f, -0.025f) })
        {
            var c = part(PrimitiveType.Cube, "Coal", new Vector3(0f, 0.872f, 0f) + o, new Vector3(0.026f, 0.022f, 0.026f), coalMat);
            c.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 90f), 0f);
            coals.Add(c.GetComponent<Renderer>());
        }
        var port = part(PrimitiveType.Cylinder, "Hose_Port", new Vector3(-0.1f, 0.34f, 0f), new Vector3(0.025f, 0.05f, 0.025f), brass);
        port.transform.localRotation = Quaternion.Euler(0f, 0f, 70f);
        var body = h.gameObject.AddComponent<CapsuleCollider>();   // one simple collider for the whole hookah
        body.center = new Vector3(0f, 0.43f, 0f);
        body.height = 0.86f;
        body.radius = 0.15f;

        var bowlMarker = new GameObject("Bowl_Top").transform;
        bowlMarker.SetParent(h, false);
        bowlMarker.localPosition = new Vector3(0f, 0.875f, 0f);
        var lightGo = new GameObject("Coal_Light");
        lightGo.transform.SetParent(bowlMarker, false);
        lightGo.transform.localPosition = Vector3.up * 0.08f;
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point; l.range = 1.2f; l.intensity = 0.4f; l.color = new Color(1f, 0.45f, 0.15f); l.shadows = LightShadows.None;

        // hose: a curve from the port, down to the floor, up to the mouthpiece resting on the coffee table
        Vector3 p0 = h.TransformPoint(new Vector3(-0.13f, 0.35f, 0f));
        Vector3 p3 = MouthpiecePos - new Vector3(0.07f, 0f, 0f);
        Vector3 p1 = new Vector3(p0.x + 0.1f, 0.02f, p0.z - 0.08f), p2 = new Vector3(p3.x - 0.15f, 0.12f, p3.z);
        var hose = new GameObject("Hose").transform;
        hose.SetParent(h, true);
        const int seg = 16;
        Vector3 prev = p0;
        for (int i = 1; i <= seg; i++)
        {
            float t = (float)i / seg, u = 1f - t;
            Vector3 p = u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3;
            var s = D.Prim(hose, PrimitiveType.Cylinder, "Hose_Segment", (prev + p) / 2f, new Vector3(0.022f, Vector3.Distance(prev, p) / 2f + 0.004f, 0.022f), hoseMat);
            s.transform.rotation = Quaternion.FromToRotation(Vector3.up, p - prev);
            Object.DestroyImmediate(s.GetComponent<Collider>());
            prev = p;
        }
        var mouth = D.Prim(h, PrimitiveType.Cylinder, "Mouthpiece", MouthpiecePos, new Vector3(0.02f, 0.06f, 0.02f), brass);
        mouth.transform.rotation = Quaternion.Euler(0f, 0f, 90f);   // lying on the table, pointing at the couch side
        Object.DestroyImmediate(mouth.GetComponent<Collider>());

        var hk = h.gameObject.AddComponent<Hookah>();
        hk.bowl = bowlMarker;
        hk.mouthpiece = mouth.transform;
        hk.coals = coals.ToArray();
        hk.coalLight = l;
        hk.smokeMaterial = SmokeMaterial();

        // small sign on the coffee table, readable from the gate and the couch (looking north)
        var sign = CasinoGames.MakeText(h, "Hookah_Sign", "HOOKAH\n<size=60%>hold E to inhale\nrelease E to exhale</size>",
            new Vector3(TablePos.x, 1.05f, TablePos.z), Quaternion.Euler(20f, 0f, 0f), 0.35f, new Color(1f, 0.82f, 0.4f), new Vector2(0.6f, 0.25f));
        sign.alignment = TextAlignmentOptions.Center;
    }

    // soft grey smoke: alpha-blended URP particles
    private static Material SmokeMaterial()
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(SmokeMatPath);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            AssetDatabase.CreateAsset(m, SmokeMatPath);
        }
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(SmokeTex);
        if (tex != null) m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", new Color(0.85f, 0.85f, 0.9f, 0.55f));
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);   // alpha
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(m);
        return m;
    }
}
