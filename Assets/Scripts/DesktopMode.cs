// =====================================================================================
//  DesktopMode.cs  -  Play the casino WITHOUT a headset (keyboard + mouse), for testing in Play mode.
//
//  Nothing to install: the script starts by itself in Play mode. If it detects no headset
//  after 1 second, it replaces the VR camera with a keyboard/mouse player.
//
//  CONTROLS (click in the Game window first):
//    ZQSD or WASD : move                 Shift : run
//    Mouse        : look                 Esc   : release the mouse
//    Left click   : press a button (PLAY, SPIN, DEAL, BEER...) /
//                   hold to grab an object (chip, card, glass), release to put it down
//    E (while holding a glass): bring it to the mouth to drink
//    F1           : show / hide the help
// =====================================================================================

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.Rendering.Universal;
using Oculus.Interaction;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class DesktopMode : MonoBehaviour
{
    public static bool Disabled = false;   // set to true to turn off desktop mode

    private CharacterController body;
    private Transform cam;
    private float pitch;
    private float verticalSpeed;
    private Rigidbody held;
    private bool heldWasKinematic;
    private Vector3 lastHeldPos;
    private bool showHelp = false;   // F1 to show the help
    private string lastAction = "";
    private float lastActionTime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        return; // in the headset (APK): never desktop mode
#else
        if (Disabled) return;
        // another desktop mode (DesktopTestController) is in the project: let it take over
        foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
            if (asm.GetType("DesktopTestController") != null) return;
        var go = new GameObject("DesktopMode");
        go.AddComponent<DesktopMode>().StartCoroutine(go.GetComponent<DesktopMode>().CheckForHeadset());
#endif
    }

    private IEnumerator CheckForHeadset()
    {
        yield return new WaitForSeconds(1f);
        if (HeadsetActive()) { Destroy(gameObject); yield break; }
        Setup();
    }

    private static bool HeadsetActive()
    {
        var displays = new List<XRDisplaySubsystem>();
        SubsystemManager.GetSubsystems(displays);
        foreach (var d in displays) if (d.running) return true;
        return false;
    }

    private void Setup()
    {
        // starting point = position of the VR rig, then it is disabled
        Vector3 start = Vector3.zero;
        Quaternion rot = Quaternion.identity;
        // le rig VR (Building Block "Camera Rig" ou ancien OVRCameraRig) : trouve par son composant, pas par son nom
        var rigComp = FindAnyObjectByType<OVRCameraRig>();
        var rig = rigComp != null ? rigComp.gameObject : null;
        if (rig != null)
        {
            start = rig.transform.position;
            rot = Quaternion.Euler(0f, rig.transform.eulerAngles.y, 0f);
            var top = rig.transform.root.gameObject;
            top.SetActive(false);
        }

        transform.SetPositionAndRotation(start + Vector3.up * 0.05f, rot);
        body = gameObject.AddComponent<CharacterController>();
        body.height = 1.8f;
        body.radius = 0.25f;
        body.center = new Vector3(0f, 0.9f, 0f);
        body.stepOffset = 0.3f;

        var camGo = new GameObject("Desk_Camera");
        camGo.tag = "MainCamera";
        camGo.transform.SetParent(transform, false);
        camGo.transform.localPosition = new Vector3(0f, 1.65f, 0f);
        var c = camGo.AddComponent<Camera>();
        c.nearClipPlane = 0.03f;
        c.fieldOfView = 70f;
        c.GetUniversalAdditionalCameraData().renderPostProcessing = true; // effects (drunkenness, neons)
        camGo.AddComponent<AudioListener>();
        cam = camGo.transform;

        LockCursor(true);
        Debug.Log("[DesktopMode] No headset detected: keyboard/mouse mode active.");
    }

    private void Update()
    {
        if (cam == null) return;
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb == null || mouse == null) return;

        if (kb.escapeKey.wasPressedThisFrame) LockCursor(false);
        if (mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked) { LockCursor(true); return; }
        if (kb.f1Key.wasPressedThisFrame) showHelp = !showHelp;

        // --- look
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            Vector2 d = mouse.delta.ReadValue() * 0.12f;
            transform.Rotate(0f, d.x, 0f);
            pitch = Mathf.Clamp(pitch - d.y, -80f, 80f);
        }
        // drunkenness: the head sways
        float drunk = BarInteractive.Drunkness, tt = Time.time;
        float roll = Mathf.Sin(tt * 0.7f) * 7f * drunk;
        float swayPitch = Mathf.Sin(tt * 1.1f) * 2.5f * drunk;
        cam.localRotation = Quaternion.Euler(pitch + swayPitch, Mathf.Sin(tt * 0.5f) * 3f * drunk, roll);

        // --- move (ZQSD and WASD)
        Vector3 move = Vector3.zero;
        if (kb.wKey.isPressed || kb.zKey.isPressed) move += Vector3.forward;
        if (kb.sKey.isPressed) move += Vector3.back;
        if (kb.aKey.isPressed || kb.qKey.isPressed) move += Vector3.left;
        if (kb.dKey.isPressed) move += Vector3.right;
        float speed = kb.leftShiftKey.isPressed ? 4.5f : 2.2f;
        if (move != Vector3.zero) move += Vector3.right * Mathf.Sin(Time.time * 0.9f) * 0.8f * BarInteractive.Drunkness; // walking crooked
        move = transform.TransformDirection(move.normalized) * speed;
        verticalSpeed = body.isGrounded ? -1f : verticalSpeed - 9.81f * Time.deltaTime;
        move.y = verticalSpeed;
        body.Move(move * Time.deltaTime);

        // --- interact
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            if (mouse.leftButton.wasPressedThisFrame) Interact();
            if (mouse.leftButton.wasReleasedThisFrame) Drop();
        }
        if (held != null)
        {
            bool drinking = kb.eKey.isPressed;
            // in hand: in front of you. E: the glass rises to the mouth and tilts
            Vector3 target = drinking
                ? cam.position + transform.forward * 0.12f - Vector3.up * 0.1f
                : cam.position + cam.forward * 0.5f - Vector3.up * 0.1f;
            Quaternion rotTarget = Quaternion.Euler(drinking ? -65f : 0f, transform.eulerAngles.y, 0f);
            lastHeldPos = held.position;
            held.MovePosition(Vector3.Lerp(held.position, target, Time.deltaTime * (drinking ? 4f : 12f)));
            held.MoveRotation(Quaternion.Slerp(held.rotation, rotTarget, Time.deltaTime * (drinking ? 3f : 10f)));
        }
#endif
    }

    private void Interact()
    {
        var hits = Physics.RaycastAll(cam.position, cam.forward, 4f, ~0, QueryTriggerInteraction.Collide);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var h in hits)
        {
            if (h.collider is CharacterController) continue;

            // button (PLAY, SPIN, DEAL, BEER...)
            var wrapper = h.collider.GetComponentInParent<InteractableUnityEventWrapper>();
            if (wrapper != null && wrapper.WhenSelect != null && wrapper.WhenSelect.GetPersistentEventCount() > 0)
            {
                wrapper.WhenSelect.Invoke();
                Feedback("Button: " + wrapper.transform.root.name);
                return;
            }

            // object to grab
            var rb = h.rigidbody;
            if (rb != null && (rb.GetComponentInChildren<Grabbable>() != null || rb.mass < 5f))
            {
                held = rb;
                heldWasKinematic = rb.isKinematic;
                rb.isKinematic = true;
                Feedback("Grabbed: " + rb.name);
                return;
            }

            if (!h.collider.isTrigger) return; // a wall or a fixed object blocks the ray
        }
    }

    private void Drop()
    {
        if (held == null) return;
        held.isKinematic = false; // a dropped object falls normally
        held.linearVelocity = (held.position - lastHeldPos) / Mathf.Max(Time.deltaTime, 0.001f) * 0.5f;
        held = null;
    }

    private void Feedback(string s) { lastAction = s; lastActionTime = Time.time; }

    private static void LockCursor(bool on)
    {
        Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !on;
    }

    private void OnGUI()
    {
        if (cam == null) return;
        // crosshair
        float cx = Screen.width / 2f, cy = Screen.height / 2f;
        GUI.color = held != null ? Color.green : Color.white;
        GUI.DrawTexture(new Rect(cx - 1, cy - 8, 2, 16), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(cx - 8, cy - 1, 16, 2), Texture2D.whiteTexture);
        GUI.color = Color.white;

        if (showHelp)
        {
            GUI.Box(new Rect(10, 10, 360, 118),
                "DESKTOP MODE, NO HEADSET (F1: hide)\n" +
                "WASD / ZQSD: move   Shift: run\n" +
                "Mouse: look   Esc: free the mouse\n" +
                "Click: button / hold to grab\n" +
                "E (holding a glass): drink   F2: simulate a finished drink\n" +
                "Chips: " + CasinoBank.Credits + "   Drinks: " + BarInteractive.DrinksFinished);
        }

    }
}
