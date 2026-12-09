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
            Debug.Log("[VrComfort] Headset: jump off, collisions with every layer, wall blocking on.");
            watchWalls = true;
        }
        else Destroy(gameObject);
    }

    // ------------------------------------------------------------------ walls
    // Whatever the way of moving (stick, teleport, walking for real in the room), if the head ends up
    // inside a wall, the player is put back where the head was last outside of it.
    private bool watchWalls, hasGood;
    private Vector3 lastGood;
    private OVRCameraRig rig;

    private void LateUpdate()
    {
        if (!watchWalls || CasinoPlayer.Seated) { hasGood = false; return; }
        if (rig == null) rig = FindAnyObjectByType<OVRCameraRig>();
        if (rig == null || rig.centerEyeAnchor == null) return;
        Vector3 head = rig.centerEyeAnchor.position;
        bool inWall = false;
        foreach (var c in Physics.OverlapSphere(head, 0.12f, ~0, QueryTriggerInteraction.Ignore))
            if (IsWall(c)) { inWall = true; break; }
        if (!inWall) { lastGood = head; hasGood = true; return; }
        if (!hasGood) return;
        Vector3 back = lastGood - head;
        back.y = 0f;
        rig.transform.position += back;
    }

    // a wall: static, tall, thin
    private static bool IsWall(Collider c)
    {
        if (c.attachedRigidbody != null) return false;
        Bounds b = c.bounds;
        float thin = Mathf.Min(b.size.x, b.size.z), wide = Mathf.Max(b.size.x, b.size.z);
        return b.size.y > 1.8f && thin < 0.8f && wide > 0.8f;
    }
}
