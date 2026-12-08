using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Oculus.Interaction;
using Oculus.Interaction.HandGrab;

// Menu "Casino": automatically sets up the VR project requirements.
public static class CasinoSetup
{
    private const string Root = "Assets/Casino";
    private const string HandGrabTemplateGuid = "6ee61821e0d5b094a8d732834b365b21"; // template ISDK "Add Grab Interaction"
    private const string ChimePath = "Assets/ithappy/Casino_Free/Sound/Callum Donaldson - Casino Tones - Ascending Win Chime.wav";
    private const string AmbiencePath = Root + "/Audio/Casino_Ambience.wav";

    // ------------------------------------------------------------------ 1
    [MenuItem("Casino/1 - Install table, chips, button and sound", false, 1)]
    public static void InstallAll()
    {
        if (GameObject.Find("Casino_Requirements") != null)
        {
            EditorUtility.DisplayDialog("Casino", "Already installed (object 'Casino_Requirements' present in the scene). Delete it to start again.", "OK");
            return;
        }

        var root = new GameObject("Casino_Requirements");
        Undo.RegisterCreatedObjectUndo(root, "Installation casino");

        // Temporary blackjack table
        const float topY = 0.75f;
        GameObject table = CreateTable(root.transform, new Vector3(0f, 0f, 1.5f));
        Vector3 c = table.transform.position;

        // Grabbable chips
        var chips = new GameObject("Chips");
        chips.transform.SetParent(root.transform, false);
        Material[] mats =
        {
            Mat("Red_Chip", new Color(0.80f, 0.10f, 0.10f)),
            Mat("Blue_Chip",  new Color(0.10f, 0.25f, 0.85f)),
            Mat("Green_Chip",  new Color(0.10f, 0.60f, 0.20f)),
            Mat("Black_Chip",  new Color(0.08f, 0.08f, 0.08f)),
            Mat("White_Chip", new Color(0.92f, 0.92f, 0.92f)),
        };
        GameObject firstChip = null;
        for (int i = 0; i < mats.Length; i++)
        {
            var chip = CreateChip("Chip_" + (i + 1), mats[i], chips.transform,
                c + new Vector3(-0.30f + i * 0.12f, topY + 0.02f, -0.22f));
            if (firstChip == null) firstChip = chip;
        }
        GameObject chipPrefab = PrefabUtility.SaveAsPrefabAsset(firstChip, Root + "/Prefabs/Chip.prefab");

        // Poke button
        CreatePokeButton(root.transform, c + new Vector3(0.55f, topY + 0.06f, -0.28f), chipPrefab, c + new Vector3(0f, topY + 0.15f, -0.1f));

        // Ambience speaker (spatial audio)
        CreateSpeaker(root.transform, new Vector3(-6.8f, 0.25f, 4.3f));

        // Meta spatializer plugin
        SetSpatializer();

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Selection.activeGameObject = root;
        Debug.Log("[Casino] Setup done. Press Ctrl+S then test in the headset.");
    }

    // ------------------------------------------------------------------ 2
    [MenuItem("Casino/2 - Make the selection grabbable", false, 2)]
    public static void MakeSelectionGrabbable()
    {
        foreach (var go in Selection.gameObjects)
        {
            if (go.GetComponentInChildren<Collider>() == null)
            {
                var col = Undo.AddComponent<BoxCollider>(go);
                FitBox(col);
            }
            var rb = go.GetComponent<Rigidbody>();
            if (rb == null) rb = Undo.AddComponent<Rigidbody>(go);
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            MakeGrabbable(go, rb);
        }
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }

    [MenuItem("Casino/2 - Make the selection grabbable", true)]
    private static bool ValidateGrabbable() => Selection.gameObjects.Length > 0;

    // ------------------------------------------------------------------ 3
    [MenuItem("Casino/3 - Teleportation on the floor", false, 3)]
    public static void TeleportFloor()
    {
        var floor = GameObject.Find("Plane");
        if (floor == null)
        {
            EditorUtility.DisplayDialog("Casino", "No 'Plane' object found (the floor). Select your floor then right click > Interaction SDK > Add Teleport Interaction.", "OK");
            return;
        }
        Selection.activeGameObject = floor;
        EditorApplication.delayCall += () =>
        {
            if (!EditorApplication.ExecuteMenuItem("GameObject/Interaction SDK/Add Teleport Interaction"))
                EditorUtility.DisplayDialog("Casino", "The floor is selected: right click on it > Interaction SDK > Add Teleport Interaction.", "OK");
        };
    }

    // ================================================================== helpers
    private static GameObject CreateTable(Transform parent, Vector3 pos)
    {
        var table = new GameObject("Table_Blackjack");
        table.transform.SetParent(parent, false);
        table.transform.position = pos;

        var top = GameObject.CreatePrimitive(PrimitiveType.Cube);
        top.name = "Tabletop";
        top.transform.SetParent(table.transform, false);
        top.transform.localPosition = new Vector3(0f, 0.73f, 0f);
        top.transform.localScale = new Vector3(1.6f, 0.04f, 0.8f);
        top.GetComponent<MeshRenderer>().sharedMaterial = Mat("Green_Carpet", new Color(0.05f, 0.35f, 0.15f));

        var leg = GameObject.CreatePrimitive(PrimitiveType.Cube);
        leg.name = "Leg";
        leg.transform.SetParent(table.transform, false);
        leg.transform.localPosition = new Vector3(0f, 0.355f, 0f);
        leg.transform.localScale = new Vector3(0.3f, 0.71f, 0.3f);
        leg.GetComponent<MeshRenderer>().sharedMaterial = Mat("Wood", new Color(0.30f, 0.17f, 0.08f));
        return table;
    }

    internal static GameObject CreateChip(string name, Material mat, Transform parent, Vector3 pos)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        go.transform.SetParent(parent, true);
        go.transform.position = pos;
        go.transform.localScale = new Vector3(0.05f, 0.006f, 0.05f); // 5 cm x 1,2 cm
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.AddComponent<BoxCollider>();
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;

        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.02f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        MakeGrabbable(go, rb);
        return go;
    }

    // Same as the Interaction SDK's Quick Action "Add Grab Interaction"
    internal static void MakeGrabbable(GameObject target, Rigidbody rb)
    {
        var grabbable = target.GetComponent<Grabbable>();
        if (grabbable == null) grabbable = Undo.AddComponent<Grabbable>(target);
        grabbable.InjectOptionalTargetTransform(target.transform);
        grabbable.InjectOptionalRigidbody(rb);
        EditorUtility.SetDirty(grabbable);

        string path = AssetDatabase.GUIDToAssetPath(HandGrabTemplateGuid);
        var template = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (template == null)
        {
            Debug.LogError("[Casino] Grab template not found. Use right click > Interaction SDK > Add Grab Interaction on " + target.name);
            return;
        }
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(template, target.transform);
        Undo.RegisterCreatedObjectUndo(inst, "Grab");
        inst.name = "ISDK_HandGrabInteraction";
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.identity;
        inst.transform.localScale = Vector3.one;

        var hgi = inst.GetComponent<HandGrabInteractable>();
        if (hgi != null)
        {
            hgi.InjectRigidbody(rb);
            hgi.InjectOptionalPointableElement(grabbable);
            EditorUtility.SetDirty(hgi);
        }
        var gi = inst.GetComponent<GrabInteractable>();
        if (gi != null)
        {
            gi.InjectRigidbody(rb);
            gi.InjectOptionalPointableElement(grabbable);
            EditorUtility.SetDirty(gi);
        }
    }

    private static void CreatePokeButton(Transform parent, Vector3 pos, GameObject spawnPrefab, Vector3 spawnPos)
    {
        string prefabPath = AssetDatabase.FindAssets("OculusInteractionSamplePokeButton t:Prefab")
            .Select(AssetDatabase.GUIDToAssetPath)
            .FirstOrDefault(p => p.EndsWith("/OculusInteractionSamplePokeButton.prefab"));
        var prefab = prefabPath != null ? AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) : null;
        if (prefab == null)
        {
            Debug.LogError("[Casino] Poke button prefab not found in the Interaction SDK.");
            return;
        }

        var btn = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        btn.name = "Deal_Button";
        btn.transform.position = pos;
        btn.transform.rotation = Quaternion.Euler(45f, 0f, 0f); // tilted towards the player

        var spawn = new GameObject("SpawnPoint_Chip");
        spawn.transform.SetParent(parent, false);
        spawn.transform.position = spawnPos;

        // Spatial sound of the button
        var src = Undo.AddComponent<AudioSource>(btn);
        src.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(ChimePath);
        var spatial = Undo.AddComponent<SpatialAudioSource>(btn);
        var so = new SerializedObject(spatial);
        so.FindProperty("loop").boolValue = false;
        so.FindProperty("playOnStart").boolValue = false;
        so.ApplyModifiedProperties();

        // Button logic
        var cb = Undo.AddComponent<CasinoButton>(btn);
        var cso = new SerializedObject(cb);
        cso.FindProperty("audioSource").objectReferenceValue = src;
        cso.FindProperty("prefabToSpawn").objectReferenceValue = spawnPrefab;
        cso.FindProperty("spawnPoint").objectReferenceValue = spawn.transform;
        cso.ApplyModifiedProperties();

        // Poke -> CasinoButton.Press
        var poke = btn.GetComponentInChildren<PokeInteractable>(true);
        if (poke == null)
        {
            Debug.LogError("[Casino] No PokeInteractable in the button.");
            return;
        }
        var wrapper = Undo.AddComponent<InteractableUnityEventWrapper>(btn);
        wrapper.InjectAllInteractableUnityEventWrapper(poke);
        UnityEventTools.AddPersistentListener(wrapper.WhenSelect, cb.Press);
        EditorUtility.SetDirty(wrapper);
    }

    private static void CreateSpeaker(Transform parent, Vector3 pos)
    {
        var sp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        sp.name = "Ambience_Speaker";
        sp.transform.SetParent(parent, false);
        sp.transform.position = pos;
        sp.transform.localScale = new Vector3(0.3f, 0.5f, 0.3f);
        sp.GetComponent<MeshRenderer>().sharedMaterial = Mat("Speaker", new Color(0.05f, 0.05f, 0.05f));

        var src = sp.AddComponent<AudioSource>();
        src.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AmbiencePath);
        src.volume = 0.7f;
        var spatial = sp.AddComponent<SpatialAudioSource>();
        var so = new SerializedObject(spatial);
        so.FindProperty("loop").boolValue = true;
        so.FindProperty("playOnStart").boolValue = true;
        so.FindProperty("maxDistance").floatValue = 12f;
        so.ApplyModifiedProperties();
    }

    private static void SetSpatializer()
    {
        var names = AudioSettings.GetSpatializerPluginNames();
        var meta = names.FirstOrDefault(n => n.ToLower().Contains("meta") || n.ToLower().Contains("oculus"));
        if (meta != null)
        {
            AudioSettings.SetSpatializerPluginName(meta);
            Debug.Log("[Casino] Spatializer audio : " + meta);
        }
        else
        {
            Debug.LogWarning("[Casino] Meta spatializer plugin not found. Available plugins: " + string.Join(", ", names));
        }
    }

    internal static Material Mat(string name, Color color)
    {
        string path = Root + "/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        m = new Material(shader);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        m.color = color;
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    internal static void FitBox(BoxCollider col)
    {
        var rends = col.GetComponentsInChildren<Renderer>();
        if (rends.Length == 0) return;
        Bounds b = rends[0].bounds;
        foreach (var r in rends) b.Encapsulate(r.bounds);
        var t = col.transform;
        col.center = t.InverseTransformPoint(b.center);
        Vector3 s = t.lossyScale;
        col.size = new Vector3(b.size.x / Mathf.Max(s.x, 1e-4f), b.size.y / Mathf.Max(s.y, 1e-4f), b.size.z / Mathf.Max(s.z, 1e-4f));
    }
}
