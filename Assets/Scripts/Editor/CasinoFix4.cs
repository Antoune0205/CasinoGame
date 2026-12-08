using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using Oculus.Interaction;

// Menu "Casino/9" : les boutons du pack Meta font ~3 m de large par defaut.
// On les ramene a une taille de vrai bouton (16-25 cm) et on recree leur zone de rayon.
public static class CasinoFix4
{
    [MenuItem("Casino/9 - Taille des boutons", false, 9)]
    public static void Resize()
    {
        var log = new StringBuilder();
        int n = 0;
        var wrappers = Object.FindObjectsByType<InteractableUnityEventWrapper>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(w => w.name != "Rayon" && w.GetComponentInChildren<PokeInteractable>(true) != null && w.WhenSelect.GetPersistentEventCount() > 0)
            .ToList();
        foreach (var w in wrappers)
        {
            var target = w.WhenSelect.GetPersistentTarget(0);
            string method = w.WhenSelect.GetPersistentMethodName(0);
            if (target == null || string.IsNullOrEmpty(method)) continue;

            // supprimer l'ancienne zone de rayon
            foreach (var old in w.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Rayon").ToList())
                Undo.DestroyObjectImmediate(old.gameObject);

            var panel = w.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "ButtonPanel");
            var rends = panel != null ? new[] { panel } : w.GetComponentsInChildren<Renderer>(true);
            if (rends.Length == 0) continue;
            Bounds b = rends[0].bounds;
            foreach (var r in rends) b.Encapsulate(r.bounds);
            float width = Mathf.Max(b.size.x, b.size.z);
            if (width < 0.5f) continue;   // deja a la bonne taille (ex. boutons des tables avec croupier) : on n'y touche pas
            float wanted = (w.name.Contains("Carte") || w.name.Contains("Rester") || w.name.Contains("Distribuer_BJ")) ? 0.16f : 0.25f;
            if (width > 0.001f)
            {
                Undo.RecordObject(w.transform, "Scale");
                w.transform.localScale *= wanted / width;
            }
            var action = (UnityAction)System.Delegate.CreateDelegate(typeof(UnityAction), target, method);
            CasinoFix3.AddRay(w.gameObject, action);
            log.AppendLine(w.name + " : " + width.ToString("F2") + " m -> " + wanted + " m");
            n++;
        }
        System.IO.File.WriteAllText("Logs/casino_boutons.txt", log.ToString());
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[Casino] " + n + " boutons redimensionnes. Fais Ctrl+S.");
    }
}
