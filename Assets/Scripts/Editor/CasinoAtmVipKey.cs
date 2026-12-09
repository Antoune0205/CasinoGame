using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Menu "Casino/ATM - Add VIP chip key": adds a "VIP CHIP" key under the ATM keypad (ATMScene),
// without rebuilding the ATM room. Opens ATMScene on the side, saves it, closes it.
public static class CasinoAtmVipKey
{
    private const string AtmScenePath = "Assets/Scenes/" + AtmTravel.AtmSceneName + ".unity";

    [MenuItem("Casino/ATM - Add VIP chip key", false, 21)]
    public static void Run()
    {
        // the casino spawns the bought chip from Resources (works even if the chip isn't placed in the scene)
        if (AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Casino/Prefabs/Chip_VIP.prefab") != null)
        {
            AssetDatabase.DeleteAsset("Assets/Resources/Chip_VIP.prefab");
            AssetDatabase.CopyAsset("Assets/Casino/Prefabs/Chip_VIP.prefab", "Assets/Resources/Chip_VIP.prefab");
        }
        else Debug.LogWarning("[Casino] Assets/Casino/Prefabs/Chip_VIP.prefab not found: run Casino/Add VIP Chip first.");

        var scene = EditorSceneManager.OpenScene(AtmScenePath, OpenSceneMode.Additive);
        try
        {
            var machine = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<AtmMachine>(true)).FirstOrDefault();
            var buy = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).FirstOrDefault(t => t.name == "Key_Buy");
            if (machine == null || buy == null) { Debug.LogError("[Casino] ATM keypad not found in " + AtmScenePath); return; }
            Transform pad = buy.parent;
            var old = pad.Find("Key_VipChip");
            if (old != null) Object.DestroyImmediate(old.gameObject);

            Vector3 local = buy.localPosition + new Vector3(0f, -0.2f, 0f);
            var holder = new GameObject("Key_VipChip");
            holder.transform.SetParent(pad, false);
            holder.transform.localPosition = local;
            var key = holder.AddComponent<AtmKey>();
            key.Setup(machine, AtmKey.KeyAction.BuyVip, 0);
            var btn = CasinoGames.PokeButton(holder.transform, "Button", pad.TransformPoint(local), pad.rotation,
                                             "VIP CHIP " + CasinoBank.VipChipPrice + "$", key.Press);
            if (btn != null)
            {
                foreach (var t in btn.GetComponentsInChildren<TMP_Text>(true)) { t.fontSize *= 1.8f; t.color = new Color(1f, 0.8f, 0.3f); }
                CasinoFix3.AddRay(btn, key.Press);
            }
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Casino] VIP chip key added to the ATM (" + AtmScenePath + ").");
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
        }
    }
}
