using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using Oculus.Interaction;
using ithappy.Casino;
using D = CasinoDecor;

// Menu "Casino/11": livelier NPCs (varied outfits, head that follows the player, more walkers),
// seated players playing by themselves at some machines, and the PLAY button placed on the machines' real button.
public static class CasinoLife
{
    private const string P = "Assets/ithappy/Casino_Free/Prefabs/Ready_Characters/";
    private const string A = "Assets/ithappy/Casino_Free/Animations/";
    private static readonly string[] Staff = { "Cashier", "Security", "Guard", "Hostess", "Attendant", "Barman" };

    [MenuItem("Casino/11 - Living NPCs + real machine button", false, 11)]
    public static void Run()
    {
        var idle = Load(A + "Animation_Controllers/Idle.anim");
        var look = Load(A + "Animation_Controllers/Idle_LookAround.anim");
        var walk = Load(A + "Adult/Adult_Walk.anim");
        var call = Load(A + "Adult/Adult_Security_Call.anim");

        int seated = SeatSlotPlayers();
        int buttons = MoveButtonsToConsole();
        if (GameObject.Find("More_NPCs") == null) MoreNpcs(idle, look, call, walk);
        int npcs = ConfigureAll();

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[Casino] " + npcs + " NPCs set up, " + seated + " players seated at machines, " + buttons + " PLAY buttons moved. Press Ctrl+S.");
    }

    private static AnimationClip Load(string path) => AssetDatabase.LoadAssetAtPath<AnimationClip>(path);

    // ------------------------------------------------------------------ outfits and behaviours
    private static int ConfigureAll()
    {
        var all = Object.FindObjectsByType<NpcAnimator>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID);
        for (int i = 0; i < all.Length; i++)
        {
            var npc = all[i];
            Undo.RecordObject(npc, "NPC");
            bool staff = Staff.Any(s => npc.name.Contains(s));
            npc.randomizeSkin = !staff;
            npc.skinSeed = 1000 + i * 7919;
            npc.lookAtPlayer = true;
            npc.idleSwitchRange = new Vector2(4f, 9f);
            EditorUtility.SetDirty(npc);
        }
        return all.Length;
    }

    private static GameObject Spawn(Transform parent, string prefab, string name, Vector3 pos, float rotY)
    {
        var go = D.Place(P + prefab + ".prefab", parent, pos, rotY);
        if (go == null) return null;
        go.name = name;
        Strip(go);
        return go;
    }

    // removes the pack's control scripts (3_Actor is a character playable with the keyboard)
    private static void Strip(GameObject go)
    {
        if (PrefabUtility.IsAnyPrefabInstanceRoot(go))
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true))
            if (!(mb is NpcAnimator)) Object.DestroyImmediate(mb);
        foreach (var cc in go.GetComponentsInChildren<CharacterController>(true)) Object.DestroyImmediate(cc);
        foreach (var cam in go.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(cam.gameObject);
    }

    private static NpcAnimator Walker(Transform parent, string prefab, string name, Vector3[] points, AnimationClip walk, params AnimationClip[] idles)
    {
        var go = Spawn(parent, prefab, name, points[0], 0f);
        if (go == null) return null;
        var npc = go.AddComponent<NpcAnimator>();
        npc.idleClips = idles.Where(c => c != null).ToArray();
        npc.walkClip = walk;
        npc.waypoints = points;
        npc.pauseRange = new Vector2(2f, 5f);
        return npc;
    }

    private static NpcAnimator Stander(Transform parent, string prefab, string name, Vector3 pos, float rotY, params AnimationClip[] idles)
    {
        var go = Spawn(parent, prefab, name, pos, rotY);
        if (go == null) return null;
        var npc = go.AddComponent<NpcAnimator>();
        npc.idleClips = idles.Where(c => c != null).ToArray();
        return npc;
    }

    private static void MoreNpcs(AnimationClip idle, AnimationClip look, AnimationClip call, AnimationClip walk)
    {
        var root = new GameObject("More_NPCs");
        Undo.RegisterCreatedObjectUndo(root, "NPC");
        var t = root.transform;
        Walker(t, "3_Actor", "Entrance_Visitor", new[] { new Vector3(0.9f, 0f, -8.4f), new Vector3(0.9f, 0f, -2.6f), new Vector3(-0.9f, 0f, -2.6f), new Vector3(-0.9f, 0f, -8.4f) }, walk, look, idle);
        Walker(t, "209", "Bar_Regular", new[] { new Vector3(-4.6f, 0f, 3.9f), new Vector3(-4.6f, 0f, 0.3f), new Vector3(-5.15f, 0f, 0.3f) }, walk, idle, look);
        Walker(t, "200", "Tables_Walker", new[] { new Vector3(-1.4f, 0f, 6.5f), new Vector3(1.4f, 0f, 6.5f), new Vector3(1.4f, 0f, 9.8f), new Vector3(-1.4f, 0f, 9.8f) }, walk, look, idle);
        Walker(t, "3_Actor", "Lounge_Walker", new[] { new Vector3(3.6f, 0f, 1.9f), new Vector3(5.8f, 0f, 1.9f), new Vector3(5.8f, 0f, -1.9f) }, walk, look, call);
        Stander(t, "3_Actor", "Telephone_Hall", new Vector3(2.4f, 0f, -5.7f), -150f, call, idle);
        Stander(t, "209", "Roulette_Onlooker", new Vector3(4.5f, 0f, 7.2f), -15f, look, idle);
        Stander(t, "3_Actor", "Fan_Blackjack", new Vector3(-5.0f, 0f, 7.6f), 40f, idle, look);
    }

    // ------------------------------------------------------------------ players seated at the machines
    private static int SeatSlotPlayers()
    {
        string[] prefabs = { "209", "200", "3_Actor" };
        var games = Object.FindObjectsByType<SlotMachinePlay>(FindObjectsSortMode.InstanceID)
            .OrderBy(g => g.transform.position.x).ThenBy(g => g.transform.position.z).ToList();
        int seated = 0;
        for (int i = 0; i < games.Count && seated < 6; i++)
        {
            if (i % 3 != 1) continue;
            var machine = games[i].GetComponentInParent<PresetUVSlotMachine>();
            if (machine == null) continue;
            var point = machine.GetComponentsInChildren<Transform>(true).FirstOrDefault(c => c.name == "CharacterPoint");
            if (point == null || point.GetComponentInChildren<Animator>(true) != null) continue;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(P + prefabs[seated % prefabs.Length] + ".prefab");
            if (prefab == null) continue;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, point);
            Undo.RegisterCreatedObjectUndo(go, "Seated player");
            go.name = "Seated_Player_" + (seated + 1);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            Strip(go);
            var npc = go.AddComponent<NpcAnimator>();   // only for the outfit and the gaze (the pack animates the body)
            npc.idleClips = new AnimationClip[0];
            // the machine plays by itself with this player: our PLAY button is removed
            Undo.DestroyObjectImmediate(games[i].gameObject);
            seated++;
        }
        return seated;
    }

    // ------------------------------------------------------------------ PLAY button on the console
    private static int MoveButtonsToConsole()
    {
        Physics.SyncTransforms();
        int moved = 0;
        foreach (var game in Object.FindObjectsByType<SlotMachinePlay>(FindObjectsSortMode.None))
        {
            var machine = game.GetComponentInParent<PresetUVSlotMachine>();
            Transform m = machine != null ? machine.transform : game.transform.parent;
            var btn = game.transform.Find("Play_Button");
            if (m == null || btn == null) continue;

            Vector3 f = m.forward; f.y = 0f; f.Normalize();
            float best = float.MaxValue;
            Vector3 edge = Vector3.zero;
            for (float y = 0.7f; y <= 1.35f; y += 0.02f)
            {
                Vector3 origin = m.position + f * 1.3f + Vector3.up * y;
                foreach (var hit in Physics.RaycastAll(origin, -f, 2.5f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (!hit.collider.transform.IsChildOf(m)) continue;
                    if (hit.distance < best) { best = hit.distance; edge = hit.point; }
                }
            }
            if (best == float.MaxValue) continue;

            Vector3 pos = edge - f * 0.07f;
            Vector3 normal = Vector3.up;
            foreach (var hit in Physics.RaycastAll(pos + Vector3.up * 0.4f, Vector3.down, 0.6f, ~0, QueryTriggerInteraction.Ignore)
                         .OrderBy(h => h.distance))
            {
                if (!hit.collider.transform.IsChildOf(m)) continue;
                pos = hit.point;
                normal = hit.normal;
                break;
            }

            Undo.RecordObject(btn, "Button");
            float pitch = Mathf.Asin(Mathf.Clamp(normal.y, -1f, 1f)) * Mathf.Rad2Deg;
            btn.rotation = Quaternion.LookRotation(-f) * Quaternion.Euler(pitch, 0f, 0f);
            btn.position = pos + normal * 0.008f;
            Resize(btn.gameObject, 0.11f);

            foreach (var old in btn.GetComponentsInChildren<Transform>(true).Where(c => c.name == "Ray").ToList())
                Undo.DestroyObjectImmediate(old.gameObject);
            CasinoFix3.AddRay(btn.gameObject, game.Play);
            moved++;
        }
        return moved;
    }

    private static void Resize(GameObject btn, float wanted)
    {
        var panel = btn.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "ButtonPanel");
        if (panel == null) return;
        Bounds b = panel.bounds;
        float width = Mathf.Max(b.size.x, b.size.z);
        if (width > 0.001f) btn.transform.localScale *= wanted / width;
    }
}
