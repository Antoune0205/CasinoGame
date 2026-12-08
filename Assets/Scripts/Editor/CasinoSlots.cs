using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ithappy.Casino;
using D = CasinoDecor;

// Menu "Casino/12" : grand ecran de jeu des machines a sous (comme l'ATM) + tabourets hauts devant les machines.
// Relancable sans risque : supprime et reconstruit l'ecran et les tabourets.
public static class CasinoSlots
{
    private const string MatDir = "Assets/Casino/Materials/";

    [MenuItem("Casino/12 - Ecran plein des machines + tabourets", false, 12)]
    public static void Run()
    {
        foreach (var old in Object.FindObjectsByType<SlotScreen>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            Undo.DestroyObjectImmediate(old.gameObject);
        var oldStools = GameObject.Find("Tabourets_Machines");
        if (oldStools != null) Undo.DestroyObjectImmediate(oldStools);

        Vector3 hips = MeasureSeatedHips();
        float seatTop = Mathf.Clamp(hips.y - 0.1f, 0.55f, 0.85f);
        Debug.Log("[Casino] Hanches assises a " + hips.y.ToString("0.00") + " m -> assise des tabourets a " + seatTop.ToString("0.00") + " m");

        int stools = BuildStoolsAndSeats(hips, seatTop);
        BuildScreen();
        PlayLabels();

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        Debug.Log("[Casino] Ecran plein des machines cree, " + stools + " tabourets places. Scene sauvegardee.");
    }

    // ------------------------------------------------------------------ hauteur des hanches assis
    private static Vector3 MeasureSeatedHips()
    {
        Vector3 fallback = new Vector3(0f, 0.68f, 0f);
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/ithappy/Casino_Free/Animations/Adult/Adult_Slot_Sitting.anim");
        var player = Object.FindObjectsByType<Animator>(FindObjectsSortMode.None)
            .FirstOrDefault(a => a.isHuman && a.transform.parent != null && a.transform.parent.name == "CharacterPoint");
        if (clip == null || player == null) return fallback;
        var hipsBone = player.GetBoneTransform(HumanBodyBones.Hips);
        if (hipsBone == null) return fallback;
        Vector3 local = fallback;
        try
        {
            AnimationMode.StartAnimationMode();
            AnimationMode.BeginSampling();
            AnimationMode.SampleAnimationClip(player.gameObject, clip, clip.length * 0.5f);
            AnimationMode.EndSampling();
            local = player.transform.parent.InverseTransformPoint(hipsBone.position);
        }
        finally { AnimationMode.StopAnimationMode(); }
        if (local.y < 0.3f || local.y > 1.1f) return fallback;
        return local;
    }

    // ------------------------------------------------------------------ tabourets + places du joueur
    private static int BuildStoolsAndSeats(Vector3 hips, float seatTop)
    {
        var leg = D.Mat("Tabouret_Chrome", new Color(0.75f, 0.75f, 0.78f), 0.9f, 0.8f);
        var seat = D.Mat("Tabouret_Cuir_Rouge", new Color(0.55f, 0.05f, 0.08f), 0.1f, 0.55f);
        var root = new GameObject("Tabourets_Machines");
        Undo.RegisterCreatedObjectUndo(root, "Tabourets");

        var machines = Object.FindObjectsByType<PresetUVSlotMachine>(FindObjectsSortMode.None)
            .Where(m => PrefabUtility.IsOutermostPrefabInstanceRoot(m.gameObject) || PrefabUtility.GetNearestPrefabInstanceRoot(m.gameObject) == null)
            .Where(m => !m.name.Contains("_Spin") && !m.name.Contains("Fish")).ToList();
        int count = 0;
        var done = new HashSet<PresetUVSlotMachine>();
        var handled = new HashSet<SlotMachinePlay>();
        foreach (var m in machines)
        {
            if (!done.Add(m)) continue;
            Vector3 f = m.transform.forward; f.y = 0f; f.Normalize();
            var cp = m.GetComponentsInChildren<Transform>(true).FirstOrDefault(c => c.name == "CharacterPoint");
            Vector3 basePos = cp != null ? cp.position : m.transform.position + f * 0.75f;
            Quaternion rot = cp != null ? cp.rotation : Quaternion.LookRotation(-f);
            Vector3 stoolPos = basePos + rot * new Vector3(hips.x, 0f, hips.z) - Vector3.up * (basePos.y - m.transform.position.y);
            stoolPos.y = m.transform.position.y;
            HighStool(root.transform, "Tabouret_" + m.name, stoolPos, leg, seat, seatTop, f);
            count++;

            var game = m.GetComponentInChildren<SlotMachinePlay>(true);
            if (game != null) { SetupSeat(game, m.transform, f, stoolPos, seatTop); handled.Add(game); }
        }

        // machines sans rouleaux du pack (ex : aquarium) : direction donnee par le bouton PLAY
        foreach (var game in Object.FindObjectsByType<SlotMachinePlay>(FindObjectsSortMode.None))
        {
            if (handled.Contains(game)) continue;
            Transform m = game.transform.parent != null ? game.transform.parent : game.transform;
            var btn = game.transform.Find("Bouton_Play");
            Vector3 f = btn != null ? btn.position - m.position : m.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 1e-4f) f = m.forward;
            f.Normalize();
            float edge = btn != null ? Vector3.Dot(btn.position - m.position, f) + 0.07f : 0.45f;
            Vector3 stoolPos = new Vector3(m.position.x, m.position.y, m.position.z) + f * (edge + 0.45f);
            HighStool(root.transform, "Tabouret_" + m.name, stoolPos, leg, seat, seatTop, f);
            SetupSeat(game, m, f, stoolPos, seatTop);
            count++;
        }
        return count;
    }

    private static void HighStool(Transform parent, string name, Vector3 pos, Material leg, Material seat, float top, Vector3 f)
    {
        var s = new GameObject(name).transform;
        s.SetParent(parent, false);
        s.position = pos;
        s.rotation = Quaternion.LookRotation(-f);
        Part(s, PrimitiveType.Cylinder, "Pied", new Vector3(0f, top / 2f, 0f), new Vector3(0.05f, top / 2f, 0.05f), leg);
        Part(s, PrimitiveType.Cylinder, "Base", new Vector3(0f, 0.012f, 0f), new Vector3(0.36f, 0.012f, 0.36f), leg);
        Part(s, PrimitiveType.Cylinder, "Repose_Pieds", new Vector3(0f, 0.3f, 0f), new Vector3(0.3f, 0.008f, 0.3f), leg);
        Part(s, PrimitiveType.Cylinder, "Assise", new Vector3(0f, top - 0.03f, 0f), new Vector3(0.4f, 0.04f, 0.4f), seat);
        Part(s, PrimitiveType.Cube, "Dossier", new Vector3(0f, top + 0.17f, -0.17f), new Vector3(0.34f, 0.26f, 0.04f), seat);
        Part(s, PrimitiveType.Cylinder, "Tige_Dossier", new Vector3(0f, top + 0.04f, -0.17f), new Vector3(0.03f, 0.06f, 0.03f), leg);
    }

    private static void Part(Transform parent, PrimitiveType type, string name, Vector3 local, Vector3 scale, Material m)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = local;
        go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = m;
        Object.DestroyImmediate(go.GetComponent<Collider>());   // ne bloque ni le joueur ni la teleportation
    }

    private static void SetupSeat(SlotMachinePlay game, Transform m, Vector3 f, Vector3 stoolPos, float seatTop)
    {
        foreach (var n in new[] { "Ecran_Ancre", "Siege_Yeux", "Siege_Pieds" })
        {
            var old = game.transform.Find(n);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        }
        float floor = m.position.y;
        var btn = game.transform.Find("Bouton_Play");
        float edge = btn != null ? Vector3.Dot(btn.position - m.position, f) + 0.07f : 0.45f;
        Vector3 center = new Vector3(m.position.x, floor, m.position.z);

        // le grand ecran flotte juste devant la machine ; le joueur est assis a ~0.55 m
        float screenDist = edge + 0.08f;
        float stoolDist = Vector3.Dot(stoolPos - center, f);
        float eyesDist = Mathf.Max(stoolDist, screenDist + 0.5f);
        float eyesY = floor + seatTop + 0.72f;

        var anchor = new GameObject("Ecran_Ancre").transform;
        anchor.SetParent(game.transform, false);
        anchor.position = center + f * screenDist + Vector3.up * (eyesY - 0.14f);
        anchor.rotation = Quaternion.LookRotation(-f);

        var eyes = new GameObject("Siege_Yeux").transform;
        eyes.SetParent(game.transform, false);
        eyes.position = center + f * eyesDist + Vector3.up * eyesY;
        eyes.rotation = Quaternion.LookRotation(anchor.position - eyes.position);

        var feet = new GameObject("Siege_Pieds").transform;
        feet.SetParent(game.transform, false);
        feet.position = center + f * (eyesDist + 0.45f);
        feet.rotation = Quaternion.LookRotation(-f);

        var so = new SerializedObject(game);
        so.FindProperty("screenAnchor").objectReferenceValue = anchor;
        so.FindProperty("seatEyes").objectReferenceValue = eyes;
        so.FindProperty("standSpot").objectReferenceValue = feet;
        so.ApplyModifiedProperties();
    }

    // ------------------------------------------------------------------ grande etiquette PLAY sur chaque machine
    private static void PlayLabels()
    {
        foreach (var game in Object.FindObjectsByType<SlotMachinePlay>(FindObjectsSortMode.None))
        {
            var btn = game.transform.Find("Bouton_Play");
            if (btn == null) continue;
            var old = game.transform.Find("Etiquette_Play");
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            var eyes = new SerializedObject(game).FindProperty("seatEyes").objectReferenceValue as Transform;
            Vector3 toPlayer = eyes != null ? eyes.position - btn.position : -btn.forward;
            toPlayer.y = 0f;
            toPlayer.Normalize();
            var t = Txt(game.transform, "Etiquette_Play", "<color=#FFD24A>PLAY</color>", Vector3.zero, 0.3f, new Vector2(0.14f, 0.04f), Color.white);
            t.transform.position = btn.position + Vector3.up * 0.045f + toPlayer * 0.01f;
            t.transform.rotation = Quaternion.LookRotation(-toPlayer) * Quaternion.Euler(25f, 0f, 0f);
            foreach (var label in btn.GetComponentsInChildren<TMP_Text>(true)) label.text = "";
        }
    }

    // ------------------------------------------------------------------ le grand ecran
    private static Material Unlit(string name, Color c)
    {
        string path = MatDir + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Casino/Materials")) AssetDatabase.CreateFolder("Assets/Casino", "Materials");
            m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", c);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static GameObject Quad(Transform p, string name, Vector3 pos, Vector2 size, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = name;
        go.transform.SetParent(p, false);
        go.transform.localPosition = pos;
        go.transform.localScale = new Vector3(size.x, size.y, 1f);
        go.GetComponent<MeshRenderer>().sharedMaterial = m;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    private static GameObject Cube(Transform p, string name, Vector3 pos, Vector3 size, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(p, false);
        go.transform.localPosition = pos;
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = m;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    private static TextMeshPro Txt(Transform p, string name, string text, Vector3 pos, float size, Vector2 rect, Color c)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(p, false);
        var t = go.AddComponent<TextMeshPro>();
        t.text = text;
        t.fontSize = size;
        t.fontStyle = FontStyles.Bold;
        t.alignment = TextAlignmentOptions.Center;
        t.color = c;
        t.richText = true;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.rectTransform.sizeDelta = rect;
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.identity;
        return t;
    }

    private static void BuildScreen()
    {
        var bgMat = Unlit("Ecran_Fond", new Color(0.09f, 0.03f, 0.16f));
        var gold = D.Mat("Ecran_Or", new Color(0.95f, 0.72f, 0.2f), 0.9f, 0.7f);
        var reelMat = Unlit("Ecran_Rouleau", new Color(1f, 0.97f, 0.9f));
        var lineMat = Unlit("Ecran_Ligne", new Color(0.95f, 0.1f, 0.15f));
        var bulbMat = Unlit("Ecran_Ampoule", new Color(1f, 0.8f, 0.3f));

        var root = new GameObject("Ecran_Machine_A_Sous");
        Undo.RegisterCreatedObjectUndo(root, "Ecran");
        var screen = root.AddComponent<SlotScreen>();
        var v = new GameObject("Visuel").transform;
        v.SetParent(root.transform, false);

        const float W = 0.78f, Hh = 0.68f;
        Quad(v, "Fond", new Vector3(0f, 0f, 0.014f), new Vector2(W, Hh), bgMat);
        Cube(v, "Cadre_Haut", new Vector3(0f, Hh / 2f, 0f), new Vector3(W + 0.03f, 0.03f, 0.03f), gold);
        Cube(v, "Cadre_Bas", new Vector3(0f, -Hh / 2f, 0f), new Vector3(W + 0.03f, 0.03f, 0.03f), gold);
        Cube(v, "Cadre_Gauche", new Vector3(-W / 2f, 0f, 0f), new Vector3(0.03f, Hh, 0.03f), gold);
        Cube(v, "Cadre_Droit", new Vector3(W / 2f, 0f, 0f), new Vector3(0.03f, Hh, 0.03f), gold);

        // ampoules autour du cadre
        var lights = new GameObject("Lumieres").transform;
        lights.SetParent(v, false);
        int k = 0;
        for (int i = 0; i <= 12; i++)
        {
            float x = -W / 2f + W * i / 12f;
            Bulb(lights, k++, new Vector3(x, Hh / 2f, -0.018f), bulbMat);
            Bulb(lights, k++, new Vector3(x, -Hh / 2f, -0.018f), bulbMat);
        }
        for (int i = 1; i < 10; i++)
        {
            float y = -Hh / 2f + Hh * i / 10f;
            Bulb(lights, k++, new Vector3(-W / 2f, y, -0.018f), bulbMat);
            Bulb(lights, k++, new Vector3(W / 2f, y, -0.018f), bulbMat);
        }

        // la vraie interface de la machine (l'ecran des rouleaux), filmee en direct par une camera
        var rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(MatDir + "Ecran_Machine_Rouleaux.renderTexture");
        if (rt == null)
        {
            rt = new RenderTexture(1024, 720, 24) { name = "Ecran_Machine_Rouleaux", antiAliasing = 2 };
            AssetDatabase.CreateAsset(rt, MatDir + "Ecran_Machine_Rouleaux.renderTexture");
        }
        var feedMat = Unlit("Ecran_Machine_Direct", Color.white);
        feedMat.SetTexture("_BaseMap", rt);
        EditorUtility.SetDirty(feedMat);
        const float feedW = 0.7f;
        float feedH = feedW * rt.height / rt.width;          // ~0.49
        const float feedY = 0.02f;
        Quad(v, "Interface_Machine", new Vector3(0f, feedY, 0.006f), new Vector2(feedW, feedH), feedMat);
        Cube(v, "Bord_Ecran_Haut", new Vector3(0f, feedY + feedH / 2f, -0.004f), new Vector3(feedW + 0.024f, 0.012f, 0.012f), gold);
        Cube(v, "Bord_Ecran_Bas", new Vector3(0f, feedY - feedH / 2f, -0.004f), new Vector3(feedW + 0.024f, 0.012f, 0.012f), gold);
        Cube(v, "Bord_Ecran_Gauche", new Vector3(-feedW / 2f, feedY, -0.004f), new Vector3(0.012f, feedH, 0.012f), gold);
        Cube(v, "Bord_Ecran_Droit", new Vector3(feedW / 2f, feedY, -0.004f), new Vector3(0.012f, feedH, 0.012f), gold);

        var camGo = new GameObject("Camera_Machine");
        camGo.transform.SetParent(root.transform, false);
        var cam = camGo.AddComponent<Camera>();
        cam.targetTexture = rt;
        cam.orthographic = true;
        cam.orthographicSize = 0.2f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        cam.depth = -10;
        cam.enabled = false;

        // bandeau du haut : jetons a gauche, jauge de chance au milieu, mise a droite
        float topY = feedY + feedH / 2f + 0.042f;
        Txt(v, "Jetons", "CHIPS 0 $", new Vector3(-0.24f, topY, -0.012f), 0.3f, new Vector2(0.28f, 0.05f), Color.white);
        Txt(v, "Mise", "BET 10 $", new Vector3(0.24f, topY, -0.012f), 0.3f, new Vector2(0.28f, 0.05f), Color.white);
        Txt(v, "Chance_Texte", "LUCKY METER", new Vector3(0f, topY + 0.014f, -0.012f), 0.15f, new Vector2(0.18f, 0.03f), new Color(0.8f, 0.8f, 0.9f));
        var meter = new GameObject("Chance").transform;
        meter.SetParent(v, false);
        for (int i = 0; i < 4; i++)
            Quad(meter, "Case_" + i, new Vector3((i - 1.5f) * 0.034f, topY - 0.014f, -0.008f), new Vector2(0.028f, 0.014f), Unlit("Ecran_Jauge", Color.white));

        // message par-dessus le bas de l'image (contour noir pour rester lisible)
        var msg = Txt(v, "Message", "PRESS SPIN", new Vector3(0f, feedY - feedH / 2f + 0.07f, -0.014f), 0.45f, new Vector2(feedW - 0.04f, 0.12f), Color.white);
        msg.textWrappingMode = TextWrappingModes.Normal;
        msg.outlineWidth = 0.25f;
        msg.outlineColor = new Color32(0, 0, 0, 255);

        // boutons (doigt + rayon + clic souris)
        var buttons = new GameObject("Boutons").transform;
        buttons.SetParent(v, false);
        Btn(buttons, "Bouton_Mise_Moins", "BET -", new Vector3(-0.27f, -0.29f, -0.01f), 0.085f, screen.BetDown);
        Btn(buttons, "Bouton_Mise_Plus", "BET +", new Vector3(-0.155f, -0.29f, -0.01f), 0.085f, screen.BetUp);
        Btn(buttons, "Bouton_Spin", "SPIN", new Vector3(0.03f, -0.29f, -0.01f), 0.12f, screen.Spin);
        Btn(buttons, "Bouton_Quitter", "EXIT", new Vector3(0.26f, -0.29f, -0.01f), 0.085f, screen.Exit);

        v.gameObject.SetActive(false);
    }

    private static void Bulb(Transform p, int i, Vector3 pos, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "Ampoule_" + i;
        go.transform.SetParent(p, false);
        go.transform.localPosition = pos;
        go.transform.localScale = Vector3.one * 0.02f;
        go.GetComponent<MeshRenderer>().sharedMaterial = m;
        Object.DestroyImmediate(go.GetComponent<Collider>());
    }

    private static void Btn(Transform parent, string name, string label, Vector3 local, float width, UnityEngine.Events.UnityAction action)
    {
        var btn = CasinoGames.PokeButton(parent, name, parent.TransformPoint(local), parent.rotation, label, action);
        if (btn == null) return;
        var panel = btn.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "ButtonPanel");
        if (panel != null)
        {
            Bounds b = panel.bounds;
            float w = Mathf.Max(b.size.x, b.size.y, b.size.z);
            if (w > 0.001f) btn.transform.localScale *= width / w;
        }
        btn.transform.localPosition = local;
        // le texte du bouton du sample est minuscule a cette taille : on met une grande etiquette au-dessus
        foreach (var t in btn.GetComponentsInChildren<TMP_Text>(true)) t.text = "";
        Txt(parent, "Etiquette_" + name, label, new Vector3(local.x + (width > 0.1f ? 0f : 0f), local.y + 0.036f, -0.012f), width > 0.1f ? 0.3f : 0.24f,
            new Vector2(width + 0.04f, 0.04f), label == "SPIN" ? new Color(1f, 0.82f, 0.29f) : Color.white);
        CasinoFix3.AddRay(btn, action);
    }
}
