using System;
using Oculus.Interaction.Locomotion;
using UnityEngine;

// Sits / stands the player at a game table, in VR as in desktop test mode.
// VR: the rig (OVRCameraRig) is moved so that the head ends up above the seat, and teleportation
// is turned off while seated. Desktop: DesktopTestController listens to the Moved event.
public static class CasinoPlayer
{
    public static bool Seated { get; private set; }
    // where the eyes should be while seated (used by PlayerHeight to put the hands at table height)
    public static Transform SeatPose { get; private set; }

    // (target pose, seated?): when seated, the pose is the eyes' pose; when standing, the feet's.
    public static event Action<Transform, bool> Moved;

    public static void Sit(Transform eyes)
    {
        Seated = true;
        SeatPose = eyes;
        SetTeleport(false);
        MoveRig(eyes);
        Moved?.Invoke(eyes, true);
    }

    public static void Stand(Transform feet)
    {
        Seated = false;
        SetTeleport(true);
        MoveRig(feet);
        Moved?.Invoke(feet, false);
    }

    // Turns then moves the rig so that the head (not the rig's center) lands on the target.
    private static void MoveRig(Transform target)
    {
        var rig = UnityEngine.Object.FindAnyObjectByType<OVRCameraRig>();
        if (rig == null || target == null) return;
        Transform head = rig.centerEyeAnchor != null ? rig.centerEyeAnchor : rig.transform;
        Vector3 headFwd = head.forward; headFwd.y = 0f;
        float headYaw = headFwd.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(headFwd).eulerAngles.y : rig.transform.eulerAngles.y;
        rig.transform.RotateAround(head.position, Vector3.up, Mathf.DeltaAngle(headYaw, target.eulerAngles.y));
        Vector3 hp = head.position;
        rig.transform.position += new Vector3(target.position.x - hp.x, 0f, target.position.z - hp.z);
    }

    private static void SetTeleport(bool on)
    {
        foreach (var t in UnityEngine.Object.FindObjectsByType<TeleportInteractable>(FindObjectsInactive.Exclude))
            t.enabled = on;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() { Seated = false; SeatPose = null; Moved = null; }
}
