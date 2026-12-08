using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using Oculus.Interaction;

// Menu "Casino/9": the Meta pack's buttons are ~3 m wide by default.
// They are scaled down to the size of a real button (16-25 cm) and their ray area is created again.
public static class CasinoFix4
{
    [MenuItem("Casino/9 - Button size", false, 9)]
    public static void Resize()
    {
        var log = new StringBuilder();
        int n = 0;
        var wrappers = Object.FindObjectsByType<InteractableUnityEventWrapper>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(w => w.name != "Ray" && w.GetComponentInChildren<PokeInteractable>(true) != null && w.WhenSelect.GetPersistentEventCount() > 0)
            .ToList();
        foreach (var w in wrappers)
        {
            var target = w.WhenSelect.GetPersistentTarget(0);
            string method = w.WhenSelect.GetPersistentMethodName(0);
            if (target == null || string.IsNullOrEmpty(method)) continue;

            // delete the old ray area
            foreach (var old in w.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Ray").ToList())
                Undo.DestroyObjectImmediate(old.gameObject);

            var panel = w.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "ButtonPanel");
            var rends = panel != null ? new[] { panel } : w.GetComponentsInChildren<Renderer>(true);
            if (rends.Length == 0) continue;
            Bounds b = rends[0].bounds;
            foreach (var r in rends) b.Encapsulate(r.bounds);
            float width = Mathf.Max(b.size.x, b.size.z);
            if (width < 0.5f) continue;   // already the right size (e.g. buttons of the tables with a dealer): leave them
            float wanted = (w.name.Contains("Card") || w.name.Contains("Stand") || w.name.Contains("Deal_Button_BJ")) ? 0.16f : 0.25f;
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
        System.IO.File.WriteAllText("Logs/casino_buttons.txt", log.ToString());
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[Casino] " + n + " buttons resized. Press Ctrl+S.");
    }
}
