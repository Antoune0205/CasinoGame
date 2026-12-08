using System;
using System.Collections.Generic;
using Oculus.Interaction.Locomotion;
using UnityEngine;
using UnityEngine.XR;

// Sits / stands the player at a game table, in VR as in desktop test mode.
// VR: the rig (OVRCameraRig) is moved so that the head lands on the seat (position AND eye height),
// and teleportation is turned off while seated. When standing up, the rig floor goes back to the real floor.
// Desktop: DesktopTestController listens to the Moved event.
public static class CasinoPlayer
{
    public static bool Seated { get; private set; }

    // (target pose, seated?): when seated, the pose is the eyes' pose; when standing, the feet's.
    public static event Action<Transform, bool> Moved;

    // True when playing with the headset (an XR display is running).
    public static bool InVR
    {
        get
        {
            if (Time.frameCount != vrFrame)
            {
                vrFrame = Time.frameCount;
                vrCache = false;
                SubsystemManager.GetSubsystems(displays);
                foreach (var d in displays) if (d.running) { vrCache = true; break; }
            }
            return vrCache;
        }
    }
    private static readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();
    private static int vrFrame = -1;
    private static bool vrCache;

    // Player's head: the headset's center eye in VR, otherwise the camera rendering the screen.
    public static Transform Head()
    {
        if (InVR)
        {
            var rig = UnityEngine.Object.FindAnyObjectByType<OVRCameraRig>();
            if (rig != null && rig.centerEyeAnchor != null) return rig.centerEyeAnchor;
        }
        Camera best = null;
        foreach (var c in Camera.allCameras)
            if (c.targetTexture == null && (best == null || c.depth > best.depth)) best = c;
        return best != null ? best.transform : null;
    }

    // Turns a panel towards the player, staying upright (horizontal rotation only).
    // VR: if a fixed point is given (the seat's eyes), the panel faces it and stays still: a panel that
    // turns while you walk around looks like it is floating / moving in the headset.
    public static void FaceHead(Transform panel, Transform vrAnchor = null, float smooth = 6f)
    {
        var head = InVR && vrAnchor != null ? vrAnchor : Head();
        if (panel == null || head == null) return;
        Vector3 d = panel.position - head.position;
        d.y = 0f;
        if (d.sqrMagnitude < 1e-4f) return;
        Quaternion target = Quaternion.LookRotation(d);
        panel.rotation = Quaternion.Slerp(panel.rotation, target, 1f - Mathf.Exp(-smooth * Time.deltaTime));
    }

    public static void Sit(Transform eyes)
    {
        Seated = true;
        SetTeleport(false);
        MoveRig(eyes, true);
        Moved?.Invoke(eyes, true);
    }

    public static void Stand(Transform feet)
    {
        Seated = false;
        SetTeleport(true);
        MoveRig(feet, false);
        Moved?.Invoke(feet, false);
        PlayerHeight.Calibrate();
    }

    // VR: moves go through Meta's FirstPersonLocomotor (Interactions Rig). It puts the player back on its own
    // physics capsule every frame: moving the rig "by hand" made it bump into the table / stools and everything
    // shook. Seated: the head is placed on the seat's eyes and physics is off (no falling, no sliding).
    // Standing: feet on the floor and physics comes back.
    private static void MoveRig(Transform target, bool seated)
    {
        if (target == null) return;
        var loco = InVR ? UnityEngine.Object.FindAnyObjectByType<FirstPersonLocomotor>() : null;
        if (loco != null)
        {
            Vector3 fwd = target.forward; fwd.y = 0f;
            Quaternion yaw = fwd.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(fwd) : Quaternion.identity;
            if (seated)
            {
                if (savedHotspot < 0f) savedHotspot = loco.ExitHotspotDistance;
                loco.ExitHotspotDistance = 100f;   // lean over the table without "falling" off the seat
                loco.DisableMovement();
                // the locomotor places the back of the head (~10 cm behind the eyes): compensate
                Vector3 head = target.position - yaw * Vector3.forward * 0.0965f;
                loco.HandleLocomotionEvent(new LocomotionEvent(0, new Pose(head, yaw),
                    LocomotionEvent.TranslationType.AbsoluteEyeLevel, LocomotionEvent.RotationType.Absolute));
            }
            else
            {
                if (savedHotspot >= 0f) { loco.ExitHotspotDistance = savedHotspot; savedHotspot = -1f; }
                loco.EnableMovement();
                loco.HandleLocomotionEvent(new LocomotionEvent(0, new Pose(target.position, yaw),
                    LocomotionEvent.TranslationType.Absolute, LocomotionEvent.RotationType.Absolute));
            }
            return;
        }

        // no locomotor (or desktop test mode): turn then move the rig so that the head lands on the target
        var rig = UnityEngine.Object.FindAnyObjectByType<OVRCameraRig>();
        if (rig == null) return;
        Transform h = rig.centerEyeAnchor != null ? rig.centerEyeAnchor : rig.transform;
        Vector3 headFwd = h.forward; headFwd.y = 0f;
        float headYaw = headFwd.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(headFwd).eulerAngles.y : rig.transform.eulerAngles.y;
        rig.transform.RotateAround(h.position, Vector3.up, Mathf.DeltaAngle(headYaw, target.eulerAngles.y));
        Vector3 hp = h.position;
        rig.transform.position += new Vector3(target.position.x - hp.x, 0f, target.position.z - hp.z);

        if (!InVR) return;
        Vector3 p = rig.transform.position;
        p.y = seated ? p.y + (target.position.y - h.position.y) : target.position.y;
        rig.transform.position = p;
    }

    private static float savedHotspot = -1f;

    private static void SetTeleport(bool on)
    {
        foreach (var t in UnityEngine.Object.FindObjectsByType<TeleportInteractable>(FindObjectsInactive.Exclude))
            t.enabled = on;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() { Seated = false; Moved = null; vrFrame = -1; savedHotspot = -1f; }
}
