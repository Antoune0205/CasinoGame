using System.Collections;
using System.Collections.Generic;
using Oculus.Interaction.Locomotion;
using UnityEngine;
using UnityEngine.SceneManagement;

// VR: gives the player the same height as the casino's characters (dealers, barman, guests).
// The headset reports the real eye height of the person, and it is wrong if they play seated,
// if the Quest floor (Guardian) is badly set, or if the headset runs in "eye level" mode (with Quest Link
// for instance): then the eyes end up at the floor, the NPCs look like giants and the texts float around. The game measures the eye height of the characters in the scene,
// then shifts the player with the Meta locomotor's HeightOffset so that their eyes match it.
// Done a few seconds after each scene loads, and each time the player stands up from a table.
// Nothing to set up: it starts by itself. No effect in desktop test mode.
public class PlayerHeight : MonoBehaviour
{
    private const float DefaultEye = 1.62f;          // if no character is found
    private const float MinEye = 1.45f, MaxEye = 1.80f;

    private static PlayerHeight instance;
    private static float sceneEye = -1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (instance != null) return;
        var go = new GameObject("[PlayerHeight]");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<PlayerHeight>();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() { instance = null; sceneEye = -1f; autoOffset = 0f; manualOffset = 0f; seatedExtra = 0f; }

    private void OnEnable() { SceneManager.sceneLoaded += OnSceneLoaded; }
    private void OnDisable() { SceneManager.sceneLoaded -= OnSceneLoaded; }

    private void Start() { StartCoroutine(CalibrateLater()); }

    // ------------------------------------------------------------------ manual adjustment
    // Left controller X = higher, Y = lower (5 cm per press). Keyboard: Page Up / Page Down.
    private static float autoOffset, manualOffset, seatedExtra;
    private float seatTimer;
    private bool lastX, lastY;

    // Seated at a table: the eyes go exactly where the table expects them (seat pose), so the hands are
    // at table height and the chips can be grabbed. Standing up again restores the standing height.
    private void SeatedHeight()
    {
        if (!VrComfort.HeadTracked()) return;
        if (!CasinoPlayer.Seated || CasinoPlayer.SeatPose == null)
        {
            if (seatedExtra != 0f) { seatedExtra = 0f; Apply(); }
            return;
        }
        seatTimer -= Time.deltaTime;
        if (seatTimer > 0f) return;
        seatTimer = 0.5f;
        var rig = FindAnyObjectByType<OVRCameraRig>();
        if (rig == null || rig.centerEyeAnchor == null) return;
        float delta = CasinoPlayer.SeatPose.position.y - rig.centerEyeAnchor.position.y;
        if (Mathf.Abs(delta) < 0.03f) return;
        seatedExtra += delta;
        Apply();
    }

    private static void Apply()
    {
        var rig = FindAnyObjectByType<OVRCameraRig>();
        if (rig == null || rig.trackingSpace == null) return;
        Vector3 p = rig.trackingSpace.localPosition;
        rig.trackingSpace.localPosition = new Vector3(p.x, autoOffset + manualOffset + seatedExtra, p.z);
    }

    private void Update()
    {
        SeatedHeight();
        int step = 0;
        var left = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.LeftHand);
        if (left.isValid)
        {
            left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool x);
            left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool y);
            if (x && !lastX) step = 1;
            if (y && !lastY) step = -1;
            lastX = x; lastY = y;
        }
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && kb.pageUpKey.wasPressedThisFrame) step = 1;
        if (kb != null && kb.pageDownKey.wasPressedThisFrame) step = -1;
        if (step == 0 || !VrComfort.HeadTracked()) return;
        manualOffset = Mathf.Clamp(manualOffset + step * 0.05f, -0.6f, 0.8f);
        Apply();
        Debug.Log("[PlayerHeight] manual height " + (manualOffset >= 0 ? "+" : "") + manualOffset.ToString("0.00") + " m");
    }

    private void OnSceneLoaded(Scene s, LoadSceneMode m)
    {
        sceneEye = -1f;
        StartCoroutine(CalibrateLater());
    }

    // asks for "floor level" tracking, then calibrates several times during the first seconds
    // (the headset pose is not valid during the first frames, and the Quest may recenter at start)
    private IEnumerator CalibrateLater()
    {
        RequestFloorOrigin();
        int done = 0;
        for (int i = 0; i < 20 && done < 4; i++)
        {
            yield return new WaitForSeconds(1f);
            if (Calibrate()) done++;
        }
    }

    private static void RequestFloorOrigin()
    {
        var inputs = new List<UnityEngine.XR.XRInputSubsystem>();
        SubsystemManager.GetSubsystems(inputs);
        foreach (var s in inputs)
            if ((s.GetSupportedTrackingOriginModes() & UnityEngine.XR.TrackingOriginModeFlags.Floor) != 0)
                s.TrySetTrackingOriginMode(UnityEngine.XR.TrackingOriginModeFlags.Floor);
    }

    public static bool Calibrate()
    {
        if (!VrComfort.HeadTracked() || CasinoPlayer.Seated) return false;
        var rig = FindAnyObjectByType<OVRCameraRig>();
        var loco = FindAnyObjectByType<FirstPersonLocomotor>();
        if (rig == null || rig.centerEyeAnchor == null || rig.trackingSpace == null) return false;

        // eye height given by the headset, above the floor of the tracking space
        // (about 0 in "eye level" mode, the real height in "floor level" mode)
        Vector3 local = rig.centerEyeAnchor.localPosition;
        if (local == Vector3.zero) return false;   // no headset pose yet
        float real = rig.trackingSpace.InverseTransformPoint(rig.centerEyeAnchor.position).y;

        if (sceneEye < 0f) sceneEye = MeasureCharacters();
        float offset = Mathf.Clamp(sceneEye - real, -0.8f, 2.2f);
        // lift the tracking space (the Meta locomotor only applies its HeightOffset after a move, so it isn't used)
        autoOffset = offset;
        if (loco != null) loco.HeightOffset = 0f;
        Apply();
        Debug.Log("[PlayerHeight] real eyes " + real.ToString("0.00") + " m, characters' eyes " + sceneEye.ToString("0.00")
                  + " m, offset " + offset.ToString("0.00") + " m");
        return true;
    }

    // median eye height of the humanoid characters (standing ones: seated guests would lower it)
    private static float MeasureCharacters()
    {
        var eyes = new List<float>();
        foreach (var a in FindObjectsByType<Animator>(FindObjectsSortMode.None))
        {
            if (!a.isHuman || a.GetComponentInParent<OVRCameraRig>() != null) continue;
            Transform head = a.GetBoneTransform(HumanBodyBones.Head);
            if (head == null) continue;
            float feet = float.MaxValue;
            foreach (var r in a.GetComponentsInChildren<SkinnedMeshRenderer>())
                feet = Mathf.Min(feet, r.bounds.min.y);
            Transform foot = a.GetBoneTransform(HumanBodyBones.LeftFoot);
            if (feet == float.MaxValue) feet = foot != null ? foot.position.y - 0.08f : a.transform.position.y;
            float eye = head.position.y + 0.09f - feet;   // eyes are ~9 cm above the head bone
            if (eye > 1.2f && eye < 2.3f) eyes.Add(eye);  // ignore seated characters and odd models
        }
        if (eyes.Count == 0) return DefaultEye;
        eyes.Sort();
        return Mathf.Clamp(eyes[eyes.Count / 2], MinEye, MaxEye);
    }
}
