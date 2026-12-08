using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Menu "Casino/12": prepares the project for the Meta Quest 3, with controllers AND hands.
//  - the scene's rig (OVRComprehensiveInteractionRig, building blocks) already contains the hands,
//    but the project was set to "Controllers Only": the headset never turned on hand tracking;
//  - switch to "Controllers And Hands" (high frequency), update AndroidManifest.xml
//    (permission + hand tracking feature), and switch the platform to Android if needed;
//  - cleanup: removes the demo rope barriers (Fence_07 / Fence_08) left near the ATM.
public static class CasinoQuest
{
    private const string ConfigPath = "Assets/Oculus/OculusProjectConfig.asset";

    [MenuItem("Casino/12 - Prepare for Meta Quest 3 (headset + hands)", false, 12)]
    public static void Prepare()
    {
        // 1. hand tracking
        var config = OVRProjectConfig.CachedProjectConfig;
        if (config == null) config = AssetDatabase.LoadAssetAtPath<OVRProjectConfig>(ConfigPath);
        if (config == null)
        {
            EditorUtility.DisplayDialog("Casino", "OculusProjectConfig not found. Open Meta > Tools > Project Setup Tool once, then run this menu again.", "OK");
            return;
        }
        config.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.ControllersAndHands;
        config.handTrackingFrequency = OVRProjectConfig.HandTrackingFrequency.HIGH;
        OVRProjectConfig.CommitProjectConfig(config);

        // 2. Android manifest (permission com.oculus.permission.HAND_TRACKING + feature oculus.software.handtracking)
        OVRManifestPreprocessor.GenerateOrUpdateAndroidManifest(true);
        string manifest = System.IO.File.ReadAllText("Assets/Plugins/Android/AndroidManifest.xml");
        bool handsInManifest = manifest.Contains("HAND_TRACKING") || manifest.Contains("handtracking");

        // 3. cleanup of the main scene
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

        // 4. Android platform (the Quest 3 is an Android device)
        string platform = "already on Android";
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
        {
            if (EditorUtility.DisplayDialog("Casino",
                    "The project is not on the Android platform.\nSwitch now? (Unity will reimport assets, this can take a few minutes)",
                    "Switch to Android", "Later"))
            {
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
                platform = "switched to Android";
            }
            else platform = "NOT on Android yet (File > Build Profiles > Android > Switch Platform)";
        }

        AssetDatabase.SaveAssets();
        string msg = "Ready for the Meta Quest 3!\n\n" +
                     "- Hand tracking: controllers + hands (high frequency)\n" +
                     "- AndroidManifest.xml: " + (handsInManifest ? "hand tracking added" : "to check (Meta > Tools > Project Setup Tool)") + "\n" +
                     "- Platform: " + platform + "\n" +
                     "- Demo barriers removed: " + removed + "\n\n" +
                     "Connect the headset with USB-C then File > Build And Run.\n" +
                     "In the headset: put the controllers down, show your hands, they appear.";
        Debug.Log("[Casino] " + msg.Replace("\n", " "));
        EditorUtility.DisplayDialog("Casino", msg, "OK");
    }
}
