using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;

// Menu "Casino/Traduire les textes en anglais" : remplace tous les textes affiches en francais.
public static class CasinoEnglish
{
    private static readonly Dictionary<string, string> Map = new Dictionary<string, string>
    {
        { "BIENVENUE", "WELCOME" },
        { "ACCUEIL", "RECEPTION" },
        { "CAISSE", "CASHIER" },
        { "BONNE CHANCE", "GOOD LUCK" },
        { "JEUX DE TABLE", "TABLE GAMES" },
        { "MACHINES A SOUS & BAR", "SLOTS & BAR" },
        { "JETON", "CHIP" },
        { "LANCER", "SPIN" },
        { "JOUER", "PLAY" },
        { "DISTRIBUER", "DEAL" },
        { "CARTE", "HIT" },
        { "RESTER", "STAND" },
        { "Faites vos jeux", "Place your bets" },
        { "Mise 10", "Bet 10" },
    };

    [MenuItem("Casino/Traduire les textes en anglais", false, 41)]
    public static void Translate()
    {
        int n = 0;
        foreach (var t in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!t.gameObject.scene.IsValid()) continue;
            string key = t.text.Trim();
            if (Map.TryGetValue(key, out string en))
            {
                Undo.RecordObject(t, "Translate");
                t.text = en;
                EditorUtility.SetDirty(t);
                n++;
            }
        }
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[Casino] " + n + " textes traduits en anglais. Fais Ctrl+S.");
    }
}
