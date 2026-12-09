using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

// Menu "Casino/Fix: Quest 3 controllers (OpenXR)": turns on the OpenXR interaction profile of the Quest 3
// controllers (Meta Quest Touch Plus) next to the old Touch profile, for PC (Link) and Android (APK).
// Without it, the Quest 3 controllers can be badly recognized: no ray, no buttons.
public static class CasinoQuestControllers
{
    private static readonly string[] Profiles = { "MetaQuestTouchPlusControllerProfile", "OculusTouchControllerProfile" };

    [MenuItem("Casino/Fix: Quest 3 controllers (OpenXR)", false, 45)]
    public static void Run()
    {
        string log = "";
        foreach (var group in new[] { BuildTargetGroup.Standalone, BuildTargetGroup.Android })
        {
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
            if (settings == null) { log += group + ": no OpenXR settings\n"; continue; }
            foreach (var f in settings.GetFeatures<OpenXRFeature>().Where(f => Profiles.Contains(f.GetType().Name)))
            {
                if (!f.enabled) { f.enabled = true; EditorUtility.SetDirty(f); log += group + ": " + f.GetType().Name + " ON\n"; }
                else log += group + ": " + f.GetType().Name + " already on\n";
            }
            EditorUtility.SetDirty(settings);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[Casino] OpenXR controller profiles:\n" + log);
    }
}
