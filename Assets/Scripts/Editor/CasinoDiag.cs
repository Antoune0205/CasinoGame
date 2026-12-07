using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class CasinoDiag
{
    [MenuItem("Casino/Diagnostic", false, 60)]
    public static void Diag()
    {
        var sb = new StringBuilder();
        foreach (string name in new[] { "Slot_Machine_01 (3)", "Slot_Machine_02" })
        {
            var m = GameObject.Find(name);
            if (m == null) { sb.AppendLine("pas de " + name); continue; }
            sb.AppendLine("MACHINE " + name + " pos " + m.transform.position.ToString("F3") + " lossy " + m.transform.lossyScale.ToString("F3") + " fwd " + m.transform.forward.ToString("F2"));
            foreach (var r in m.GetComponentsInChildren<Renderer>(true))
                sb.AppendLine("  R " + r.GetType().Name + " " + r.name + " center " + r.bounds.center.ToString("F2") + " size " + r.bounds.size.ToString("F2"));
            foreach (var t in m.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Bouton_Play" || t.name == "Ecran"))
                sb.AppendLine("  " + t.name + " pos " + t.position.ToString("F2") + " lossy " + t.lossyScale.ToString("F2"));
        }
        System.IO.File.WriteAllText("Logs/casino_diag.txt", sb.ToString());
        Debug.Log("[Diag] ecrit dans Logs/casino_diag.txt");
    }
}
