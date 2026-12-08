using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Menu "Casino/Roulette - Physical chips": updates the roulette table already in the open scene for betting with
// real chips (RouletteTableGame): gives it the grabbable chip prefab and the white chip material, and deletes the
// decorative chips that were lying on the table (Jeton_Roulette_1..6). Running it again changes nothing more.
public static class CasinoRouletteChips
{
    private const string ChipPrefabPath = "Assets/Casino/Prefabs/Jeton.prefab";
    private const string WhiteChipPath = "Assets/Casino/Materials/Jeton_Blanc.mat";
    private const string DecorativePrefix = "Jeton_Roulette";

    [MenuItem("Casino/Roulette - Physical chips (update the table)", false, 13)]
    public static void Run()
    {
        var games = Object.FindObjectsByType<RouletteTableGame>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (games.Length == 0)
        {
            EditorUtility.DisplayDialog("Casino", "No roulette table (RouletteTableGame) in the open scene.\nOpen MainScene first.", "OK");
            return;
        }
        foreach (var game in games) AssignChipAssets(game);
        int removed = DeleteDecorativeChips();

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[Casino] Roulette updated for physical chips; " + removed + " decorative chips deleted. Save the scene (Ctrl+S).");
        EditorUtility.DisplayDialog("Casino",
            "Roulette updated.\n\n" + removed + " decorative chips deleted.\nSave the scene (Ctrl+S), then Play and sit at the roulette.", "OK");
    }

    internal static void AssignChipAssets(RouletteTableGame game)
    {
        Undo.RecordObject(game, "Roulette chips");
        game.chipPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ChipPrefabPath);
        game.whiteChipMaterial = AssetDatabase.LoadAssetAtPath<Material>(WhiteChipPath);
        if (game.chipPrefab == null) Debug.LogError("[Casino] Chip prefab not found: " + ChipPrefabPath);
        EditorUtility.SetDirty(game);
    }

    // The old grabbable chips placed at the roulette for decoration (they were not used by the game).
    internal static int DeleteDecorativeChips()
    {
        var old = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(t => t != null && t.name.StartsWith(DecorativePrefix))
            .Select(t => t.gameObject).ToList();
        foreach (var go in old)
            if (go != null) Undo.DestroyObjectImmediate(go);
        return old.Count;
    }
}
