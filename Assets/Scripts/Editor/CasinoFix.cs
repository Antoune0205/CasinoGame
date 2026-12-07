using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class CasinoFix
{
    // 3_Actor est un personnage "jouable" (clavier/souris, ancien systeme Input) : il plante en VR.
    // On le remplace par un personnage decoratif (200) au meme endroit.
    [MenuItem("Casino/Corriger : personnage de l'accueil", false, 40)]
    public static void FixReceptionist()
    {
        var old = GameObject.Find("3_Actor");
        if (old == null) { Debug.Log("[Casino] 3_Actor deja remplace."); return; }
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ithappy/Casino_Free/Prefabs/Ready_Characters/200.prefab");
        if (prefab == null) { Debug.LogError("[Casino] Prefab 200 introuvable."); return; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, old.transform.parent);
        go.name = "Hotesse_Accueil";
        go.transform.SetPositionAndRotation(old.transform.position, old.transform.rotation);
        Undo.RegisterCreatedObjectUndo(go, "Accueil");
        Undo.DestroyObjectImmediate(old);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[Casino] Personnage de l'accueil remplace. Fais Ctrl+S.");
    }

    // Les cartes du pack ont un Mesh Collider concave : interdit avec un Rigidbody (elles ne se saisissent pas).
    [MenuItem("Casino/Corriger : collisions des cartes", false, 42)]
    public static void FixCards()
    {
        int n = 0;
        foreach (var rb in Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None))
            foreach (var mc in rb.GetComponentsInChildren<MeshCollider>(true))
                if (!mc.convex) { Undo.RecordObject(mc, "Convex"); mc.convex = true; n++; }
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[Casino] " + n + " colliders de cartes corriges. Fais Ctrl+S.");
    }
}
