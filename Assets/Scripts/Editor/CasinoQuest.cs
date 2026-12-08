using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Menu "Casino/12" : prepare le projet pour le Meta Quest 3, avec les manettes ET les mains.
//  - le rig de la scene (OVRComprehensiveInteractionRig, building blocks) contient deja les mains,
//    mais le projet etait regle sur "Controllers Only" : le casque n'activait jamais le suivi des mains ;
//  - on passe en "Controllers And Hands" (frequence haute), on met a jour AndroidManifest.xml
//    (permission + feature hand tracking), et on bascule la plateforme sur Android si besoin ;
//  - nettoyage : retire les barrieres a cordon de la demo (Fence_07 / Fence_08) restees pres du distributeur.
public static class CasinoQuest
{
    private const string ConfigPath = "Assets/Oculus/OculusProjectConfig.asset";

    [MenuItem("Casino/12 - Preparer pour Meta Quest 3 (casque + mains)", false, 12)]
    public static void Prepare()
    {
        // 1. suivi des mains
        var config = OVRProjectConfig.CachedProjectConfig;
        if (config == null) config = AssetDatabase.LoadAssetAtPath<OVRProjectConfig>(ConfigPath);
        if (config == null)
        {
            EditorUtility.DisplayDialog("Casino", "OculusProjectConfig introuvable. Ouvre Meta > Tools > Project Setup Tool une fois, puis relance ce menu.", "OK");
            return;
        }
        config.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.ControllersAndHands;
        config.handTrackingFrequency = OVRProjectConfig.HandTrackingFrequency.HIGH;
        OVRProjectConfig.CommitProjectConfig(config);

        // 2. manifeste Android (permission com.oculus.permission.HAND_TRACKING + feature oculus.software.handtracking)
        OVRManifestPreprocessor.GenerateOrUpdateAndroidManifest(true);
        string manifest = System.IO.File.ReadAllText("Assets/Plugins/Android/AndroidManifest.xml");
        bool handsInManifest = manifest.Contains("HAND_TRACKING") || manifest.Contains("handtracking");

        // 3. nettoyage de la scene principale
        int removed = 0;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include)
                     .Where(t => t != null && (t.name == "Fence_07" || t.name == "Fence_08") &&
                                 PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject))
                     .ToList())
        {
            Undo.DestroyObjectImmediate(t.gameObject);
            removed++;
        }
        if (removed > 0)
        {
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        // 4. plateforme Android (le Quest 3 est un appareil Android)
        string platform = "deja sur Android";
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
        {
            if (EditorUtility.DisplayDialog("Casino",
                    "Le projet n'est pas en plateforme Android.\nBasculer maintenant ? (Unity va reimporter des assets, ca peut prendre quelques minutes)",
                    "Basculer sur Android", "Plus tard"))
            {
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
                platform = "basculee sur Android";
            }
            else platform = "PAS encore sur Android (File > Build Profiles > Android > Switch Platform)";
        }

        AssetDatabase.SaveAssets();
        string msg = "Pret pour le Meta Quest 3 !\n\n" +
                     "- Suivi des mains : manettes + mains (frequence haute)\n" +
                     "- AndroidManifest.xml : " + (handsInManifest ? "hand tracking ajoute" : "a verifier (Meta > Tools > Project Setup Tool)") + "\n" +
                     "- Plateforme : " + platform + "\n" +
                     "- Barrieres de demo retirees : " + removed + "\n\n" +
                     "Branche le casque en USB-C puis File > Build And Run.\n" +
                     "Dans le casque : pose les manettes, montre tes mains, elles apparaissent.";
        Debug.Log("[Casino] " + msg.Replace("\n", " "));
        EditorUtility.DisplayDialog("Casino", msg, "OK");
    }
}
