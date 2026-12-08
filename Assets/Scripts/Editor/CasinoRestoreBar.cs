using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Remet le bar interactif (comptoir + barman) dans la scene s'il a disparu
// (ex : scene sauvegardee dans Unity par-dessus un pull GitHub). Position = celle du commit "Bar merge".
public static class CasinoRestoreBar
{
    private const string PrefabPath = "Assets/Casino/Bar/Bar_Interactif.prefab";

    [MenuItem("Casino/Corriger : remettre le bar et le barman", false, 40)]
    public static void Run()
    {
        if (Object.FindAnyObjectByType<BarInteractif>(FindObjectsInactive.Include) != null)
        {
            Debug.Log("[Casino] Le bar interactif est deja dans la scene.");
            return;
        }
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) { Debug.LogError("[Casino] Prefab introuvable : " + PrefabPath); return; }
        var bar = (GameObject)PrefabUtility.InstantiatePrefab(prefab, SceneManager.GetActiveScene());
        Undo.RegisterCreatedObjectUndo(bar, "Remettre le bar");
        bar.name = "Bar_Interactif";
        bar.transform.SetPositionAndRotation(new Vector3(-5.975f, 0f, 2.1f), Quaternion.Euler(0f, 90f, 0f));
        BarInteractifSetup.UpdateBarmanAnimations();
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        Debug.Log("[Casino] Bar interactif et barman remis dans la scene. Scene sauvegardee.");
    }
}
