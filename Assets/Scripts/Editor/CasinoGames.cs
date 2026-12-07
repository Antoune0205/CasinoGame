using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using Oculus.Interaction;
using TMPro;

// Menu "Casino/6" : rend les machines a sous et la table de blackjack jouables.
public static class CasinoGames
{
    private const string Chime = "Assets/ithappy/Casino_Free/Sound/Callum Donaldson - Casino Tones - Win Bonus Chimes.wav";
    private const string Ticks = "Assets/Casino/Audio/Roulette_Spin.wav";
    private const string Confetti = "Assets/ithappy/Casino_Free/VFX/FX_Prefabs/Confetti/Confetti_blast_multicolor.prefab";

    [MenuItem("Casino/6 - Rendre machines et blackjack jouables", false, 6)]
    public static void MakePlayable()
    {
        if (Object.FindObjectsByType<SlotMachinePlay>(FindObjectsSortMode.None).Length > 0 ||
            Object.FindObjectsByType<BlackjackGame>(FindObjectsSortMode.None).Length > 0)
        {
            EditorUtility.DisplayDialog("Casino", "Deja fait (des machines jouables existent deja).", "OK");
            return;
        }
        var panelMat = CasinoDecor.Mat("Noir_Brillant", new Color(0.03f, 0.03f, 0.03f), 0.2f, 0.85f);
        var chime = AssetDatabase.LoadAssetAtPath<AudioClip>(Chime);
        var ticks = AssetDatabase.LoadAssetAtPath<AudioClip>(Ticks);
        var fx = AssetDatabase.LoadAssetAtPath<GameObject>(Confetti);

        // ------------------------------------------------ machines a sous
        int count = 0;
        var slots = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
            .Where(t => t.name.StartsWith("Slot_Machine") && !t.name.Contains("_Spin") && !t.name.Contains("Fish") && PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject))
            .ToList();
        foreach (var m in slots)
        {
            var rends = m.GetComponentsInChildren<Renderer>();
            if (rends.Length == 0) continue;
            Bounds b = rends[0].bounds;
            foreach (var r in rends) b.Encapsulate(r.bounds);
            Vector3 f = m.forward; f.y = 0f; f.Normalize();
            float ext = Mathf.Abs(f.x) * b.extents.x + Mathf.Abs(f.z) * b.extents.z;
            Vector3 front = new Vector3(b.center.x, 0f, b.center.z) + f * ext;
            Quaternion face = Quaternion.LookRotation(-f); // lisible pour un joueur face a la machine

            var root = new GameObject("Jeu_" + m.name);
            Undo.RegisterCreatedObjectUndo(root, "Slot");
            root.transform.SetParent(m, true);

            // ecran au-dessus de la machine
            Vector3 screen = front + f * 0.05f + Vector3.up * (b.max.y + 0.25f);
            var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            panel.name = "Ecran";
            Object.DestroyImmediate(panel.GetComponent<Collider>());
            panel.transform.SetParent(root.transform, true);
            panel.transform.position = screen + f * 0.02f;
            panel.transform.rotation = face;
            panel.transform.localScale = new Vector3(0.75f, 0.32f, 0.02f);
            panel.GetComponent<MeshRenderer>().sharedMaterial = panelMat;
            var reels = MakeText(root.transform, "Rouleaux", "7  |  7  |  7", screen + Vector3.up * 0.05f, face, 1.3f, new Color(1f, 0.85f, 0.3f), new Vector2(0.7f, 0.2f));
            var info = MakeText(root.transform, "Infos", "Mise 10", screen - Vector3.up * 0.1f, face, 0.6f, Color.white, new Vector2(0.7f, 0.1f));

            var game = Undo.AddComponent<SlotMachinePlay>(root);
            var spin = Undo.AddComponent<AudioSource>(root);
            Configure(spin, ticks);
            var win = Undo.AddComponent<AudioSource>(reels.gameObject);
            Configure(win, chime);
            var so = new SerializedObject(game);
            so.FindProperty("reelsText").objectReferenceValue = reels;
            so.FindProperty("infoText").objectReferenceValue = info;
            so.FindProperty("spinAudio").objectReferenceValue = spin;
            so.FindProperty("winAudio").objectReferenceValue = win;
            so.FindProperty("winFx").objectReferenceValue = fx;
            so.ApplyModifiedProperties();

            // bouton JOUER devant la machine
            var btn = PokeButton(root.transform, "Bouton_Jouer", front + f * 0.18f + Vector3.up * 1.0f, face * Quaternion.Euler(45f, 0f, 0f), "JOUER", game.Play);
            if (btn != null) count++;
        }

        // ------------------------------------------------ blackjack
        var table = GameObject.Find("Table_Blackjack");
        if (table != null)
        {
            Vector3 T = table.transform.position;
            var bj = new GameObject("Jeu_Blackjack");
            Undo.RegisterCreatedObjectUndo(bj, "Blackjack");
            bj.transform.position = T;
            var crit = GameObject.Find("Casino_Criteres");
            if (crit != null) bj.transform.SetParent(crit.transform, true);

            // grand ecran derriere la table
            var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            panel.name = "Ecran_Blackjack";
            Object.DestroyImmediate(panel.GetComponent<Collider>());
            panel.transform.SetParent(bj.transform, true);
            panel.transform.position = T + new Vector3(0f, 1.75f, 0.75f);
            panel.transform.localScale = new Vector3(1.9f, 0.8f, 0.04f);
            panel.GetComponent<MeshRenderer>().sharedMaterial = panelMat;
            var disp = MakeText(bj.transform, "Affichage", "BLACKJACK", T + new Vector3(0f, 1.75f, 0.72f), Quaternion.identity, 1.5f, Color.white, new Vector2(1.8f, 0.75f));
            disp.alignment = TextAlignmentOptions.Left;
            disp.richText = true;

            var game = Undo.AddComponent<BlackjackGame>(bj);
            var cardA = Undo.AddComponent<AudioSource>(bj);
            Configure(cardA, null);
            var winA = Undo.AddComponent<AudioSource>(disp.gameObject);
            Configure(winA, chime);
            var so = new SerializedObject(game);
            so.FindProperty("display").objectReferenceValue = disp;
            so.FindProperty("winAudio").objectReferenceValue = winA;
            so.ApplyModifiedProperties();

            // pupitre avec 3 boutons, a gauche devant la table
            Vector3 P = T + new Vector3(-1.3f, 0f, -0.75f);
            var ped = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ped.name = "Pupitre";
            ped.transform.SetParent(bj.transform, true);
            ped.transform.position = P + new Vector3(0f, 0.45f, 0f);
            ped.transform.localScale = new Vector3(0.6f, 0.9f, 0.35f);
            ped.GetComponent<MeshRenderer>().sharedMaterial = CasinoDecor.Mat("Bois_Fonce", new Color(0.22f, 0.11f, 0.05f), 0f, 0.55f);
            Quaternion tilt = Quaternion.Euler(45f, 0f, 0f);
            PokeButton(bj.transform, "Bouton_Distribuer_BJ", P + new Vector3(-0.19f, 0.97f, 0f), tilt, "DISTRIBUER", game.Deal);
            PokeButton(bj.transform, "Bouton_Carte", P + new Vector3(0f, 0.97f, 0f), tilt, "CARTE", game.Hit);
            PokeButton(bj.transform, "Bouton_Rester", P + new Vector3(0.19f, 0.97f, 0f), tilt, "RESTER", game.Stand);
        }
        else Debug.LogWarning("[Casino] Table_Blackjack introuvable : blackjack non installe.");

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[Casino] " + count + " machines a sous jouables + blackjack jouable. Fais Ctrl+S.");
    }

    internal static TextMeshPro MakeText(Transform parent, string name, string text, Vector3 pos, Quaternion rot, float size, Color color, Vector2 rect)
    {
        // Created with a RectTransform from the start: adding TextMeshPro to a plain Transform converts it,
        // and on some machines (Linux) that conversion lost the x/y position -> text in the wrong place.
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, rot);
        var tmp = go.AddComponent<TextMeshPro>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = color;
        tmp.rectTransform.sizeDelta = rect;
        go.transform.SetPositionAndRotation(pos, rot);
        return tmp;
    }

    internal static void Configure(AudioSource a, AudioClip clip)
    {
        a.clip = clip;
        a.playOnAwake = false;
        a.spatialBlend = 1f;
        a.spatialize = true;
        a.minDistance = 0.8f;
        a.maxDistance = 8f;
    }

    internal static GameObject PokeButton(Transform parent, string name, Vector3 pos, Quaternion rot, string label, UnityAction action)
    {
        string path = AssetDatabase.FindAssets("OculusInteractionSamplePokeButton t:Prefab")
            .Select(AssetDatabase.GUIDToAssetPath)
            .FirstOrDefault(p => p.EndsWith("/OculusInteractionSamplePokeButton.prefab"));
        var prefab = path != null ? AssetDatabase.LoadAssetAtPath<GameObject>(path) : null;
        if (prefab == null) { Debug.LogError("[Casino] Prefab de bouton poke introuvable."); return null; }
        var btn = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        btn.name = name;
        btn.transform.position = pos;
        btn.transform.rotation = rot;
        foreach (var t in btn.GetComponentsInChildren<TMP_Text>(true)) t.text = label;
        var poke = btn.GetComponentInChildren<PokeInteractable>(true);
        if (poke == null) { Debug.LogError("[Casino] Pas de PokeInteractable dans " + name); return btn; }
        var wrapper = Undo.AddComponent<InteractableUnityEventWrapper>(btn);
        wrapper.InjectAllInteractableUnityEventWrapper(poke);
        UnityEventTools.AddPersistentListener(wrapper.WhenSelect, action);
        EditorUtility.SetDirty(wrapper);
        return btn;
    }
}
