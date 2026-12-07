using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using TMPro;

// Menu "Casino/4 - Decorer le casino" : transforme la salle grise en petit casino.
public static class CasinoDecor
{
    private const string P = "Assets/ithappy/Casino_Free/Prefabs/";
    private const string Root = "Assets/Casino";

    [MenuItem("Casino/4 - Decorer le casino", false, 4)]
    public static void Decorate()
    {
        if (GameObject.Find("Casino_Decor") != null)
        {
            EditorUtility.DisplayDialog("Casino", "Deja decore (objet 'Casino_Decor' present). Supprime-le pour recommencer.", "OK");
            return;
        }
        var decor = new GameObject("Casino_Decor");
        Undo.RegisterCreatedObjectUndo(decor, "Decor casino");
        Transform d = decor.transform;

        // ---------- Materiaux
        var carpet   = Mat("Moquette_Rouge", new Color(0.35f, 0.04f, 0.06f), 0f, 0.1f);
        var wall     = Mat("Mur_Bordeaux",   new Color(0.16f, 0.05f, 0.07f), 0f, 0.2f);
        var ceilingM = Mat("Plafond",        new Color(0.06f, 0.05f, 0.05f), 0f, 0.2f);
        var wood     = Mat("Bois_Fonce",     new Color(0.22f, 0.11f, 0.05f), 0f, 0.55f);
        var gold     = Mat("Or",             new Color(0.95f, 0.72f, 0.25f), 1f, 0.8f);
        var black    = Mat("Noir_Brillant",  new Color(0.03f, 0.03f, 0.03f), 0.2f, 0.85f);
        var leather  = Mat("Cuir_Rouge",     new Color(0.45f, 0.05f, 0.05f), 0f, 0.5f);
        var ledGold  = Emissive("LED_Or",    new Color(1f, 0.65f, 0.2f), 3f);
        var ledPink  = Emissive("LED_Rose",  new Color(1f, 0.15f, 0.55f), 3f);
        var ledLamp  = Emissive("Spot_Plafond", new Color(1f, 0.85f, 0.6f), 4f);

        // ---------- Sol et murs existants
        SetMat("Plane", carpet);
        Rename("Cube",  "Mur_Nord",        wall);
        Rename("Cube2", "Mur_Est",         wall);
        Rename("Cube3", "Mur_Ouest",       wall);
        Rename("Cube4", "Mur_Sud_Gauche",  wall);
        Rename("Cube5", "Mur_Sud_Droite",  wall);

        // ---------- Structure : plafond, linteau, plinthes et bandeaux LED
        var structure = Group(d, "Structure");
        Box(structure, "Plafond", new Vector3(0f, 3.6f, 0f), new Vector3(15.2f, 0.2f, 10.2f), ceilingM);
        Box(structure, "Linteau_Entree", new Vector3(-0.125f, 3.05f, -5f), new Vector3(3.25f, 0.9f, 0.2f), wall);
        // plinthes dorees
        Box(structure, "Plinthe_Nord",  new Vector3(0f, 0.05f, 4.88f),   new Vector3(15f, 0.1f, 0.04f), gold, false);
        Box(structure, "Plinthe_Est",   new Vector3(7.38f, 0.05f, 0f),   new Vector3(0.04f, 0.1f, 10f), gold, false);
        Box(structure, "Plinthe_Ouest", new Vector3(-7.38f, 0.05f, 0f),  new Vector3(0.04f, 0.1f, 10f), gold, false);
        // bandeaux LED en haut des murs
        Box(structure, "LED_Nord",  new Vector3(0f, 3.3f, 4.88f),  new Vector3(15f, 0.05f, 0.03f), ledGold, false);
        Box(structure, "LED_Est",   new Vector3(7.38f, 3.3f, 0f),  new Vector3(0.03f, 0.05f, 10f), ledGold, false);
        Box(structure, "LED_Ouest", new Vector3(-7.38f, 3.3f, 0f), new Vector3(0.03f, 0.05f, 10f), ledGold, false);
        Box(structure, "LED_Sud_G", new Vector3(-4.75f, 3.3f, -4.88f), new Vector3(6f, 0.05f, 0.03f), ledPink, false);
        Box(structure, "LED_Sud_D", new Vector3(4.5f, 3.3f, -4.88f),  new Vector3(6f, 0.05f, 0.03f), ledPink, false);
        // tapis d'entree dore vers la table
        Box(structure, "Tapis_Entree", new Vector3(0f, 0.005f, -2f), new Vector3(1.4f, 0.01f, 6f), Mat("Tapis_Or", new Color(0.55f, 0.38f, 0.1f), 0.3f, 0.3f), false);

        // ---------- Zone blackjack : on recule la table vers le fond
        var criteres = GameObject.Find("Casino_Criteres");
        if (criteres != null)
        {
            foreach (string n in new[] { "Table_Blackjack", "Jetons", "Bouton_Distribuer", "PointApparition_Jeton" })
            {
                var c = criteres.transform.Find(n);
                if (c != null) { Undo.RecordObject(c, "Move"); c.position += new Vector3(0f, 0f, 1f); }
            }
            var btn = criteres.transform.Find("Bouton_Distribuer");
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
        // bordure doree du plateau
        Box(bj, "Bordure_Table", new Vector3(0f, 0.745f, 2.5f), new Vector3(1.68f, 0.03f, 0.88f), gold, false);
        // tabourets aux extremites
        Stool(bj, new Vector3(-1.15f, 0f, 2.2f), black, leather);
        Stool(bj, new Vector3(1.15f, 0f, 2.2f), black, leather);
        // cartes du croupier (grabbables)
        string[] cards = { "Card_39", "Card_44", "Card_48", "Card_53" };
        for (int i = 0; i < cards.Length; i++)
        {
            var card = Place(P + "Assets/" + cards[i] + ".prefab", bj, new Vector3(-0.2f + i * 0.13f, 0.755f, 2.72f), 180f);
            if (card != null) MakeGrabbableProp(card, 0.01f);
        }
        // panneau BLACKJACK suspendu
        Box(bj, "Panneau_Blackjack", new Vector3(0f, 2.7f, 3.6f), new Vector3(2.2f, 0.5f, 0.05f), black, false);
        Text(bj, "Texte_Blackjack", "BLACKJACK", new Vector3(0f, 2.7f, 3.57f), 0f, 3.2f, new Color(1f, 0.8f, 0.3f));
        Box(bj, "Cable_G", new Vector3(-0.9f, 3.1f, 3.6f), new Vector3(0.01f, 0.3f, 0.01f), black, false);
        Box(bj, "Cable_D", new Vector3(0.9f, 3.1f, 3.6f), new Vector3(0.01f, 0.3f, 0.01f), black, false);
        // spot au-dessus de la table
        Spot(bj, "Spot_Table", new Vector3(0f, 3.45f, 2.5f), 4.5f, 55f, new Color(1f, 0.88f, 0.7f), true);
        Box(bj, "Lampe_Table", new Vector3(0f, 3.47f, 2.5f), new Vector3(0.5f, 0.04f, 0.5f), ledLamp, false);

        // ---------- Bar le long du mur ouest
        var bar = Group(d, "Bar");
        Box(bar, "Comptoir", new Vector3(-6.4f, 0.55f, 2.1f), new Vector3(0.6f, 1.1f, 3.6f), wood);
        Box(bar, "Comptoir_Dessus", new Vector3(-6.35f, 1.12f, 2.1f), new Vector3(0.75f, 0.05f, 3.7f), black);
        Box(bar, "Comptoir_LED", new Vector3(-6.09f, 0.08f, 2.1f), new Vector3(0.02f, 0.04f, 3.6f), ledPink, false);
        Box(bar, "Etagere_Fond", new Vector3(-7.25f, 1.6f, 2.1f), new Vector3(0.3f, 0.04f, 3.4f), wood, false);
        Box(bar, "Etagere_Fond_2", new Vector3(-7.25f, 2.1f, 2.1f), new Vector3(0.3f, 0.04f, 3.4f), wood, false);
        Box(bar, "Miroir_Bar", new Vector3(-7.38f, 1.85f, 2.1f), new Vector3(0.02f, 0.9f, 3.4f), Mat("Miroir", new Color(0.7f, 0.7f, 0.75f), 1f, 0.95f), false);
        Color[] bottleColors = { new Color(0.1f, 0.5f, 0.15f), new Color(0.55f, 0.3f, 0.05f), new Color(0.6f, 0.05f, 0.1f), new Color(0.15f, 0.3f, 0.7f), new Color(0.8f, 0.7f, 0.2f) };
        int k = 0;
        for (float z = 0.6f; z <= 3.6f; z += 0.3f)
        {
            for (int row = 0; row < 2; row++)
            {
                var c = bottleColors[(k++) % bottleColors.Length];
                var bm = Emissive("Bouteille_" + ((k - 1) % bottleColors.Length), c, 0.6f);
                var b = Prim(bar, PrimitiveType.Cylinder, "Bouteille", new Vector3(-7.25f, (row == 0 ? 1.62f : 2.12f) + 0.14f, z + (row * 0.1f)), new Vector3(0.07f, 0.14f, 0.07f), bm);
                Object.DestroyImmediate(b.GetComponent<Collider>());
            }
        }
        for (int i = 0; i < 4; i++) Stool(bar, new Vector3(-5.65f, 0f, 0.7f + i * 0.9f), black, leather, 0.8f);
        Place(P + "Assets/Fruits_01.prefab", bar, new Vector3(-6.35f, 1.145f, 3.4f), 90f);
        Place(P + "Assets/Gold_Ingot_01.prefab", bar, new Vector3(-6.35f, 1.145f, 0.9f), 30f);
        Place(P + "Assets/Gold_Ingot_02.prefab", bar, new Vector3(-6.3f, 1.145f, 1.1f), -20f);
        Text(bar, "Texte_Bar", "BAR", new Vector3(-7.37f, 2.75f, 2.1f), 90f, 4f, new Color(1f, 0.25f, 0.6f));
        Spot(bar, "Spot_Bar", new Vector3(-6.3f, 3.45f, 2.1f), 4f, 75f, new Color(1f, 0.5f, 0.7f), false);

        // ---------- Coin salon (nord-est)
        var salon = Group(d, "Salon");
        Place(P + "Assets/Couch_05.prefab", salon, new Vector3(4.8f, 0f, 4.35f), 180f);
        Place(P + "Assets/Table_01.prefab", salon, new Vector3(4.8f, 0f, 3.3f), 0f);
        Place(P + "Assets/Lamp_05.prefab", salon, new Vector3(6.9f, 0f, 4.5f), 0f);
        Box(salon, "Tapis_Salon", new Vector3(4.8f, 0.006f, 3.7f), new Vector3(2.6f, 0.01f, 2f), Mat("Tapis_Noir_Or", new Color(0.08f, 0.06f, 0.04f), 0.2f, 0.3f), false);

        // ---------- Caisse (sud-est) : on deplace le bureau et le caissier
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
        var caisse = Group(d, "Caisse");
        Place(P + "Assets/SafeBox_01.prefab", caisse, new Vector3(6.9f, 0f, -3.4f), -90f);
        Place(P + "Assets/Cash_Machine_01.prefab", caisse, new Vector3(4.2f, 0f, -3.3f), 0f);
        Text(caisse, "Texte_Caisse", "CAISSE", new Vector3(4.6f, 2.5f, -4.87f), 180f, 2.5f, new Color(1f, 0.8f, 0.3f));

        // ---------- Machines a sous supplementaires contre le mur nord
        var slots = Group(d, "Machines_Nord");
        for (int i = 0; i < 3; i++)
            Place(P + "Games/Slot_Machine_02.prefab", slots, new Vector3(-4.6f + i * 1.0f, 0f, 4.45f), 180f);

        // ---------- Entree : enseigne et vigile
        var entree = Group(d, "Entree");
        Text(entree, "Enseigne_Exterieur", "CASINO ROYAL", new Vector3(-0.125f, 3.05f, -5.12f), 0f, 3.5f, new Color(1f, 0.75f, 0.25f));
        Text(entree, "Enseigne_Interieur", "BONNE CHANCE", new Vector3(-0.125f, 3.05f, -4.88f), 180f, 2.5f, new Color(1f, 0.3f, 0.65f));
        Place(P + "Ready_Characters/77_Security.prefab", entree, new Vector3(-2.4f, 0f, -5.7f), 180f);
        Box(entree, "Tapis_Rouge_Exterieur", new Vector3(-0.125f, 0.005f, -6.5f), new Vector3(1.6f, 0.01f, 3f), carpet, false);

        // ---------- Eclairage d'ambiance
        var lights = Group(d, "Eclairage");
        Vector3[] lamps = { new Vector3(-4f, 3.45f, -2.5f), new Vector3(0f, 3.45f, -2.5f), new Vector3(4f, 3.45f, -2.5f),
                            new Vector3(-3.5f, 3.45f, 2.5f), new Vector3(4f, 3.45f, 2f), new Vector3(6.3f, 3.45f, 0.4f) };
        for (int i = 0; i < lamps.Length; i++)
        {
            Box(lights, "Plafonnier_" + i, lamps[i] + new Vector3(0f, 0.02f, 0f), new Vector3(0.4f, 0.03f, 0.4f), ledLamp, false);
            var pl = new GameObject("Lumiere_" + i).AddComponent<Light>();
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

        // ---------- Post-process : bloom pour faire briller les neons
        AddBloom();

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Selection.activeGameObject = decor;
        Debug.Log("[Casino] Decoration terminee. Fais Ctrl+S puis va voir dans le casque.");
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
        var s = Group(parent, "Tabouret");
        s.position = pos;
        var p = Prim(s, PrimitiveType.Cylinder, "Pied", pos + new Vector3(0f, height / 2f, 0f), new Vector3(0.06f, height / 2f, 0.06f), leg);
        Prim(s, PrimitiveType.Cylinder, "Base", pos + new Vector3(0f, 0.01f, 0f), new Vector3(0.35f, 0.01f, 0.35f), leg);
        Prim(s, PrimitiveType.Cylinder, "Assise", pos + new Vector3(0f, height + 0.04f, 0f), new Vector3(0.38f, 0.04f, 0.38f), seat);
    }

    internal static GameObject Load(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);

    // Instancie un prefab et le pose au sol (bas de l'objet a la hauteur pos.y)
    internal static GameObject Place(string path, Transform parent, Vector3 pos, float rotY)
    {
        var prefab = Load(path);
        if (prefab == null) { Debug.LogWarning("[Casino] Prefab introuvable : " + path); return null; }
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
        if (r != null) { Undo.RecordObject(r, "Mat"); r.sharedMaterial = m; }
    }

    internal static void Rename(string oldName, string newName, Material m)
    {
        var go = GameObject.Find(oldName);
        if (go == null) return;
        Undo.RecordObject(go, "Rename");
        go.name = newName;
        var r = go.GetComponent<MeshRenderer>();
        if (r != null) { Undo.RecordObject(r, "Mat"); r.sharedMaterial = m; }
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
