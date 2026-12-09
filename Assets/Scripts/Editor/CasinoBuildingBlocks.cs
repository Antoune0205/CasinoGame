using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Meta.XR.BuildingBlocks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// Menu "Casino/15" : remplace l'ancienne camera VR (OVRCameraRig + OVRComprehensiveInteractionRig poses a la main)
// par les Building Blocks officiels de Meta XR All-in-One, comme dans la fenetre Meta > Building Blocks :
//   Camera Rig -> Controller Tracking -> Hand Tracking -> Interactions Rig (grab, poke, ray, teleport)
//   -> Controller Interactions -> Hand Interactions
// Le joueur garde son point de depart. Les objets du casino (boutons poke, jetons grab, zones de teleportation)
// n'ont pas besoin d'etre refaits : ils fonctionnent avec les interacteurs du nouveau rig.
// A lancer dans chaque scene qui a un joueur VR : MainScene, puis ATMScene.
public static class CasinoBuildingBlocks
{
    private static readonly (string id, string name)[] Blocks =
    {
        ("e47682b9-c270-40b1-b16d-90b627a5ce1b", "Camera Rig"),
        ("5817f7c0-f2a5-45f9-a5ca-64264e0166e8", "Controller Tracking"),
        ("8b26b298-7bf4-490e-b245-a039c0184303", "Hand Tracking"),
        ("81f55626-5fad-45e9-a1df-184f330da7ba", "Interactions Rig (grab + poke + ray + teleport)"),
        ("f10154e0-16b2-492f-97d0-6639f69e7df6", "Controller Interactions"),
        ("0393ca30-f2a9-4865-a40f-f9a68d01c3a9", "Hand Interactions"),
    };

    private static bool running;

    [MenuItem("Casino/15 - Camera VR : remplacer par les Building Blocks Meta", false, 15)]
    public static async void Run()
    {
        if (running) return;
        var scene = EditorSceneManager.GetActiveScene();
        if (!EditorUtility.DisplayDialog("Casino - Building Blocks",
                "Scene : " + scene.name + "\n\n" +
                "1. Supprime l'ancienne camera VR (OVRCameraRig, rig d'interaction, Main Camera).\n" +
                "2. Installe les Building Blocks Meta : Camera Rig, Controller Tracking, Hand Tracking, " +
                "Interactions Rig (grab / poke / ray / teleport), Controller Interactions, Hand Interactions.\n" +
                "3. Replace le joueur a son point de depart et sauvegarde la scene.\n\n" +
                "A faire aussi dans ATMScene ensuite.", "Remplacer", "Annuler"))
            return;

        running = true;
        var log = new List<string>();
        try
        {
            // 1. point de depart et suppression des anciennes cameras
            Pose spawn = new Pose(Vector3.zero, Quaternion.identity);
            bool haveSpawn = false;
            int removed = 0;
            foreach (var rig in Object.FindObjectsByType<OVRCameraRig>(FindObjectsInactive.Include))
            {
                if (rig == null || rig.GetComponent<BuildingBlock>() != null) continue;   // deja un Building Block
                if (!haveSpawn)
                {
                    float yaw = rig.transform.eulerAngles.y;
                    spawn = new Pose(rig.transform.position, Quaternion.Euler(0f, yaw, 0f));
                    haveSpawn = true;
                }
                var go = PrefabUtility.GetOutermostPrefabInstanceRoot(rig.gameObject) ?? rig.gameObject;
                Undo.DestroyObjectImmediate(go);
                removed++;
            }
            // rigs d'interaction / cameras isoles restants (hors Building Blocks)
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include)
                         .Where(t => t != null && t.parent == null).ToList())
            {
                if (t == null || t.GetComponentInChildren<BuildingBlock>(true) != null) continue;
                bool oldRig = t.name.StartsWith("OVRComprehensiveInteractionRig") || t.name.StartsWith("OVRInteraction") ||
                              (t.name == "Main Camera" && t.GetComponent<Camera>() != null);
                if (!oldRig) continue;
                Undo.DestroyObjectImmediate(t.gameObject);
                removed++;
            }
            log.Add("Anciennes cameras / rigs supprimes : " + removed);
            var bbSpawn = Object.FindAnyObjectByType<OVRCameraRig>();
            if (!haveSpawn && bbSpawn != null) { spawn = new Pose(bbSpawn.transform.position, bbSpawn.transform.rotation); haveSpawn = true; }

            // 2. installation des Building Blocks (meme code que la fenetre Building Blocks)
            foreach (var (id, name) in Blocks)
            {
                if (IsPresent(id)) { log.Add("= " + name + " (deja present)"); continue; }
                EditorUtility.DisplayProgressBar("Building Blocks", "Installation : " + name, 0.5f);
                try
                {
                    await Install(id);
                    log.Add((IsPresent(id) ? "+ " : "? ") + name);
                }
                catch (Exception e)
                {
                    var inner = e is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : e;
                    log.Add("! " + name + " : " + inner.Message);
                    Debug.LogException(inner);
                }
            }
            EditorUtility.ClearProgressBar();

            // 3. le joueur repart du meme endroit
            var newRig = Object.FindAnyObjectByType<OVRCameraRig>();
            if (newRig != null && haveSpawn)
            {
                Undo.RecordObject(newRig.transform, "Spawn");
                newRig.transform.SetPositionAndRotation(spawn.position, spawn.rotation);
                log.Add("Joueur place au point de depart " + spawn.position.ToString("F1"));
            }
            if (newRig == null) log.Add("! Aucun Camera Rig apres installation : ajoute-le depuis Meta > Building Blocks.");

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        catch (Exception e)
        {
            log.Add("! Erreur : " + e.Message);
            Debug.LogException(e);
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            running = false;
        }

        string msg = string.Join("\n", log);
        Debug.Log("[Casino] Building Blocks (" + scene.name + ") :\n" + msg);
        EditorUtility.DisplayDialog("Casino - Building Blocks", scene.name + "\n\n" + msg +
            "\n\n(+ installe, = deja la, ! probleme : voir la Console)", "OK");
    }

    private static bool IsPresent(string blockId) =>
        Object.FindObjectsByType<BuildingBlock>(FindObjectsInactive.Include).Any(b => b.BlockId == blockId);

    // Les fonctions d'installation des Building Blocks sont internes au SDK Meta : on les appelle par reflexion,
    // exactement comme le bouton "+" de la fenetre Building Blocks (BlockData.AddToProject).
    private static async Task Install(string blockId)
    {
        var utils = FindType("Meta.XR.BuildingBlocks.Editor.Utils")
                    ?? throw new Exception("SDK Meta : Utils introuvable");
        var get = utils.GetMethod("GetBlockData", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                      null, new[] { typeof(string) }, null)
                  ?? throw new Exception("SDK Meta : GetBlockData introuvable");
        var data = get.Invoke(null, new object[] { blockId })
                   ?? throw new Exception("bloc introuvable dans le SDK (id " + blockId + ")");
        var add = data.GetType().GetMethod("AddToProject", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                  ?? throw new Exception("SDK Meta : AddToProject introuvable");
        var task = (Task)add.Invoke(data, new object[] { null, null });
        await task;
    }

    private static Type FindType(string fullName) =>
        AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(fullName, false)).FirstOrDefault(t => t != null);
}
