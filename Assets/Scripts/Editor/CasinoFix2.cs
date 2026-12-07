using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using Oculus.Interaction;
using Oculus.Interaction.Locomotion;
using Oculus.Interaction.Surfaces;

// Menu "Casino/7" :
//  - limites de la carte : sol de securite invisible, porte exterieure bloquee,
//    teleportation limitee aux sols des 3 salles (plus de plan infini) ;
//  - tous les boutons poke deviennent aussi activables au rayon (viser + gachette).
public static class CasinoFix2
{
    [MenuItem("Casino/7 - Limites de la carte + boutons au rayon", false, 7)]
    public static void Apply()
    {
        if (GameObject.Find("Limites_Carte") != null)
        {
            EditorUtility.DisplayDialog("Casino", "Deja fait (objet 'Limites_Carte' present).", "OK");
            return;
        }
        var root = new GameObject("Limites_Carte");
        Undo.RegisterCreatedObjectUndo(root, "Limites");

        // 1. sol de securite invisible sous toute la carte
        var net = new GameObject("Sol_Securite");
        net.transform.SetParent(root.transform, false);
        var nc = net.AddComponent<BoxCollider>();
        nc.center = new Vector3(0f, -0.06f, 0f);
        nc.size = new Vector3(300f, 0.1f, 300f);

        // 2. murs invisibles : porte exterieure + enceinte autour du batiment
        InvisibleWall(root.transform, "Barriere_Porte", new Vector3(0f, 1.5f, -10f), new Vector3(3.2f, 3f, 0.3f));

        // 3. teleportation limitee aux sols
        string[] floors = { "Plane", "Sol_Salle_Jeux", "Sol_Hall" };
        var teleports = Object.FindObjectsByType<TeleportInteractable>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        var template = teleports.FirstOrDefault();
        int tp = 0;
        if (template != null)
        {
            foreach (string f in floors)
            {
                var floor = GameObject.Find(f);
                var col = floor != null ? floor.GetComponent<Collider>() : null;
                if (col == null) { Debug.LogWarning("[Casino] Sol sans collider : " + f); continue; }
                var copy = Object.Instantiate(template.gameObject, root.transform);
                copy.name = "Teleport_" + f;
                var surf = copy.AddComponent<ColliderSurface>();
                surf.InjectAllColliderSurface(col);
                copy.GetComponent<TeleportInteractable>().InjectSurface(surf);
                tp++;
            }
            foreach (var t in teleports)
            {
                Undo.RecordObject(t.gameObject, "Disable");
                t.gameObject.SetActive(false); // ancien plan infini
            }
        }
        else Debug.LogWarning("[Casino] Aucune zone de teleportation trouvee.");

        // 4. boutons : ajout du rayon
        int rays = 0;
        var wrappers = Object.FindObjectsByType<InteractableUnityEventWrapper>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var w in wrappers)
        {
            if (w.GetComponentInChildren<PokeInteractable>(true) == null) continue;
            if (w.WhenSelect.GetPersistentEventCount() == 0) continue;
            var target = w.WhenSelect.GetPersistentTarget(0);
            string method = w.WhenSelect.GetPersistentMethodName(0);
            if (target == null || string.IsNullOrEmpty(method)) continue;

            var rends = w.GetComponentsInChildren<Renderer>();
            if (rends.Length == 0) continue;
            Bounds b = rends[0].bounds;
            foreach (var r in rends) b.Encapsulate(r.bounds);

            var go = new GameObject("Rayon");
            Undo.RegisterCreatedObjectUndo(go, "Rayon");
            go.transform.SetParent(w.transform, true);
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
            var rw = Undo.AddComponent<InteractableUnityEventWrapper>(go);
            rw.InjectAllInteractableUnityEventWrapper(ray);
            var action = (UnityAction)System.Delegate.CreateDelegate(typeof(UnityAction), target, method);
            UnityEventTools.AddPersistentListener(rw.WhenSelect, action);
            EditorUtility.SetDirty(rw);
            rays++;
        }

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[Casino] Limites posees, " + tp + " zones de teleportation, " + rays + " boutons utilisables au rayon. Fais Ctrl+S.");
    }

    private static void InvisibleWall(Transform parent, string name, Vector3 pos, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.AddComponent<BoxCollider>().size = size;
    }
}
