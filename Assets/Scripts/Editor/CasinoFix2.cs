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
//  - map limits: invisible safety floor, outside door blocked,
//    teleportation limited to the floors of the 3 rooms (no more infinite plane);
//  - every poke button can also be pressed with the ray (aim + trigger).
public static class CasinoFix2
{
    [MenuItem("Casino/7 - Map limits + ray buttons", false, 7)]
    public static void Apply()
    {
        if (GameObject.Find("Card_Limits") != null)
        {
            EditorUtility.DisplayDialog("Casino", "Already done (object 'Card_Limits' present).", "OK");
            return;
        }
        var root = new GameObject("Card_Limits");
        Undo.RegisterCreatedObjectUndo(root, "Limits");

        // 1. invisible safety floor under the whole map
        var net = new GameObject("Security_Floor");
        net.transform.SetParent(root.transform, false);
        var nc = net.AddComponent<BoxCollider>();
        nc.center = new Vector3(0f, -0.06f, 0f);
        nc.size = new Vector3(300f, 0.1f, 300f);

        // 2. invisible walls: outside door + fence around the building
        InvisibleWall(root.transform, "Door_Barrier", new Vector3(0f, 1.5f, -10f), new Vector3(3.2f, 3f, 0.3f));

        // 3. teleportation limited to the floors
        string[] floors = { "Plane", "Games_Room_Floor", "Hall_Floor" };
        var teleports = Object.FindObjectsByType<TeleportInteractable>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        var template = teleports.FirstOrDefault();
        int tp = 0;
        if (template != null)
        {
            foreach (string f in floors)
            {
                var floor = GameObject.Find(f);
                var col = floor != null ? floor.GetComponent<Collider>() : null;
                if (col == null) { Debug.LogWarning("[Casino] Floor without a collider: " + f); continue; }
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
                t.gameObject.SetActive(false); // old infinite plane
            }
        }
        else Debug.LogWarning("[Casino] No teleport area found.");

        // 4. buttons: adding the ray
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

            var go = new GameObject("Ray");
            Undo.RegisterCreatedObjectUndo(go, "Ray");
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
        Debug.Log("[Casino] Limits placed, " + tp + " teleport areas, " + rays + " buttons usable with the ray. Press Ctrl+S.");
    }

    private static void InvisibleWall(Transform parent, string name, Vector3 pos, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.AddComponent<BoxCollider>().size = size;
    }
}
