using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using TMPro;

// Menu "Casino/4 - Decorate the casino": turns the grey room into a small casino.
public static class CasinoDecor
{
    private const string P = "Assets/ithappy/Casino_Free/Prefabs/";
    private const string Root = "Assets/Casino";

    [MenuItem("Casino/4 - Decorate the casino", false, 4)]
    public static void Decorate()
    {
        if (GameObject.Find("Casino_Decor") != null)
        {
            EditorUtility.DisplayDialog("Casino", "Already decorated (object 'Casino_Decor' present). Delete it to start again.", "OK");
            return;
        }
        var decor = new GameObject("Casino_Decor");
        Undo.RegisterCreatedObjectUndo(decor, "Decor casino");
        Transform d = decor.transform;

        // ---------- Materials
        var carpet   = Mat("Red_Carpet", new Color(0.35f, 0.04f, 0.06f), 0f, 0.1f);
        var wall     = Mat("Burgundy_Wall",   new Color(0.16f, 0.05f, 0.07f), 0f, 0.2f);
        var ceilingM = Mat("Ceiling",        new Color(0.06f, 0.05f, 0.05f), 0f, 0.2f);
        var wood     = Mat("Dark_Wood",     new Color(0.22f, 0.11f, 0.05f), 0f, 0.55f);
        var gold     = Mat("Gold",             new Color(0.95f, 0.72f, 0.25f), 1f, 0.8f);
        var black    = Mat("Glossy_Black",  new Color(0.03f, 0.03f, 0.03f), 0.2f, 0.85f);
        var leather  = Mat("Red_Leather",     new Color(0.45f, 0.05f, 0.05f), 0f, 0.5f);
        var ledGold  = Emissive("Gold_LED",    new Color(1f, 0.65f, 0.2f), 3f);
        var ledPink  = Emissive("Pink_LED",  new Color(1f, 0.15f, 0.55f), 3f);
        var ledLamp  = Emissive("Spot_Ceiling", new Color(1f, 0.85f, 0.6f), 4f);

        // ---------- Existing floor and walls
        SetMat("Plane", carpet);
        Rename("Cube",  "North_Wall",        wall);
        Rename("Cube2", "East_Wall",         wall);
        Rename("Cube3", "West_Wall",       wall);
        Rename("Cube4", "Left_South_Wall",  wall);
        Rename("Cube5", "Right_South_Wall",  wall);

        // ---------- Structure: ceiling, lintel, baseboards and LED strips
        var structure = Group(d, "Structure");
        Box(structure, "Ceiling", new Vector3(0f, 3.6f, 0f), new Vector3(15.2f, 0.2f, 10.2f), ceilingM);
        Box(structure, "Entrance_Lintel", new Vector3(-0.125f, 3.05f, -5f), new Vector3(3.25f, 0.9f, 0.2f), wall);
        // golden baseboards
        Box(structure, "North_Baseboard",  new Vector3(0f, 0.05f, 4.88f),   new Vector3(15f, 0.1f, 0.04f), gold, false);
        Box(structure, "East_Baseboard",   new Vector3(7.38f, 0.05f, 0f),   new Vector3(0.04f, 0.1f, 10f), gold, false);
        Box(structure, "West_Baseboard", new Vector3(-7.38f, 0.05f, 0f),  new Vector3(0.04f, 0.1f, 10f), gold, false);
        // LED strips at the top of the walls
        Box(structure, "North_LED",  new Vector3(0f, 3.3f, 4.88f),  new Vector3(15f, 0.05f, 0.03f), ledGold, false);
        Box(structure, "East_LED",   new Vector3(7.38f, 3.3f, 0f),  new Vector3(0.03f, 0.05f, 10f), ledGold, false);
        Box(structure, "West_LED", new Vector3(-7.38f, 3.3f, 0f), new Vector3(0.03f, 0.05f, 10f), ledGold, false);
        Box(structure, "South_LED_L", new Vector3(-4.75f, 3.3f, -4.88f), new Vector3(6f, 0.05f, 0.03f), ledPink, false);
        Box(structure, "South_LED_R", new Vector3(4.5f, 3.3f, -4.88f),  new Vector3(6f, 0.05f, 0.03f), ledPink, false);
        // golden entrance carpet towards the table
        Box(structure, "Entrance_Carpet", new Vector3(0f, 0.005f, -2f), new Vector3(1.4f, 0.01f, 6f), Mat("Gold_Carpet", new Color(0.55f, 0.38f, 0.1f), 0.3f, 0.3f), false);

        // ---------- Blackjack area: the table is moved back
        var criteres = GameObject.Find("Casino_Requirements");
        if (criteres != null)
        {
            foreach (string n in new[] { "Table_Blackjack", "Chips", "Deal_Button", "SpawnPoint_Chip" })
            {
                var c = criteres.transform.Find(n);
                if (c != null) { Undo.RecordObject(c, "Move"); c.position += new Vector3(0f, 0f, 1f); }
            }
            var btn = criteres.transform.Find("Deal_Button");
            var fx = Load(P.Replace("Prefabs/", "") + "VFX/FX_Prefabs/Confetti/Confetti_blast_multicolor.prefab");
            if (btn != null && fx != null)
            {
                var cb = btn.GetComponent<CasinoButton>();
                if (cb != null)
                {
                    var so = new SerializedObject(cb);
                    var prop = so.FindProperty("fxPrefab");
                    if (prop != null) { prop.objectReferenceValue = fx; so.ApplyModifiedProperties(); }
                }
            }
        }
        var bj = Group(d, "Zone_Blackjack");
        // golden border of the tabletop
        Box(bj, "Table_Border", new Vector3(0f, 0.745f, 2.5f), new Vector3(1.68f, 0.03f, 0.88f), gold, false);
        // stools at the ends
        Stool(bj, new Vector3(-1.15f, 0f, 2.2f), black, leather);
        Stool(bj, new Vector3(1.15f, 0f, 2.2f), black, leather);
        // dealer's cards (grabbable)
        string[] cards = { "Card_39", "Card_44", "Card_48", "Card_53" };
        for (int i = 0; i < cards.Length; i++)
        {
            var card = Place(P + "Assets/" + cards[i] + ".prefab", bj, new Vector3(-0.2f + i * 0.13f, 0.755f, 2.72f), 180f);
            if (card != null) MakeGrabbableProp(card, 0.01f);
        }
        // hanging BLACKJACK panel
        Box(bj, "Blackjack_Panel", new Vector3(0f, 2.7f, 3.6f), new Vector3(2.2f, 0.5f, 0.05f), black, false);
        Text(bj, "Blackjack_Text", "BLACKJACK", new Vector3(0f, 2.7f, 3.57f), 0f, 3.2f, new Color(1f, 0.8f, 0.3f));
        Box(bj, "Cable_G", new Vector3(-0.9f, 3.1f, 3.6f), new Vector3(0.01f, 0.3f, 0.01f), black, false);
        Box(bj, "Cable_D", new Vector3(0.9f, 3.1f, 3.6f), new Vector3(0.01f, 0.3f, 0.01f), black, false);
        // spotlight above the table
        Spot(bj, "Spot_Table", new Vector3(0f, 3.45f, 2.5f), 4.5f, 55f, new Color(1f, 0.88f, 0.7f), true);
        Box(bj, "Table_Lamp", new Vector3(0f, 3.47f, 2.5f), new Vector3(0.5f, 0.04f, 0.5f), ledLamp, false);

        // ---------- Bar along the west wall
        var bar = Group(d, "Bar");
        Box(bar, "Counter", new Vector3(-6.4f, 0.55f, 2.1f), new Vector3(0.6f, 1.1f, 3.6f), wood);
        Box(bar, "Counter_Top", new Vector3(-6.35f, 1.12f, 2.1f), new Vector3(0.75f, 0.05f, 3.7f), black);
        Box(bar, "LED_Counter", new Vector3(-6.09f, 0.08f, 2.1f), new Vector3(0.02f, 0.04f, 3.6f), ledPink, false);
        Box(bar, "Shelf_Background", new Vector3(-7.25f, 1.6f, 2.1f), new Vector3(0.3f, 0.04f, 3.4f), wood, false);
        Box(bar, "Shelf_Background_2", new Vector3(-7.25f, 2.1f, 2.1f), new Vector3(0.3f, 0.04f, 3.4f), wood, false);
        Box(bar, "Bar_Mirror", new Vector3(-7.38f, 1.85f, 2.1f), new Vector3(0.02f, 0.9f, 3.4f), Mat("Mirror", new Color(0.7f, 0.7f, 0.75f), 1f, 0.95f), false);
        Color[] bottleColors = { new Color(0.1f, 0.5f, 0.15f), new Color(0.55f, 0.3f, 0.05f), new Color(0.6f, 0.05f, 0.1f), new Color(0.15f, 0.3f, 0.7f), new Color(0.8f, 0.7f, 0.2f) };
        int k = 0;
        for (float z = 0.6f; z <= 3.6f; z += 0.3f)
        {
            for (int row = 0; row < 2; row++)
            {
                var c = bottleColors[(k++) % bottleColors.Length];
                var bm = Emissive("Bottle_" + ((k - 1) % bottleColors.Length), c, 0.6f);
                var b = Prim(bar, PrimitiveType.Cylinder, "Bottle", new Vector3(-7.25f, (row == 0 ? 1.62f : 2.12f) + 0.14f, z + (row * 0.1f)), new Vector3(0.07f, 0.14f, 0.07f), bm);
                Object.DestroyImmediate(b.GetComponent<Collider>());
            }
        }
        for (int i = 0; i < 4; i++) Stool(bar, new Vector3(-5.65f, 0f, 0.7f + i * 0.9f), black, leather, 0.8f);
        Place(P + "Assets/Fruits_01.prefab", bar, new Vector3(-6.35f, 1.145f, 3.4f), 90f);
        Place(P + "Assets/Gold_Ingot_01.prefab", bar, new Vector3(-6.35f, 1.145f, 0.9f), 30f);
        Place(P + "Assets/Gold_Ingot_02.prefab", bar, new Vector3(-6.3f, 1.145f, 1.1f), -20f);
        Text(bar, "Bar_Text", "BAR", new Vector3(-7.37f, 2.75f, 2.1f), 90f, 4f, new Color(1f, 0.25f, 0.6f));
        Spot(bar, "Spot_Bar", new Vector3(-6.3f, 3.45f, 2.1f), 4f, 75f, new Color(1f, 0.5f, 0.7f), false);

        // ---------- Lounge corner (north-east)
        var lounge = Group(d, "Lounge");
        Place(P + "Assets/Couch_05.prefab", lounge, new Vector3(4.8f, 0f, 4.35f), 180f);
        Place(P + "Assets/Table_01.prefab", lounge, new Vector3(4.8f, 0f, 3.3f), 0f);
        Place(P + "Assets/Lamp_05.prefab", lounge, new Vector3(6.9f, 0f, 4.5f), 0f);
        Box(lounge, "Lounge_Carpet", new Vector3(4.8f, 0.006f, 3.7f), new Vector3(2.6f, 0.01f, 2f), Mat("Black_Gold_Carpet", new Color(0.08f, 0.06f, 0.04f), 0.2f, 0.3f), false);

        // ---------- Cashier (south-east): the desk and the cashier are moved
        Vector3 deskTarget = new Vector3(4.6f, 0f, -3.3f);
        var desk = GameObject.Find("Desk");
        if (desk != null)
        {
            Vector3 offset = new Vector3(deskTarget.x - desk.transform.position.x, 0f, deskTarget.z - desk.transform.position.z);
            Move("Desk", offset);
            Move("Monitor_02", offset);
        }
        MoveTo("31_Cashier", new Vector3(4.6f, 0f, -4.25f), 0f);
        MoveTo("Flower_03", new Vector3(6.9f, 0f, -4.5f), 0f);
        var cashierDesk = Group(d, "Cashier");
        Place(P + "Assets/SafeBox_01.prefab", cashierDesk, new Vector3(6.9f, 0f, -3.4f), -90f);
        Place(P + "Assets/Cash_Machine_01.prefab", cashierDesk, new Vector3(4.2f, 0f, -3.3f), 0f);
        Text(cashierDesk, "Cashier_Text", "CASHIER", new Vector3(4.6f, 2.5f, -4.87f), 180f, 2.5f, new Color(1f, 0.8f, 0.3f));

        // ---------- Extra slot machines against the north wall
        var slots = Group(d, "North_Machines");
        for (int i = 0; i < 3; i++)
            Place(P + "Games/Slot_Machine_02.prefab", slots, new Vector3(-4.6f + i * 1.0f, 0f, 4.45f), 180f);

        // ---------- Entrance: sign and guard
        var entrance = Group(d, "Entrance");
        Text(entrance, "Outside_Sign", "CASINO ROYAL", new Vector3(-0.125f, 3.05f, -5.12f), 0f, 3.5f, new Color(1f, 0.75f, 0.25f));
        Text(entrance, "Inside_Sign", "GOOD LUCK", new Vector3(-0.125f, 3.05f, -4.88f), 180f, 2.5f, new Color(1f, 0.3f, 0.65f));
        Place(P + "Ready_Characters/77_Security.prefab", entrance, new Vector3(-2.4f, 0f, -5.7f), 180f);
        Box(entrance, "Outside_Red_Carpet", new Vector3(-0.125f, 0.005f, -6.5f), new Vector3(1.6f, 0.01f, 3f), carpet, false);

        // ---------- Ambient lighting
        var lights = Group(d, "Lighting");
        Vector3[] lamps = { new Vector3(-4f, 3.45f, -2.5f), new Vector3(0f, 3.45f, -2.5f), new Vector3(4f, 3.45f, -2.5f),
                            new Vector3(-3.5f, 3.45f, 2.5f), new Vector3(4f, 3.45f, 2f), new Vector3(6.3f, 3.45f, 0.4f) };
        for (int i = 0; i < lamps.Length; i++)
        {
            Box(lights, "CeilingLight_" + i, lamps[i] + new Vector3(0f, 0.02f, 0f), new Vector3(0.4f, 0.03f, 0.4f), ledLamp, false);
            var pl = new GameObject("Light_" + i).AddComponent<Light>();
            pl.transform.SetParent(lights, false);
            pl.transform.position = lamps[i] - new Vector3(0f, 0.3f, 0f);
            pl.type = LightType.Point;
            pl.range = 6f;
            pl.intensity = 1.6f;
            pl.color = new Color(1f, 0.78f, 0.55f);
            pl.shadows = LightShadows.None;
        }
        var sun = GameObject.Find("Directional Light");
        if (sun != null) { Undo.RecordObject(sun, "Sun"); sun.SetActive(false); }
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.30f, 0.22f, 0.20f);
        RenderSettings.ambientEquatorColor = new Color(0.20f, 0.12f, 0.10f);
        RenderSettings.ambientGroundColor = new Color(0.08f, 0.04f, 0.04f);

        // ---------- Post-process: bloom to make the neons glow
        AddBloom();

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Selection.activeGameObject = decor;
        Debug.Log("[Casino] Decoration done. Press Ctrl+S then go and look in the headset.");
    }

    // ================================================================== helpers
    internal static Transform Group(Transform parent, string name)
    {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        return g.transform;
    }

    internal static GameObject Prim(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material m)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = m;
        return go;
    }

    internal static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 scale, Material m, bool collider = true)
    {
        var go = Prim(parent, PrimitiveType.Cube, name, pos, scale, m);
        if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    internal static void Stool(Transform parent, Vector3 pos, Material leg, Material seat, float height = 0.65f)
    {
        var s = Group(parent, "Stool");
        s.position = pos;
        var p = Prim(s, PrimitiveType.Cylinder, "Leg", pos + new Vector3(0f, height / 2f, 0f), new Vector3(0.06f, height / 2f, 0.06f), leg);
        Prim(s, PrimitiveType.Cylinder, "Base", pos + new Vector3(0f, 0.01f, 0f), new Vector3(0.35f, 0.01f, 0.35f), leg);
        Prim(s, PrimitiveType.Cylinder, "Seat", pos + new Vector3(0f, height + 0.04f, 0f), new Vector3(0.38f, 0.04f, 0.38f), seat);
    }

    internal static GameObject Load(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);

    // Instantiates a prefab and puts it on the floor (bottom of the object at height pos.y)
    internal static GameObject Place(string path, Transform parent, Vector3 pos, float rotY)
    {
        var prefab = Load(path);
        if (prefab == null) { Debug.LogWarning("[Casino] Prefab not found: " + path); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, rotY, 0f);
        var rends = go.GetComponentsInChildren<Renderer>();
        if (rends.Length > 0)
        {
            Bounds b = rends[0].bounds;
            foreach (var r in rends) b.Encapsulate(r.bounds);
            go.transform.position += new Vector3(0f, pos.y - b.min.y, 0f);
        }
        return go;
    }

    internal static void MakeGrabbableProp(GameObject go, float mass)
    {
        if (go.GetComponentInChildren<Collider>() == null)
        {
            var col = go.AddComponent<BoxCollider>();
            CasinoSetup.FitBox(col);
            if (col.size.y < 0.004f / Mathf.Max(go.transform.lossyScale.y, 1e-4f))
                col.size = new Vector3(col.size.x, 0.004f / Mathf.Max(go.transform.lossyScale.y, 1e-4f), col.size.z);
        }
        var rb = go.GetComponent<Rigidbody>();
        if (rb == null) rb = go.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        CasinoSetup.MakeGrabbable(go, rb);
    }

    internal static void Text(Transform parent, string name, string text, Vector3 pos, float rotY, float size, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var tmp = go.AddComponent<TextMeshPro>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = color * 1.0f;
        tmp.rectTransform.sizeDelta = new Vector2(6f, 1f);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, rotY, 0f);
    }

    internal static void Spot(Transform parent, string name, Vector3 pos, float range, float angle, Color color, bool shadows)
    {
        var l = new GameObject(name).AddComponent<Light>();
        l.transform.SetParent(parent, false);
        l.transform.position = pos;
        l.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        l.type = LightType.Spot;
        l.range = range;
        l.spotAngle = angle;
        l.intensity = 6f;
        l.color = color;
        l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
    }

    internal static Material Mat(string name, Color c, float metal, float smooth)
    {
        var m = CasinoSetup.Mat(name, c);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        EditorUtility.SetDirty(m);
        return m;
    }

    internal static Material Emissive(string name, Color c, float intensity)
    {
        var m = CasinoSetup.Mat(name, c);
        m.EnableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", c * intensity);
        EditorUtility.SetDirty(m);
        return m;
    }

    internal static void SetMat(string objName, Material m)
    {
        var go = GameObject.Find(objName);
        if (go == null) return;
        var r = go.GetComponent<MeshRenderer>();
        if (r != null) { Undo.RecordObject(r, "Material"); r.sharedMaterial = m; }
    }

    internal static void Rename(string oldName, string newName, Material m)
    {
        var go = GameObject.Find(oldName);
        if (go == null) return;
        Undo.RecordObject(go, "Rename");
        go.name = newName;
        var r = go.GetComponent<MeshRenderer>();
        if (r != null) { Undo.RecordObject(r, "Material"); r.sharedMaterial = m; }
    }

    internal static void Move(string objName, Vector3 offset)
    {
        var go = GameObject.Find(objName);
        if (go == null) return;
        Undo.RecordObject(go.transform, "Move");
        go.transform.position += offset;
    }

    internal static void MoveTo(string objName, Vector3 pos, float rotY)
    {
        var go = GameObject.Find(objName);
        if (go == null) return;
        Undo.RecordObject(go.transform, "Move");
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, rotY, 0f);
    }

    internal static void AddBloom()
    {
        var vol = Object.FindFirstObjectByType<Volume>();
        if (vol != null && vol.sharedProfile != null)
        {
            var prof = vol.sharedProfile;
            if (!prof.TryGet(out Bloom bloom)) bloom = prof.Add<Bloom>(true);
            bloom.active = true;
            bloom.intensity.overrideState = true; bloom.intensity.value = 0.8f;
            bloom.threshold.overrideState = true; bloom.threshold.value = 1.0f;
            EditorUtility.SetDirty(prof);
        }
        foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
        {
            var data = cam.GetComponent<UniversalAdditionalCameraData>();
            if (data != null) { Undo.RecordObject(data, "PP"); data.renderPostProcessing = true; }
        }
    }
}
