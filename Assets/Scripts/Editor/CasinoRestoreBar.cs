using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Puts the interactive bar (counter + barman) back in the scene if it disappeared
// (e.g. scene saved in Unity on top of a GitHub pull). Position = the one from the "Bar merge" commit.
public static class CasinoRestoreBar
{
    private const string PrefabPath = "Assets/Casino/Bar/Bar_Interactive.prefab";

    [MenuItem("Casino/Fix: put the bar and the barman back", false, 40)]
    public static void Run()
    {
        if (Object.FindAnyObjectByType<BarInteractive>(FindObjectsInactive.Include) != null)
        {
            Debug.Log("[Casino] The interactive bar is already in the scene.");
            return;
        }
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) { Debug.LogError("[Casino] Prefab not found: " + PrefabPath); return; }
        var bar = (GameObject)PrefabUtility.InstantiatePrefab(prefab, SceneManager.GetActiveScene());
        Undo.RegisterCreatedObjectUndo(bar, "Put the bar back");
        bar.name = "Bar_Interactive";
        bar.transform.SetPositionAndRotation(new Vector3(-5.975f, 0f, 2.1f), Quaternion.Euler(0f, 90f, 0f));
        BarInteractiveSetup.UpdateBarmanAnimations();
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        Debug.Log("[Casino] Interactive bar and barman put back in the scene. Scene saved.");
    }
}
