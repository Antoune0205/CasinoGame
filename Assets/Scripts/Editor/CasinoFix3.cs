using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using TMPro;

// Menu "Casino/8" :
//  - reconstruit les machines a sous (boutons et ecrans etaient mal places a cause des particules du pack) ;
//  - roulette : chiffres sur la roue + gros bouton SPIN sur un pupitre ;
//  - jetons : valeur ecrite dessus (1, 5, 10, 25, 100).
public static class CasinoFix3
{
    private const string Chime = "Assets/ithappy/Casino_Free/Sound/Callum Donaldson - Casino Tones - Win Bonus Chimes.wav";
    private const string Ticks = "Assets/Casino/Audio/Roulette_Spin.wav";
    private const string Confetti = "Assets/ithappy/Casino_Free/VFX/FX_Prefabs/Confetti/Confetti_blast_multicolor.prefab";

    [MenuItem("Casino/8 - Corriger machines, roulette et jetons", false, 8)]
    public static void Apply()
    {
        int slots = RebuildSlots();
        bool roulette = FixRoulette();
        int chips = LabelChips();
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[Casino] " + slots + " machines reconstruites, roulette " + (roulette ? "OK" : "introuvable") + ", " + chips + " jetons numerotes. Fais Ctrl+S.");
    }

    // ------------------------------------------------------------ machines a sous
    private static int RebuildSlots()
    {
        foreach (var old in Object.FindObjectsByType<SlotMachinePlay>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            Undo.DestroyObjectImmediate(old.gameObject);

        var panelMat = CasinoDecor.Mat("Noir_Brillant", new Color(0.03f, 0.03f, 0.03f), 0.2f, 0.85f);
        var chime = AssetDatabase.LoadAssetAtPath<AudioClip>(Chime);
        var ticks = AssetDatabase.LoadAssetAtPath<AudioClip>(Ticks);
        var fx = AssetDatabase.LoadAssetAtPath<GameObject>(Confetti);

        var machines = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
            .Where(t => t.name.StartsWith("Slot_Machine") && !t.name.Contains("_Spin") && !t.name.Contains("Fish")
                        && PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject))
            .ToList();
        int count = 0;
        foreach (var m in machines)
        {
            // uniquement les vrais maillages (les particules faussaient la taille)
            var rends = m.GetComponentsInChildren<Renderer>().Where(r => r is MeshRenderer || r is SkinnedMeshRenderer).ToArray();
            if (rends.Length == 0) continue;
            Bounds b = rends[0].bounds;
            foreach (var r in rends) b.Encapsulate(r.bounds);
            Vector3 f = m.forward; f.y = 0f; f.Normalize();
            float ext = Mathf.Abs(f.x) * b.extents.x + Mathf.Abs(f.z) * b.extents.z;
            Vector3 front = new Vector3(b.center.x, m.position.y, b.center.z) + f * ext;
            Quaternion face = Quaternion.LookRotation(-f);

            var root = new GameObject("Jeu_" + m.name);
            Undo.RegisterCreatedObjectUndo(root, "Slot");
            root.transform.SetPositionAndRotation(front, face);
            root.transform.SetParent(m, true);

            Vector3 screen = front + f * 0.05f + Vector3.up * (b.max.y - m.position.y + 0.25f);
            var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            panel.name = "Ecran";
            Object.DestroyImmediate(panel.GetComponent<Collider>());
            panel.transform.SetParent(root.transform, true);
            panel.transform.SetPositionAndRotation(screen + f * 0.02f, face);
            panel.transform.localScale = new Vector3(0.8f, 0.34f, 0.02f);
            panel.GetComponent<MeshRenderer>().sharedMaterial = panelMat;
            var reels = CasinoGames.MakeText(root.transform, "Rouleaux", "7  |  7  |  7", screen + Vector3.up * 0.05f, face, 1.3f, new Color(1f, 0.85f, 0.3f), new Vector2(0.75f, 0.2f));
            var info = CasinoGames.MakeText(root.transform, "Infos", "Bet 10", screen - Vector3.up * 0.1f, face, 0.6f, Color.white, new Vector2(0.75f, 0.1f));

            var game = Undo.AddComponent<SlotMachinePlay>(root);
            var spin = Undo.AddComponent<AudioSource>(root);
            CasinoGames.Configure(spin, ticks);
            var win = Undo.AddComponent<AudioSource>(reels.gameObject);
            CasinoGames.Configure(win, chime);
            var so = new SerializedObject(game);
            so.FindProperty("reelsText").objectReferenceValue = reels;
            so.FindProperty("infoText").objectReferenceValue = info;
            so.FindProperty("spinAudio").objectReferenceValue = spin;
            so.FindProperty("winAudio").objectReferenceValue = win;
            so.FindProperty("winFx").objectReferenceValue = fx;
            so.ApplyModifiedProperties();

            // bouton PLAY : devant la machine, a 1 m de haut, plus gros
            var btn = CasinoGames.PokeButton(root.transform, "Bouton_Play", front + f * 0.15f + Vector3.up * 1.0f, face * Quaternion.Euler(45f, 0f, 0f), "PLAY", game.Play);
            if (btn != null)
            {
                btn.transform.localScale = Vector3.one * 1.6f;
                AddRay(btn, game.Play);
                count++;
            }
        }
        return count;
    }

    // ------------------------------------------------------------ roulette
    private static bool FixRoulette()
    {
        var zone = GameObject.Find("Zone_Roulette");
        var rw = zone != null ? zone.GetComponent<RouletteWheel>() : null;
        if (rw == null) return false;
        var plateau = zone.transform.Find("Plateau_Roulette");
        Vector3 o = plateau != null ? new Vector3(plateau.position.x, 0f, plateau.position.z) : zone.transform.position;

        // gros bouton SPIN sur un pupitre a droite de la table
        if (zone.transform.Find("Pupitre_Roulette") == null)
        {
            Vector3 p = o + new Vector3(1.65f, 0f, -0.45f);
            var ped = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ped.name = "Pupitre_Roulette";
            Undo.RegisterCreatedObjectUndo(ped, "Pupitre");
            ped.transform.SetParent(zone.transform, true);
            ped.transform.position = p + new Vector3(0f, 0.45f, 0f);
            ped.transform.localScale = new Vector3(0.4f, 0.9f, 0.35f);
            ped.GetComponent<MeshRenderer>().sharedMaterial = CasinoDecor.Mat("Bois_Fonce", new Color(0.22f, 0.11f, 0.05f), 0f, 0.55f);
            var btn = zone.transform.Find("Bouton_Lancer");
            if (btn != null)
            {
                Undo.RecordObject(btn, "Move");
                btn.position = p + new Vector3(0f, 0.97f, 0f);
                btn.rotation = Quaternion.Euler(45f, 0f, 0f);
                btn.localScale = Vector3.one * 1.8f;
            }
            CasinoDecor.Text(zone.transform, "Texte_Spin", "SPIN", p + new Vector3(0f, 0.75f, -0.18f), 0f, 1.2f, new Color(1f, 0.8f, 0.3f));
        }

        // chiffres sur la roue
        var wheel = zone.transform.Find("Roue");
        if (wheel != null && wheel.Find("N_Roue_0") == null)
        {
            int n37 = RouletteWheel.Order.Length;
            for (int i = 0; i < n37; i++)
            {
                int n = RouletteWheel.Order[i];
                var go = new GameObject("N_Roue_" + n);
                Undo.RegisterCreatedObjectUndo(go, "Num");
                go.transform.SetParent(wheel, false);
                Quaternion r = Quaternion.Euler(0f, i * 360f / n37, 0f);
                go.transform.localPosition = r * new Vector3(0f, 0.02f, 0.3f);
                go.transform.localRotation = Quaternion.Euler(90f, i * 360f / n37, 0f);
                var t = go.AddComponent<TextMeshPro>();
                t.text = n.ToString();
                t.fontSize = 0.2f;
                t.fontStyle = FontStyles.Bold;
                t.alignment = TextAlignmentOptions.Center;
                t.color = Color.white;
                t.rectTransform.sizeDelta = new Vector2(0.05f, 0.03f);
            }
        }
        return true;
    }

    // ------------------------------------------------------------ jetons numerotes
    private static int LabelChips()
    {
        int count = 0;
        foreach (var rb in Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None))
        {
            if (!rb.name.StartsWith("Jeton")) continue;
            if (Label(rb.gameObject)) count++;
        }
        // prefab utilise par le bouton CHIP
        const string prefabPath = "Assets/Casino/Prefabs/Jeton.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null)
        {
            var contents = PrefabUtility.LoadPrefabContents(prefabPath);
            if (Label(contents)) PrefabUtility.SaveAsPrefabAsset(contents, prefabPath);
            PrefabUtility.UnloadPrefabContents(contents);
        }
        return count;
    }

    private static bool Label(GameObject chip)
    {
        if (chip.transform.Find("Valeur") != null) return false;
        var mr = chip.GetComponent<MeshRenderer>();
        if (mr == null || mr.sharedMaterial == null) return false;
        string mat = mr.sharedMaterial.name;
        string value = mat.Contains("Blanc") ? "1" : mat.Contains("Rouge") ? "5" : mat.Contains("Bleu") ? "10" : mat.Contains("Vert") ? "25" : mat.Contains("Noir") ? "100" : "5";
        Color ink = mat.Contains("Blanc") ? Color.black : Color.white;
        Vector3 s = chip.transform.lossyScale;
        Vector3 inv = new Vector3(1f / s.x, 1f / s.z, 1f / s.y);
        Face(chip.transform, "Valeur", value, ink, new Vector3(0f, 1.05f, 0f), Quaternion.Euler(90f, 0f, 0f), inv);
        Face(chip.transform, "Valeur_Dessous", value, ink, new Vector3(0f, -1.05f, 0f), Quaternion.Euler(-90f, 0f, 0f), inv);
        return true;
    }

    private static void Face(Transform chip, string name, string value, Color ink, Vector3 localPos, Quaternion localRot, Vector3 localScale)
    {
        var go = new GameObject(name);
        go.transform.SetParent(chip, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot;
        go.transform.localScale = localScale;
        var t = go.AddComponent<TextMeshPro>();
        t.text = value;
        t.fontSize = 0.2f;
        t.fontStyle = FontStyles.Bold;
        t.alignment = TextAlignmentOptions.Center;
        t.color = ink;
        t.rectTransform.sizeDelta = new Vector2(0.05f, 0.03f);
    }

    // ------------------------------------------------------------ rayon (viser + gachette)
    internal static void AddRay(GameObject btn, UnityAction action)
    {
        var rends = btn.GetComponentsInChildren<Renderer>();
        if (rends.Length == 0) return;
        Bounds b = rends[0].bounds;
        foreach (var r in rends) b.Encapsulate(r.bounds);
        var go = new GameObject("Rayon");
        go.transform.SetParent(btn.transform, true);
        go.transform.position = b.center;
        go.transform.rotation = Quaternion.identity;
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        Vector3 s = go.transform.lossyScale;
        box.size = new Vector3(b.size.x / s.x, Mathf.Max(b.size.y, 0.03f) / s.y, b.size.z / s.z);
        var surf = go.AddComponent<ColliderSurface>();
        surf.InjectAllColliderSurface(box);
        var ray = go.AddComponent<RayInteractable>();
        ray.InjectAllRayInteractable(surf);
        var w = Undo.AddComponent<InteractableUnityEventWrapper>(go);
        w.InjectAllInteractableUnityEventWrapper(ray);
        UnityEventTools.AddPersistentListener(w.WhenSelect, action);
        EditorUtility.SetDirty(w);
    }
}
