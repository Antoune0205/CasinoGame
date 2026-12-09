using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Menu "Casino/Physical chips (roulette + blackjack)": updates the roulette and blackjack tables already in the open
// scene for betting with real chips (RouletteTableGame, BlackjackTableGame): gives them the grabbable chip prefab and
// the white chip material, and deletes every other chip on the tables: the decorative chips on the roulette, the
// stacks in the dealers' trays, the loose chips on the blackjack table and the CHIP button that spawned them.
// The only chips left are the player's own (made by the games). Running it again changes nothing more.
public static class CasinoRouletteChips
{
    private const string ChipPrefabPath = "Assets/Casino/Prefabs/Chip.prefab";
    private const string WhiteChipPath = "Assets/Casino/Materials/White_Chip.mat";
    private const string DecorativePrefix = "Roulette_Chip";

    [MenuItem("Casino/Physical chips (roulette + blackjack)", false, 13)]
    public static void Run()
    {
        var games = Object.FindObjectsByType<RouletteTableGame>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var tables = Object.FindObjectsByType<BlackjackTableGame>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (games.Length == 0 && tables.Length == 0)
        {
            EditorUtility.DisplayDialog("Casino", "No roulette or blackjack table in the open scene.\nOpen MainScene first.", "OK");
            return;
        }
        foreach (var game in games) AssignChipAssets(game);
        foreach (var table in tables) AssignChipAssets(table);
        int removed = DeleteOldChips();

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[Casino] " + games.Length + " roulette and " + tables.Length + " blackjack tables updated for physical chips; "
                  + removed + " decorative chips deleted. Save the scene (Ctrl+S).");
        EditorUtility.DisplayDialog("Casino",
            games.Length + " roulette and " + tables.Length + " blackjack tables updated.\n\n" + removed
            + " old chips / chip button deleted.\nSave the scene (Ctrl+S), then Play and sit at a table.", "OK");
    }

    internal static void AssignChipAssets(RouletteTableGame game)
    {
        Undo.RecordObject(game, "Roulette chips");
        game.chipPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ChipPrefabPath);
        game.whiteChipMaterial = AssetDatabase.LoadAssetAtPath<Material>(WhiteChipPath);
        if (game.chipPrefab == null) Debug.LogError("[Casino] Chip prefab not found: " + ChipPrefabPath);
        EditorUtility.SetDirty(game);
    }

    internal static void AssignChipAssets(BlackjackTableGame game)
    {
        Undo.RecordObject(game, "Blackjack chips");
        game.chipPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ChipPrefabPath);
        game.whiteChipMaterial = AssetDatabase.LoadAssetAtPath<Material>(WhiteChipPath);
        if (game.chipPrefab == null) Debug.LogError("[Casino] Chip prefab not found: " + ChipPrefabPath);
        EditorUtility.SetDirty(game);
    }

    // Every chip that is not the player's own (none of them was used by the games):
    //  - the decorative chips placed at the roulette (Roulette_Chip_1..6, before the translation Jeton_Roulette_1..6);
    //  - the stacks in the dealers' chip trays of the blackjack and roulette tables (Stack_0..7, before: Pile_0..7);
    //  - the loose grabbable chips on the blackjack table (group "Chips", before: "Jetons", under Casino_Criteres),
    //    the CHIP button that spawned more of them (CasinoButton) and its spawn point.
    internal static int DeleteOldChips()
    {
        var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var tableRoots = new HashSet<Transform>();
        foreach (var g in Object.FindObjectsByType<RouletteTableGame>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (g.transform.parent != null) tableRoots.Add(g.transform.parent);
        foreach (var g in Object.FindObjectsByType<BlackjackTableGame>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (g.transform.parent != null) tableRoots.Add(g.transform.parent);
        var stackName = new Regex(@"^(Stack|Pile)_\d+$");

        var old = new List<GameObject>();
        foreach (var t in all)
        {
            if (t == null) continue;
            string n = t.name;
            bool remove =
                n.StartsWith(DecorativePrefix) || n.StartsWith("Jeton_Roulette")
                || (t.parent != null && tableRoots.Contains(t.parent) && stackName.IsMatch(n))
                || (t.parent != null && IsCriteria(t.parent) && (n == "Chips" || n == "Jetons" || n == "SpawnPoint_Chip" || n == "PointApparition_Jeton"))
                || t.GetComponent<CasinoButton>() != null;
            if (remove) old.Add(t.gameObject);
        }
        int count = 0;
        foreach (var go in old)
        {
            if (go == null) continue;   // already gone with its parent
            Undo.DestroyObjectImmediate(go);
            count++;
        }
        return count;
    }

    private static bool IsCriteria(Transform t) => t.name == "Casino_Criteres" || t.name == "Casino_Requirements";
}
