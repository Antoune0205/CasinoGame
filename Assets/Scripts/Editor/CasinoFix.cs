using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class CasinoFix
{
    // 3_Actor is a "playable" character (keyboard/mouse, old Input system): it crashes in VR.
    // It is replaced by a decorative character (200) at the same place.
    [MenuItem("Casino/Fix: reception character", false, 40)]
    public static void FixReceptionist()
    {
        var old = GameObject.Find("3_Actor");
        if (old == null) { Debug.Log("[Casino] 3_Actor already replaced."); return; }
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ithappy/Casino_Free/Prefabs/Ready_Characters/200.prefab");
        if (prefab == null) { Debug.LogError("[Casino] Prefab 200 not found."); return; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, old.transform.parent);
        go.name = "Reception_Hostess";
        go.transform.SetPositionAndRotation(old.transform.position, old.transform.rotation);
        Undo.RegisterCreatedObjectUndo(go, "Reception");
        Undo.DestroyObjectImmediate(old);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[Casino] Reception character replaced. Press Ctrl+S.");
    }

    // The pack's cards have a concave Mesh Collider: not allowed with a Rigidbody (they can't be grabbed).
    [MenuItem("Casino/Fix: card collisions", false, 42)]
    public static void FixCards()
    {
        int n = 0;
        foreach (var rb in Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None))
            foreach (var mc in rb.GetComponentsInChildren<MeshCollider>(true))
                if (!mc.convex) { Undo.RecordObject(mc, "Convex"); mc.convex = true; n++; }
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[Casino] " + n + " card colliders fixed. Press Ctrl+S.");
    }
}
