#if UNITY_EDITOR
using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

// TEST ONLY - editor only, never included in builds (.apk).
// When no VR headset is active, replaces the VR camera with a desktop camera:
//   W A S D (Z Q S D on AZERTY)  move        Shift   move faster
//   Hold right mouse button      look around
//   Left click on a button       press it (same as a VR poke)
//   Hold left click on an object grab it (chip, card, glass), release to drop
//   E (holding a glass)          bring it to your mouth to drink
//   F1                           show / hide help
// Turn it off: set Enabled to false below, or delete the DesktopTest folder.
public class DesktopTestController : MonoBehaviour
{
    private static readonly bool Enabled = true;

    private const float WalkSpeed = 2.5f;
    private const float RunSpeed = 6f;
    private const float LookSensitivity = 0.15f;
    private const float ClickRadius = 0.25f;   // how close to the cursor ray a button must be (m)
    private const float GrabReach = 4f;        // how far away an object can be grabbed (m)

    private Camera cam;
    private float yaw, pitch;
    private bool showHelp = false;   // F1 to show the help
    private string lastAction = "";
    private float lastActionTime = -10f;
    private readonly List<Behaviour> disabled = new List<Behaviour>();
    private int skipLook;
    private bool seated;   // sitting at a game table (CasinoPlayer.Sit): no walking
    // Object being grabbed (left mouse held down). Public so games can tell it is in the player's hand (roulette chips).
    public static Rigidbody Held { get; private set; }
    private Rigidbody held { get => Held; set => Held = value; }
    private Vector3 lastHeldPos;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        if (!Enabled || HeadsetRunning()) return;   // headset active -> do nothing
        var go = new GameObject("[DesktopTestController]");
        DontDestroyOnLoad(go);
        go.AddComponent<DesktopTestController>();
    }

    // A headset is really in use: the XR head is tracked. (XRSettings.isDeviceActive is not reliable here:
    // it can be false for a moment at start-up with a headset, and true on a PC with Link but no headset.)
    public static bool HeadsetRunning()
    {
        var head = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(XRNode.Head);
        return head.isValid && head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool tracked) && tracked;
    }

    // The headset became active after start-up: give the scene back to the VR rig and remove the desktop mode.
    private void StandDown()
    {
        foreach (var b in disabled) if (b != null) b.enabled = true;
        disabled.Clear();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        Debug.Log("[DesktopTest] Headset detected: desktop test mode turned off.");
        Destroy(gameObject);
    }

    private void Awake()
    {
        cam = gameObject.AddComponent<Camera>();
        cam.stereoTargetEye = StereoTargetEyeMask.None;   // never drawn in a headset, only on the PC screen
        cam.nearClipPlane = 0.05f;
        cam.fieldOfView = 75f;   // wider, closer to a VR headset
        cam.depth = 100;
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;   // bar drunk effect, neons
        gameObject.tag = "MainCamera";   // the bar uses Camera.main as the head to detect drinking
        gameObject.AddComponent<AudioListener>();
        SceneManager.sceneLoaded += OnSceneLoaded;
        CasinoPlayer.Moved += OnPlayerMoved;
        TakeOverScene();
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        CasinoPlayer.Moved -= OnPlayerMoved;
    }

    // Sit down (pose = eyes, wider view, no walking) or stand up (pose = feet).
    // Walls and furniture stop the player: a body-sized capsule (above step height) is swept along the move;
    // if it hits something, the move slides along the obstacle instead of going through it.
    private const float BodyRadius = 0.25f;
    private Vector3 BlockedByWalls(Vector3 delta)
    {
        Vector3 free = SweepMove(delta);
        if (free != Vector3.zero) return free;
        Vector3 alongX = SweepMove(new Vector3(delta.x, 0f, 0f));   // slide along the wall
        if (alongX != Vector3.zero) return alongX;
        return SweepMove(new Vector3(0f, 0f, delta.z));
    }

    private Vector3 SweepMove(Vector3 delta)
    {
        float dist = delta.magnitude;
        if (dist < 1e-5f) return Vector3.zero;
        Vector3 feet = transform.position - Vector3.up * 1.6f;
        Vector3 low = feet + Vector3.up * 0.45f, high = feet + Vector3.up * 1.5f;
        var hits = Physics.CapsuleCastAll(low, high, BodyRadius, delta / dist, dist + 0.05f, ~0, QueryTriggerInteraction.Ignore);
        foreach (var h in hits)
        {
            if (h.distance <= 0f && h.point == Vector3.zero) continue;   // started inside it: let the player walk out
            if (h.rigidbody != null && !h.rigidbody.isKinematic) continue; // small loose objects (chips, glasses)
            if (held != null && h.rigidbody == held) continue;
            if (h.collider.transform.root.name.StartsWith("OVR")) continue;   // the (unused) VR rig's own colliders
            return Vector3.zero;
        }
        return delta;
    }

    private void OnPlayerMoved(Transform pose, bool sit)
    {
        seated = sit;
        cam.fieldOfView = sit ? 72f : 60f;
        transform.position = sit ? pose.position : pose.position + Vector3.up * 1.6f;
        Vector3 e = pose.eulerAngles;
        yaw = e.y;
        pitch = sit ? (e.x > 180f ? e.x - 360f : e.x) : 10f;
        transform.rotation = Quaternion.Euler(pitch, yaw, 0);
    }

    // Wait a few frames after a scene change so scripts (ATM spawn / return) can move the player first.
    private int takeOverIn;
    private void OnSceneLoaded(Scene s, LoadSceneMode m) { if (m == LoadSceneMode.Single) takeOverIn = 5; }

    // Start where the VR camera is, and switch off the scene's own cameras / listeners.
    private void TakeOverScene()
    {
        disabled.Clear();
        held = null;
        Camera start = null;   // the scene's VR camera (not Camera.main: that is this camera now)
        foreach (var c in Camera.allCameras)
        {
            if (c == cam) continue;
            if (start == null || (c.CompareTag("MainCamera") && !start.CompareTag("MainCamera"))) start = c;
            c.enabled = false;
            disabled.Add(c);
        }
        foreach (var l in FindObjectsByType<AudioListener>())
        {
            if (l.gameObject == gameObject) continue;
            l.enabled = false;
            disabled.Add(l);
        }

        seated = false;
        cam.fieldOfView = 60f;
        Vector3 pos = start != null ? start.transform.position : new Vector3(0, 1.7f, 0);
        if (pos.y < 0.5f) pos.y += 1.6f;   // VR rig without a headset often sits at floor level
        transform.position = pos;
        yaw = start != null ? start.transform.eulerAngles.y : 0f;
        var spawn = FindAnyObjectByType<AtmRoomSpawn>();   // ATM room: look down a bit to see the keypad
        pitch = spawn != null ? spawn.DesktopPitch : 0f;
        transform.rotation = Quaternion.Euler(pitch, yaw, 0);
    }

    private void Update()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (HeadsetRunning()) { StandDown(); return; }
        if (takeOverIn > 0 && --takeOverIn == 0) TakeOverScene();
        if (kb == null || mouse == null) return;

        // "Video game" mouse: a click in the Game window captures the mouse and moving it looks around.
        // Esc = the mouse is released (holding right click still lets you look).
        bool locked = Cursor.lockState == CursorLockMode.Locked;
        if (kb.escapeKey.wasPressedThisFrame && locked) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; locked = false; }
        else if (!locked && mouse.leftButton.wasPressedThisFrame)
        {
            Click(mouse.position.ReadValue());   // a button under the cursor works from this click on
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            skipLook = 3;   // the cursor jumps to the center: ignore this movement (otherwise the view turns to the floor)
            return;   // this click only captures the mouse
        }

        // Keep the VR cameras off (some rigs re-enable them).
        foreach (var b in disabled) if (b != null && b.enabled) b.enabled = false;

        if (kb.f1Key.wasPressedThisFrame) showHelp = !showHelp;

        // Test shortcuts: F5 = in front of the blackjack table, F6 = in front of the roulette table.
        if (!seated && kb.f5Key.wasPressedThisFrame) TeleportTo(new Vector3(-4f, 1.6f, 7f));
        if (!seated && kb.f6Key.wasPressedThisFrame) TeleportTo(new Vector3(3.6f, 1.6f, 7f));

        // Look: mouse captured, or right click held.
        if (locked || mouse.rightButton.isPressed)
        {
            Vector2 d = mouse.delta.ReadValue();
            if (skipLook > 0) { skipLook--; d = Vector2.zero; }
            if (d.sqrMagnitude > 250f * 250f) d = Vector2.zero;   // cursor jump, not a real movement
            yaw += d.x * LookSensitivity;
            pitch = Mathf.Clamp(pitch - d.y * LookSensitivity, -85f, 85f);
            transform.rotation = Quaternion.Euler(pitch, yaw, 0);
        }

        // Move: keys by physical position (WASD on QWERTY = ZQSD on AZERTY), stays at the same height.
        Vector3 input = Vector3.zero;
        if (kb.wKey.isPressed || kb.upArrowKey.isPressed) input.z += 1;
        if (kb.sKey.isPressed || kb.downArrowKey.isPressed) input.z -= 1;
        if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) input.x += 1;
        if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) input.x -= 1;
        if (input != Vector3.zero && !seated)
        {
            float speed = kb.leftShiftKey.isPressed ? RunSpeed : WalkSpeed;
            Vector3 move = Quaternion.Euler(0, yaw, 0) * input.normalized;
            transform.position += BlockedByWalls(move * speed * Time.deltaTime);
        }

        if (mouse.leftButton.wasPressedThisFrame)
        {
            // mouse captured: aim with the crosshair at the center of the screen
            Vector2 p = locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : mouse.position.ReadValue();
            if (!TryGrab(cam.ScreenPointToRay(p))) Click(p);
        }
        if (mouse.leftButton.wasReleasedThisFrame) Drop();
        if (held != null) Carry(kb.eKey.isPressed);
    }

    private void TeleportTo(Vector3 p)
    {
        transform.position = p;
        yaw = 0f; pitch = 20f;
        transform.rotation = Quaternion.Euler(pitch, yaw, 0);
    }

    // Left click on a grabbable object (chip, card, glass): pick it up until the button is released.
    private bool TryGrab(Ray ray)
    {
        if (!Physics.Raycast(ray, out RaycastHit hit, GrabReach, ~0, QueryTriggerInteraction.Ignore)) return false;
        var rb = hit.rigidbody;
        if (rb == null) return false;
        if (rb.GetComponentInChildren<Grabbable>() == null && rb.GetComponentInParent<Grabbable>() == null) return false;
        held = rb;
        held.isKinematic = true;
        lastHeldPos = held.position;
        Report("Grabbed " + rb.name + (showHelp ? "   (hold E to drink a glass)" : ""));
        return true;
    }

    // Held object floats in front of the camera, or just above the surface under the crosshair/cursor (to put a chip
    // on a roulette box, a glass on the counter...); with E it goes to the mouth and tilts (the bar drinks it).
    private void Carry(bool drinking)
    {
        Vector3 flatForward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
        Vector3 target = drinking
            ? transform.position + flatForward * 0.12f - Vector3.up * 0.1f
            : transform.position + transform.forward * 0.5f - Vector3.up * 0.1f;
        if (!drinking && SurfaceUnderAim(out Vector3 surface)) target = surface + Vector3.up * 0.03f;
        Quaternion rot = Quaternion.Euler(drinking ? -65f : 0f, yaw, 0f);
        lastHeldPos = held.position;
        held.MovePosition(Vector3.Lerp(held.position, target, Time.deltaTime * (drinking ? 4f : 12f)));
        held.MoveRotation(Quaternion.Slerp(held.rotation, rot, Time.deltaTime * (drinking ? 3f : 10f)));
    }

    // First solid surface under the crosshair (mouse captured) or the cursor, within reach, ignoring the held object.
    private bool SurfaceUnderAim(out Vector3 point)
    {
        point = default;
        var mouse = Mouse.current;
        Vector2 aim = Cursor.lockState == CursorLockMode.Locked || mouse == null
            ? new Vector2(Screen.width / 2f, Screen.height / 2f) : mouse.position.ReadValue();
        var hits = Physics.RaycastAll(cam.ScreenPointToRay(aim), GrabReach, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var h in hits)
        {
            if (h.rigidbody != null && h.rigidbody == held) continue;
            if (h.collider.transform.IsChildOf(held.transform)) continue;
            point = h.point;
            return true;
        }
        return false;
    }

    // Release: the object falls (and keeps a bit of the throw speed).
    private void Drop()
    {
        if (held == null) return;
        held.isKinematic = false;
        held.linearVelocity = (held.position - lastHeldPos) / Mathf.Max(Time.deltaTime, 0.001f) * 0.5f;
        held = null;
    }

    // Left click: find the poke button nearest to the cursor ray and fire it like a VR poke.
    private void Click(Vector2 screenPos)
    {
        Ray ray = cam.ScreenPointToRay(screenPos);

        // Ray-clickable area (e.g. a roulette box) right under the cursor: like a VR ray click.
        if (Physics.Raycast(ray, out RaycastHit direct, 100f, ~0, QueryTriggerInteraction.Collide))
        {
            var rw = direct.collider.GetComponent<InteractableUnityEventWrapper>();
            if (rw != null && rw.GetComponent<RayInteractable>() != null && rw.transform.parent != null && rw.name.StartsWith("Spot_"))
            {
                rw.WhenSelect.Invoke();
                rw.WhenUnselect.Invoke();
                Report("Pressed " + rw.name);
                return;
            }
        }
        float maxDist = Physics.Raycast(ray, out RaycastHit hit, 100f) ? hit.distance + 0.5f : 100f;

        Component best = null;
        float bestScore = float.MaxValue;

        // Poke buttons from the Meta Interaction SDK (what a finger poke triggers).
        foreach (var w in FindObjectsByType<InteractableUnityEventWrapper>())
        {
            if (w.GetComponentInParent<PokeInteractable>() == null && w.GetComponentInChildren<PokeInteractable>() == null) continue;
            Score(w, ray, maxDist, ref best, ref bestScore);
        }
        // CasinoButtons without a wrapper.
        foreach (var b in FindObjectsByType<CasinoButton>())
        {
            if (b.GetComponentInParent<InteractableUnityEventWrapper>() != null || b.GetComponentInChildren<InteractableUnityEventWrapper>() != null) continue;
            Score(b, ray, maxDist, ref best, ref bestScore);
        }

        if (best is InteractableUnityEventWrapper wrapper)
        {
            wrapper.WhenSelect.Invoke();
            wrapper.WhenUnselect.Invoke();
            Report("Pressed " + wrapper.name);
        }
        else if (best is CasinoButton button)
        {
            button.Press();
            Report("Pressed " + button.name);
        }
        else if (!ClickGame(ray, maxDist))
        {
            Report("No button under the cursor");
        }
    }

    // Click on a game table (not on one of its buttons): open its tutorial.
    private bool ClickGame(Ray ray, float maxDist)
    {
        foreach (var bj in FindObjectsByType<BlackjackGame>(FindObjectsSortMode.None))
        {
            if (!bj.IsAimedBy(ray, maxDist)) continue;
            if (bj.InRound) { Report("Blackjack: finish the current hand first"); return true; }
            bj.OpenTutorial();
            Report("Opened the Blackjack tutorial");
            return true;
        }
        return false;
    }

    private static void Score(Component c, Ray ray, float maxDist, ref Component best, ref float bestScore)
    {
        Vector3 p = c.transform.position;
        float along = Vector3.Dot(p - ray.origin, ray.direction);
        if (along < 0 || along > maxDist) return;
        float off = Vector3.Cross(ray.direction, p - ray.origin).magnitude;
        if (off > ClickRadius) return;
        float score = off + along * 0.01f;   // prefer closest to the ray, then nearest
        if (score < bestScore) { bestScore = score; best = c; }
    }

    private void Report(string msg)
    {
        lastAction = msg;
        lastActionTime = Time.time;
        Debug.Log("[DesktopTest] " + msg);
    }

    private void OnGUI()
    {
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            float cx = Screen.width / 2f, cy = Screen.height / 2f;
            GUI.color = held != null ? Color.green : Color.white;
            GUI.DrawTexture(new Rect(cx - 1, cy - 8, 2, 16), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(cx - 8, cy - 1, 16, 2), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
        if (showHelp)
        {
            GUI.Box(new Rect(10, 10, 360, 124), GUIContent.none);
            GUI.Label(new Rect(18, 14, 350, 122),
                "DESKTOP TEST MODE (no headset)\n" +
                (seated ? "Seated: you can only look around\n" : "WASD / ZQSD: move   Shift: faster\n") +
                "Click in the game: mouse look   Esc: free the mouse\n" +
                "Left click a button: press it   F1: hide\n" +
                "Hold left click on an object: grab it\n" +
                "E (holding a glass): drink   Bar: B beer, C cocktail");
        }
        if (showHelp && Time.time - lastActionTime < 2f)
            GUI.Label(new Rect(10, Screen.height - 30, 400, 24), lastAction);
    }
}
#endif
