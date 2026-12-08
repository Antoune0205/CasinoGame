using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Menu "Casino/16": every poke button of the open scene now uses Meta's "Poke Interaction" Building Block.
// For each button:
//  1. a "Zone_Poke" rectangle is created exactly on the face of the button (size of its old poke surface);
//  2. the Building Block "Poke Interaction" is installed on it (same as the "+" in the Building Blocks window);
//  3. everything that listened to the old poke (the button's action, its press animation, its colors,
//     its sound) is plugged into the new Building Block poke;
//  4. the old poke component is turned off (not deleted: the buttons keep their look and their prefab link).
// The ray ("Rayon") of each button is not touched: buttons still work from a distance.
// Can be run again: buttons that already have the Building Block are skipped.
public static class CasinoPokeBlocks
{
    private const string PokeBlockId = "5838e892-31a4-4f65-a415-dc108aefa14c";
    private const string ZoneName = "Zone_Poke";
    private static bool running;

    [MenuItem("Casino/16 - Boutons : Building Block Poke Interaction", false, 16)]
    public static async void Run()
    {
        if (running) return;

        var olds = UnityEngine.Object.FindObjectsByType<PokeInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(p => p.enabled && !IsBlockPoke(p) && p.GetComponentInParent<OVRCameraRig>(true) == null)
            .ToList();
        if (olds.Count == 0)
        {
            EditorUtility.DisplayDialog("Poke Interaction", "Aucun bouton a convertir dans cette scene (deja fait ?).", "OK");
            return;
        }
        if (!EditorUtility.DisplayDialog("Poke Interaction",
                olds.Count + " boutons vont utiliser le Building Block Meta \"Poke Interaction\".\n\n" +
                "Leur apparence et leurs actions (PLAY, BET, SPIN...) ne changent pas. La scene sera sauvegardee.",
                "Convertir", "Annuler"))
            return;

        running = true;
        var log = new List<string>();
        try
        {
            // 1. une zone rectangulaire sur la face de chaque bouton
            var zones = new List<(PokeInteractable old, GameObject zone)>();
            foreach (var old in olds)
            {
                var zone = MakeZone(old);
                if (zone != null) zones.Add((old, zone));
                else log.Add("! " + PathOf(old.transform) + " : surface introuvable");
            }

            // 2. le Building Block sur toutes les zones
            EditorUtility.DisplayProgressBar("Poke Interaction", "Installation du Building Block...", 0.5f);
            await InstallOn(zones.Select(z => z.zone).ToList());

            // 3. et 4. rebrancher puis couper l'ancien poke
            var map = new Dictionary<UnityEngine.Object, UnityEngine.Object>();
            int ok = 0;
            foreach (var (old, zone) in zones)
            {
                var fresh = zone.GetComponentsInChildren<PokeInteractable>(true).FirstOrDefault();
                if (fresh == null) { log.Add("! " + PathOf(old.transform) + " : Building Block non installe"); continue; }
                Clean(fresh);
                map[old] = fresh;
                Undo.RecordObject(old, "Poke");
                old.enabled = false;
                EditorUtility.SetDirty(old);
                ok++;
            }
            int links = Retarget(map);

            var scene = SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.Insert(0, "+ " + ok + " boutons avec le Building Block Poke Interaction (" + links + " liens rebranches)");
        }
        catch (Exception e)
        {
            log.Add("! Erreur : " + e.Message);
            Debug.LogException(e);
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            running = false;
        }

        Debug.Log("[Casino] Poke Interaction :\n" + string.Join("\n", log));
        EditorUtility.DisplayDialog("Poke Interaction", string.Join("\n", log.Take(25)), "OK");
    }

    private static bool IsBlockPoke(PokeInteractable p)
    {
        for (var t = p.transform; t != null; t = t.parent)
            if (t.name == ZoneName || t.name.StartsWith("[BuildingBlock]")) return true;
        return false;
    }

    // Rectangle (RectTransform) pose sur la surface de l'ancien poke, a sa taille :
    // le Building Block s'etire dessus et regle sa zone de contact tout seul.
    private static GameObject MakeZone(PokeInteractable old)
    {
        var so = new SerializedObject(old);
        var patch = so.FindProperty("_surfacePatch").objectReferenceValue as Component;
        if (patch == null) return null;
        Transform surf = patch.transform;
        var clipper = surf.GetComponentInChildren<BoundsClipper>(true);
        Vector3 size = clipper != null ? clipper.Size : Vector3.one * 0.1f;
        Vector3 center = clipper != null ? clipper.Position : Vector3.zero;

        var existing = surf.Find(ZoneName);
        if (existing != null) Undo.DestroyObjectImmediate(existing.gameObject);

        var zone = new GameObject(ZoneName, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(zone, "Zone_Poke");
        var rt = (RectTransform)zone.transform;
        rt.SetParent(surf, false);
        rt.localPosition = center;
        rt.localRotation = Quaternion.identity;
        rt.localScale = Vector3.one;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(Mathf.Abs(size.x), Mathf.Abs(size.y));
        return zone;
    }

    // Le Building Block est fait pour un Canvas UI : ici, pas de Canvas, le poke agit directement.
    private static void Clean(PokeInteractable fresh)
    {
        var root = fresh.transform;
        foreach (var pc in root.GetComponentsInChildren<PointableCanvas>(true)) Undo.DestroyObjectImmediate(pc);
        var so = new SerializedObject(fresh);
        so.FindProperty("_pointableElement").objectReferenceValue = null;
        so.ApplyModifiedPropertiesWithoutUndo();
        foreach (var plane in root.GetComponentsInChildren<PlaneSurface>(true))
        {
            var ps = new SerializedObject(plane);
            var ds = ps.FindProperty("_doubleSided");
            if (ds != null) { ds.boolValue = true; ps.ApplyModifiedPropertiesWithoutUndo(); }   // comme l'ancien bouton
        }
        // force la taille de la zone de contact (au cas ou le driver ne s'est pas encore execute)
        var rt = root.parent as RectTransform;
        foreach (var bc in root.GetComponentsInChildren<BoundsClipper>(true))
        {
            if (rt != null) bc.Size = new Vector3(rt.sizeDelta.x, rt.sizeDelta.y, 0.01f);
            EditorUtility.SetDirty(bc);
        }
        EditorUtility.SetDirty(fresh);
    }

    // Tout ce qui pointait sur l'ancien poke (action du bouton, animation, couleurs, son) pointe sur le nouveau.
    private static int Retarget(Dictionary<UnityEngine.Object, UnityEngine.Object> map)
    {
        int n = 0;
        if (map.Count == 0) return 0;
        var fresh = new HashSet<UnityEngine.Object>(map.Values);
        foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (mb == null || fresh.Contains(mb) || map.ContainsKey(mb)) continue;
            var so = new SerializedObject(mb);
            var it = so.GetIterator();
            bool changed = false;
            while (it.Next(true))
            {
                if (it.propertyType != SerializedPropertyType.ObjectReference) continue;
                var v = it.objectReferenceValue;
                if (v != null && map.TryGetValue(v, out var to)) { it.objectReferenceValue = to; changed = true; n++; }
            }
            if (changed) { so.ApplyModifiedProperties(); EditorUtility.SetDirty(mb); }
        }
        return n;
    }

    // exactement comme le "+" de la fenetre Building Blocks, avec les objets selectionnes (BlockData.AddToObjects)
    private static async Task InstallOn(List<GameObject> targets)
    {
        if (targets.Count == 0) return;
        Type utils = FindType("Meta.XR.BuildingBlocks.Editor.Utils") ?? throw new Exception("SDK Meta : Utils introuvable");
        var get = utils.GetMethod("GetBlockData", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                      null, new[] { typeof(string) }, null)
                  ?? throw new Exception("SDK Meta : GetBlockData introuvable");
        var data = get.Invoke(null, new object[] { PokeBlockId }) ?? throw new Exception("Building Block Poke Interaction introuvable");
        const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        var many = data.GetType().GetMethod("AddToObjects", F);
        if (many != null && targets.Count > 1)
        {
            await (Task)many.Invoke(data, new object[] { targets });
            if (targets.All(t => t != null && t.GetComponentInChildren<PokeInteractable>(true) != null)) return;
        }
        // un par un (ou ceux qui ont ete oublies)
        var one = data.GetType().GetMethod("AddToProject", F) ?? throw new Exception("SDK Meta : AddToProject introuvable");
        for (int i = 0; i < targets.Count; i++)
        {
            var t = targets[i];
            if (t == null || t.GetComponentInChildren<PokeInteractable>(true) != null) continue;
            EditorUtility.DisplayProgressBar("Poke Interaction", "Bouton " + (i + 1) + " / " + targets.Count, (i + 1f) / targets.Count);
            await (Task)one.Invoke(data, new object[] { t, null });
        }
    }

    private static Type FindType(string fullName) =>
        AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(fullName)).FirstOrDefault(t => t != null);

    private static string PathOf(Transform t)
    {
        string p = t.name;
        for (int i = 0; i < 3 && t.parent != null; i++) { t = t.parent; p = t.name + "/" + p; }
        return p;
    }
}
