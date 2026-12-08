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

// Menu "Casino/16": the poke buttons of the open scene use Meta's "Poke Interaction" Building Block
// (Meta XR All-in-One), WITHOUT changing the games: same look, same labels, same actions, same place.
// For each button:
//  1. the "Poke Interaction" Building Block is installed inside the button (as with the "+" of the
//     Building Blocks window);
//  2. it is aligned exactly on the button: its touch surface takes the position, size and sensitivity
//     of the old one; its own visual (a second rounded box) is hidden, the button keeps its own;
//  3. inside the button only, what listened to the old poke (action, press animation, colors, sound)
//     is plugged into the Building Block; the old poke component is turned off (not deleted).
// The Building Block also adds poke interactors to the VR rig, which already has them: those duplicates
// are removed. The ray ("Rayon") of each button is not touched. Can be run again (converted buttons are skipped).
public static class CasinoPokeBlocks
{
    private const string PokeBlockId = "5838e892-31a4-4f65-a415-dc108aefa14c";
    private const string BlockTag = "[BuildingBlock]";
    private static bool running;

    // reglages de sensibilite recopies de l'ancien poke (pour que les boutons reagissent comme avant)
    private static readonly string[] PokeSettings =
    {
        "_enterHoverNormal", "_enterHoverTangent", "_exitHoverNormal", "_exitHoverTangent",
        "_cancelSelectNormal", "_cancelSelectTangent", "_minThresholds", "_dragThresholds",
        "_positionPinning", "_recoilAssist", "_closeDistanceThreshold", "_tiebreakerScore",
        "_maxInteractors", "_maxSelectingInteractors",
    };

    [MenuItem("Casino/16 - Boutons : Building Block Poke Interaction", false, 16)]
    public static async void Run()
    {
        if (running) return;

        var olds = UnityEngine.Object.FindObjectsByType<PokeInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(p => p.enabled && !IsBlockPoke(p) && !HasBlockPoke(p) && p.GetComponentInParent<OVRCameraRig>(true) == null)
            .ToList();
        if (olds.Count == 0)
        {
            EditorUtility.DisplayDialog("Poke Interaction", "Aucun bouton a convertir dans cette scene (deja fait ?).", "OK");
            return;
        }
        if (!EditorUtility.DisplayDialog("Poke Interaction",
                olds.Count + " boutons vont utiliser le Building Block Meta \"Poke Interaction\".\n\n" +
                "Leur apparence, leur place et leurs actions (PLAY, BET, SPIN...) ne changent pas. " +
                "Rien d'autre dans la scene n'est modifie. La scene sera sauvegardee.",
                "Convertir", "Annuler"))
            return;

        running = true;
        var log = new List<string>();
        try
        {
            EditorUtility.DisplayProgressBar("Poke Interaction", "Installation du Building Block...", 0.3f);
            var before = SceneTransforms();
            await InstallOn(olds.Select(o => o.gameObject).ToList());

            int ok = 0, links = 0;
            foreach (var old in olds)
            {
                var fresh = FindBlockPoke(old);
                if (fresh == null) { log.Add("! " + PathOf(old.transform) + " : Building Block non installe"); continue; }
                if (!Align(old, fresh)) { log.Add("! " + PathOf(old.transform) + " : surface introuvable"); continue; }
                links += Retarget(old, fresh);
                Undo.RecordObject(old, "Poke");
                old.enabled = false;
                EditorUtility.SetDirty(old);
                ok++;
            }
            int extra = RemoveExtras(before);

            var scene = SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.Insert(0, "+ " + ok + " boutons avec le Building Block Poke Interaction (" + links + " liens rebranches)");
            if (extra > 0) log.Insert(1, "= " + extra + " objets en double ajoutes par Meta retires (le rig VR les avait deja)");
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

    private static bool IsBlockPoke(PokeInteractable p) => p.name.StartsWith(BlockTag);

    private static bool HasBlockPoke(PokeInteractable p) => FindBlockPoke(p) != null;

    private static PokeInteractable FindBlockPoke(PokeInteractable old)
    {
        foreach (Transform child in old.transform)
            if (child.name.StartsWith(BlockTag))
            {
                var p = child.GetComponent<PokeInteractable>();
                if (p != null) return p;
            }
        return null;
    }

    // Le Building Block prend exactement la place de l'ancien poke.
    private static bool Align(PokeInteractable old, PokeInteractable fresh)
    {
        var oldPatch = new SerializedObject(old).FindProperty("_surfacePatch").objectReferenceValue as Component;
        var newPatch = new SerializedObject(fresh).FindProperty("_surfacePatch").objectReferenceValue as Component;
        if (oldPatch == null || newPatch == null) return false;
        Transform oldSurf = oldPatch.transform, newSurf = newPatch.transform;

        // 1. la racine du bloc dans le repere du bouton (son echelle 0.05 venait en plus de celle du bouton)
        Undo.RecordObject(fresh.transform, "Poke");
        fresh.transform.localPosition = Vector3.zero;
        fresh.transform.localRotation = Quaternion.identity;
        fresh.transform.localScale = Vector3.one;

        // 2. sa surface exactement sur l'ancienne surface (position, orientation, taille)
        Undo.RecordObject(newSurf, "Poke");
        newSurf.SetPositionAndRotation(oldSurf.position, oldSurf.rotation);
        Vector3 pl = newSurf.parent != null ? newSurf.parent.lossyScale : Vector3.one;
        Vector3 ol = oldSurf.lossyScale;
        newSurf.localScale = new Vector3(Div(ol.x, pl.x), Div(ol.y, pl.y), Div(ol.z, pl.z));

        var oldClip = oldSurf.GetComponent<BoundsClipper>();
        var newClip = newSurf.GetComponent<BoundsClipper>();
        if (oldClip != null && newClip != null)
        {
            Undo.RecordObject(newClip, "Poke");
            newClip.Position = oldClip.Position;
            newClip.Size = oldClip.Size;
            EditorUtility.SetDirty(newClip);
        }
        var oldPlane = oldSurf.GetComponent<PlaneSurface>();
        var newPlane = newSurf.GetComponent<PlaneSurface>();
        if (oldPlane != null && newPlane != null) CopyProps(oldPlane, newPlane, "_facing", "_doubleSided", "_width", "_height");

        // 3. meme sensibilite que l'ancien bouton
        CopyProps(old, fresh, PokeSettings);

        // 4. le bouton garde son propre visuel : celui du bloc (une 2e boite arrondie) est cache
        foreach (var vis in fresh.GetComponentsInChildren<PokeInteractableVisual>(true))
        {
            Undo.RecordObject(vis.gameObject, "Poke");
            vis.gameObject.SetActive(false);
        }
        EditorUtility.SetDirty(fresh);
        return true;
    }

    private static float Div(float a, float b) => Mathf.Abs(b) > 1e-6f ? a / b : a;

    private static void CopyProps(UnityEngine.Object from, UnityEngine.Object to, params string[] names)
    {
        var src = new SerializedObject(from);
        var dst = new SerializedObject(to);
        foreach (var n in names)
        {
            var p = src.FindProperty(n);
            if (p != null && dst.FindProperty(n) != null) dst.CopyFromSerializedProperty(p);
        }
        dst.ApplyModifiedPropertiesWithoutUndo();
    }

    // Dans le bouton seulement : ce qui pointait sur l'ancien poke (action, animation, couleurs, son)
    // pointe sur le Building Block. Rien en dehors du bouton n'est modifie.
    private static int Retarget(PokeInteractable old, PokeInteractable fresh)
    {
        int n = 0;
        foreach (var mb in old.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (mb == null || mb == old || mb.transform.IsChildOf(fresh.transform)) continue;
            var so = new SerializedObject(mb);
            var it = so.GetIterator();
            bool changed = false;
            while (it.Next(true))
            {
                if (it.propertyType != SerializedPropertyType.ObjectReference) continue;
                if (it.objectReferenceValue == old) { it.objectReferenceValue = fresh; changed = true; n++; }
            }
            if (changed) { so.ApplyModifiedProperties(); EditorUtility.SetDirty(mb); }
        }
        return n;
    }

    // Tout ce que l'installation a cree en dehors des boutons (interacteurs ajoutes au rig, objets racine).
    private static HashSet<Transform> SceneTransforms()
    {
        var set = new HashSet<Transform>();
        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) set.Add(t);
        return set;
    }

    private static int RemoveExtras(HashSet<Transform> before)
    {
        var extras = new List<GameObject>();
        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (before.Contains(t)) continue;
                if (t.parent != null && !before.Contains(t.parent)) continue;   // on ne garde que le haut de chaque ajout
                bool isOurBlock = t.name.StartsWith(BlockTag) && t.GetComponent<PokeInteractable>() != null
                                  && t.parent != null && t.parent.GetComponent<PokeInteractable>() != null;
                if (!isOurBlock) extras.Add(t.gameObject);
            }
        foreach (var go in extras) if (go != null) Undo.DestroyObjectImmediate(go);
        return extras.Count;
    }

    // exactement comme le "+" de la fenetre Building Blocks, sur les objets selectionnes
    private static async Task InstallOn(List<GameObject> targets)
    {
        if (targets.Count == 0) return;
        Type utils = FindType("Meta.XR.BuildingBlocks.Editor.Utils") ?? throw new Exception("SDK Meta : Utils introuvable");
        var get = utils.GetMethod("GetBlockData", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                      null, new[] { typeof(string) }, null)
                  ?? throw new Exception("SDK Meta : GetBlockData introuvable");
        var data = get.Invoke(null, new object[] { PokeBlockId }) ?? throw new Exception("Building Block Poke Interaction introuvable");
        const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        bool Installed(GameObject t) => t == null || t.transform.Cast<Transform>().Any(c => c.name.StartsWith(BlockTag));

        var many = data.GetType().GetMethod("AddToObjects", F);
        if (many != null && targets.Count > 1)
        {
            await (Task)many.Invoke(data, new object[] { targets });
            if (targets.All(Installed)) return;
        }
        var one = data.GetType().GetMethod("AddToProject", F) ?? throw new Exception("SDK Meta : AddToProject introuvable");
        for (int i = 0; i < targets.Count; i++)
        {
            if (Installed(targets[i])) continue;
            EditorUtility.DisplayProgressBar("Poke Interaction", "Bouton " + (i + 1) + " / " + targets.Count, (i + 1f) / targets.Count);
            await (Task)one.Invoke(data, new object[] { targets[i], null });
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
