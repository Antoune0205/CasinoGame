using System.Collections;
using Oculus.Interaction.Locomotion;
using UnityEngine;
using UnityEngine.SceneManagement;

// VR comfort settings applied at runtime, so nothing has to be changed by hand in the rig:
//  - no jump on the A button (A is used to play the slot machines);
//  - the Meta character controller collides with everything (walls included).
// Also gives the player's head for the scripts that need it (Camera.main can be missing in VR).
public class VrComfort : MonoBehaviour
{
    public static bool HeadTracked()
    {
        var head = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.Head);
        return head.isValid && head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool t) && t;
    }

    // the player's eyes: the main camera, or the VR rig's center eye
    public static Transform Head()
    {
        var cam = Camera.main;
        if (cam != null && cam.isActiveAndEnabled) return cam.transform;
        var rig = FindAnyObjectByType<OVRCameraRig>();
        return rig != null ? rig.centerEyeAnchor : null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnLoaded;
        SceneManager.sceneLoaded += OnLoaded;
        Spawn();
    }

    private static void OnLoaded(Scene s, LoadSceneMode m) => Spawn();

    private static void Spawn()
    {
        if (FindAnyObjectByType<OVRCameraRig>() == null) return;
        new GameObject("[VrComfort]").AddComponent<VrComfort>();
    }

    private IEnumerator Start()
    {
        for (float t = 0f; t < 30f && !HeadTracked(); t += Time.deltaTime) yield return null;
        if (HeadTracked())
        {
            foreach (var loco in FindObjectsByType<FirstPersonLocomotor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                loco.JumpForce = 0f;
            foreach (var cc in FindObjectsByType<Oculus.Interaction.Locomotion.CharacterController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                cc.LayerMask = ~0;
            Debug.Log("[VrComfort] Headset: jump off, collisions with every layer.");
        }
        Destroy(gameObject);
    }
}
