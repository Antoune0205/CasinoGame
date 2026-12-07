using System;
using Oculus.Interaction.Locomotion;
using UnityEngine;

// Assoit / releve le joueur a une table de jeu, en VR comme en mode test desktop.
// VR : le rig (OVRCameraRig) est deplace pour que la tete arrive au-dessus du siege, et la teleportation
// est coupee tant qu'on est assis. Desktop : DesktopTestController ecoute l'evenement Moved.
public static class CasinoPlayer
{
    public static bool Seated { get; private set; }

    // (pose cible, assis ?) : pour assis, la pose est celle des yeux ; debout, celle des pieds.
    public static event Action<Transform, bool> Moved;

    public static void Sit(Transform eyes)
    {
        Seated = true;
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

    // Tourne puis deplace le rig pour que la tete (et non le centre du rig) arrive sur la cible.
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
    private static void ResetOnPlay() { Seated = false; Moved = null; }
}
