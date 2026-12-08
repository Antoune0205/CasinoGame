using System;
using System.Collections.Generic;
using Oculus.Interaction.Locomotion;
using UnityEngine;
using UnityEngine.XR;

// Assoit / releve le joueur a une table de jeu, en VR comme en mode test desktop.
// VR : le rig (OVRCameraRig) est deplace pour que la tete arrive sur le siege (position ET hauteur des yeux),
// et la teleportation est coupee tant qu'on est assis. En se relevant, le sol du rig revient au sol reel.
// Desktop : DesktopTestController ecoute l'evenement Moved.
public static class CasinoPlayer
{
    public static bool Seated { get; private set; }

    // (pose cible, assis ?) : pour assis, la pose est celle des yeux ; debout, celle des pieds.
    public static event Action<Transform, bool> Moved;

    // Vrai quand on joue avec le casque (un affichage XR tourne).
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

    // Tete du joueur : l'oeil central du casque en VR, sinon la camera qui affiche l'ecran.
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

    // Tourne doucement un panneau vers le joueur, en restant bien droit (rotation horizontale seulement) :
    // il ne bascule pas a chaque petit mouvement de tete en VR.
    public static void FaceHead(Transform panel, float smooth = 6f)
    {
        var head = Head();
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
    }

    // VR : le deplacement passe par le FirstPersonLocomotor de Meta (Interactions Rig). Il replace le joueur
    // sur sa propre capsule physique a chaque image : deplacer le rig "a la main" le faisait se cogner a la
    // table / aux tabourets et tout tremblait. Assis : la tete est posee sur les yeux du siege et la physique
    // est coupee (pas de chute, pas de glissade). Debout : les pieds au sol et la physique revient.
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
                loco.ExitHotspotDistance = 100f;   // on peut se pencher sur la table sans "tomber" du siege
                loco.DisableMovement();
                // le locomotor place l'arriere de la tete (~10 cm derriere les yeux) : on compense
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

        // sans locomotor (ou mode test sans casque) : on tourne puis deplace le rig pour que la tete arrive sur la cible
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
