using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using D = CasinoDecor;

// Menu "Casino/Seat the cashier": the cashier (seated "computer work" animation) faces the
// monitor, sits higher up on a tall stool, and no longer turns her body while idle.
public static class CasinoCashierSeat
{
    private const string StoolName = "Cashier_Stool";
    private const float DistanceFromMonitor = 1.0f;    // metres between the screen and the cashier
    private const string StandName = "Monitor_Stand";   // old stand, removed
    private const float KeyboardLift = 0.02f;          // keyboard bottom above the desk surface
    private const float MonitorLift = 0.03f;           // monitor bottom above the desk surface
    private const string LegsName = "Desk_Legs";
    private const float LegThickness = 0.06f;
    private const float LegInset = 0.06f;              // legs this far in from the tabletop corners
    private const float DeskMarginSides = 0.25f;       // desk beyond the outermost item, left and right
    private const float DeskMargin = 0.08f;            // desk beyond the items, front and back
    private const float KeyboardFromMonitor = 0.30f;   // keyboard distance in front of the screen, towards the cashier
    private const float StoolHeight = 0.62f;           // height of the stool leg (seat top = this + 0.08)
    private const float NormalSeatHeight = 0.45f;      // seat height the sitting animation is made for

    [MenuItem("Casino/Seat the cashier")]
    public static void Run()
    {
        var cashier = GameObject.Find("31_Cashier");
        var monitor = GameObject.Find("Monitor_02");
        if (cashier == null || monitor == null)
        {
            Debug.LogWarning("[Casino] 31_Cashier or Monitor_02 not found in the scene.");
            return;
        }

        // the monitor's forward axis points at the person using it (see CasinoPeople.ArrangeCashDesk)
        Vector3 screenDir = Vector3.ProjectOnPlane(monitor.transform.forward, Vector3.up).normalized;
        RaiseMonitor(monitor, screenDir);
        Vector3 seat = monitor.transform.position + screenDir * DistanceFromMonitor;
        seat.y = 0f;
        float yaw = Quaternion.LookRotation(-screenDir).eulerAngles.y;

        Undo.RecordObject(cashier.transform, "Seat the cashier");
        cashier.transform.SetPositionAndRotation(seat, Quaternion.Euler(0f, yaw, 0f));
        var npc = cashier.GetComponent<NpcAnimator>();
        if (npc != null) { Undo.RecordObject(npc, "Seat the cashier"); npc.seated = true; EditorUtility.SetDirty(npc); }

        // tall stool under her; she is lifted so she sits on its seat
        foreach (var name in new[] { StoolName, "Cashier_Chair" })
        {
            var old = GameObject.Find(name);
            if (old != null) Undo.DestroyObjectImmediate(old);
        }
        var stool = new GameObject(StoolName).transform;
        Undo.RegisterCreatedObjectUndo(stool.gameObject, "Cashier stool");
        stool.SetParent(cashier.transform.parent, false);
        stool.position = seat;
        var black = D.Mat("Glossy_Black", new Color(0.03f, 0.03f, 0.03f), 0.2f, 0.85f);
        var leather = D.Mat("Red_Leather", new Color(0.45f, 0.05f, 0.05f), 0f, 0.5f);
        var gold = D.Mat("Gold", new Color(0.95f, 0.72f, 0.25f), 1f, 0.8f);
        D.Prim(stool, PrimitiveType.Cylinder, "Base", seat + new Vector3(0f, 0.01f, 0f), new Vector3(0.38f, 0.01f, 0.38f), black);
        D.Prim(stool, PrimitiveType.Cylinder, "Leg", seat + new Vector3(0f, StoolHeight / 2f, 0f), new Vector3(0.06f, StoolHeight / 2f, 0.06f), black);
        D.Prim(stool, PrimitiveType.Cylinder, "Foot_Ring", seat + new Vector3(0f, StoolHeight * 0.4f, 0f), new Vector3(0.32f, 0.008f, 0.32f), gold);
        D.Prim(stool, PrimitiveType.Cylinder, "Seat", seat + new Vector3(0f, StoolHeight + 0.04f, 0f), new Vector3(0.42f, 0.04f, 0.42f), leather);
        var ringCol = stool.Find("Foot_Ring").GetComponent<Collider>();
        if (ringCol != null) Object.DestroyImmediate(ringCol);

        float lift = Mathf.Max(0f, StoolHeight + 0.08f - NormalSeatHeight);
        cashier.transform.position = seat + Vector3.up * lift;

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[Casino] Cashier seated facing the monitor. Press Ctrl+S.");
    }

    // Monitor standing on the desk; keyboard slightly above the desk surface (the same result if run again)
    private static void RaiseMonitor(GameObject monitor, Vector3 screenDir)
    {
        var oldStand = GameObject.Find(StandName);
        if (oldStand != null) Undo.DestroyObjectImmediate(oldStand);
        LevelDesk();
        var keyboard = GameObject.Find("Cashier_Keyboard") ?? GameObject.Find("Clavier_Caisse") ?? GameObject.Find("Cashier_Keypad");
        if (keyboard != null)
        {
            Undo.RecordObject(keyboard, "Keyboard");
            keyboard.name = "Cashier_Keyboard";
            // keep its sideways offset, set its distance in front of the screen
            Vector3 m = monitor.transform.position, k = keyboard.transform.position;
            Vector3 flat = new Vector3(k.x - m.x, 0f, k.z - m.z);
            Vector3 sideways = flat - screenDir * Vector3.Dot(flat, screenDir);
            Vector3 target = m + sideways + screenDir * KeyboardFromMonitor;
            Undo.RecordObject(keyboard.transform, "Keyboard");
            keyboard.transform.position = new Vector3(target.x, k.y, target.z);
        }

        var register = GameObject.Find("Cash_Machine_01");
        var mouse = GameObject.Find("Cashier_Mouse") ?? GameObject.Find("Souris_Caisse");
        if (mouse != null) { Undo.RecordObject(mouse, "Mouse"); mouse.name = "Cashier_Mouse"; }
        WidenDesk(monitor, keyboard, register, mouse);
        BuildDeskLegs();

        PutOnDesk(monitor, MonitorLift);
        if (keyboard != null) PutOnDesk(keyboard, KeyboardLift);
        if (register != null) PutOnDesk(register, 0f);
        if (mouse != null) PutOnDesk(mouse, 0f);
    }

    // The desk (Meta sample tabletop) was tilted: keep only its turn around the vertical axis.
    // Its fake shadow plane is hidden, real legs replace it.
    private static void LevelDesk()
    {
        var desk = GameObject.Find("Desk");
        if (desk == null) return;
        Undo.RecordObject(desk.transform, "Level the desk");
        desk.transform.rotation = Quaternion.Euler(0f, desk.transform.eulerAngles.y, 0f);
        var shadow = desk.transform.Find("DeskShadow");
        if (shadow != null && shadow.gameObject.activeSelf)
        {
            Undo.RecordObject(shadow.gameObject, "Hide the desk shadow");
            shadow.gameObject.SetActive(false);
        }
    }

    // Four legs from the floor to the underside of the tabletop (rebuilt each run)
    private static void BuildDeskLegs()
    {
        var desk = GameObject.Find("Desk");
        if (desk == null) return;
        var old = GameObject.Find(LegsName);
        if (old != null) Undo.DestroyObjectImmediate(old);

        Bounds b = WorldBounds(desk);
        float under = b.min.y;
        if (under < 0.2f) return;
        var legs = new GameObject(LegsName).transform;
        Undo.RegisterCreatedObjectUndo(legs.gameObject, "Desk legs");
        legs.SetParent(desk.transform.parent, false);
        var wood = D.Mat("Dark_Wood", new Color(0.22f, 0.11f, 0.05f), 0f, 0.55f);
        float ix = Mathf.Min(LegInset, b.extents.x * 0.4f), iz = Mathf.Min(LegInset, b.extents.z * 0.4f);
        int n = 0;
        foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
            {
                var pos = new Vector3(b.center.x + sx * (b.extents.x - ix), under / 2f, b.center.z + sz * (b.extents.z - iz));
                D.Box(legs, "Leg_" + (++n), pos, new Vector3(LegThickness, under, LegThickness), wood);
            }
        // side rails between the legs, just under the top
        foreach (float sx in new[] { -1f, 1f })
            D.Box(legs, "Rail_Side_" + (sx < 0 ? "Left" : "Right"),
                new Vector3(b.center.x + sx * (b.extents.x - ix), under - 0.05f, b.center.z),
                new Vector3(LegThickness * 0.8f, 0.06f, 2f * (b.extents.z - iz)), wood, false);
        foreach (float sz in new[] { -1f, 1f })
            D.Box(legs, "Rail_" + (sz < 0 ? "Front" : "Back"),
                new Vector3(b.center.x, under - 0.05f, b.center.z + sz * (b.extents.z - iz)),
                new Vector3(2f * (b.extents.x - ix), 0.06f, LegThickness * 0.8f), wood, false);
    }

    // Stretches the desk sideways (and in depth if needed) so it covers every item on it
    private static void WidenDesk(params GameObject[] items)
    {
        var desk = GameObject.Find("Desk");
        if (desk == null) return;
        Bounds d = WorldBounds(desk);
        float minX = d.min.x, maxX = d.max.x, minZ = d.min.z, maxZ = d.max.z;
        foreach (var it in items)
        {
            if (it == null) continue;
            Bounds b = WorldBounds(it);
            minX = Mathf.Min(minX, b.min.x - DeskMarginSides); maxX = Mathf.Max(maxX, b.max.x + DeskMarginSides);
            minZ = Mathf.Min(minZ, b.min.z - DeskMargin); maxZ = Mathf.Max(maxZ, b.max.z + DeskMargin);
        }
        float fx = (maxX - minX) / Mathf.Max(0.01f, d.size.x);
        float fz = (maxZ - minZ) / Mathf.Max(0.01f, d.size.z);
        if (fx <= 1.001f && fz <= 1.001f) return;

        // which local axis of the desk lies along world x
        Transform t = desk.transform;
        bool rightIsX = Mathf.Abs(t.right.x) >= Mathf.Abs(t.forward.x);
        Vector3 s = t.localScale;
        if (rightIsX) { s.x *= fx; s.z *= fz; } else { s.z *= fx; s.x *= fz; }
        Undo.RecordObject(t, "Widen the desk");
        t.localScale = s;

        Bounds n = WorldBounds(desk);
        t.position += new Vector3((minX + maxX) / 2f - n.center.x, 0f, (minZ + maxZ) / 2f - n.center.z);
    }

    private static void PutOnDesk(GameObject go, float above)
    {
        Bounds b = WorldBounds(go);
        float top = DeskTopUnder(go, b);
        Undo.RecordObject(go.transform, "Put on the desk");
        go.transform.position += Vector3.up * (top + above - b.min.y);
    }

    // height of the desk surface under the monitor (raycast, the monitor itself ignored)
    private static float DeskTopUnder(GameObject monitor, Bounds mb)
    {
        Physics.SyncTransforms();
        var hits = Physics.RaycastAll(new Vector3(mb.center.x, mb.max.y + 1f, mb.center.z), Vector3.down, 3f);
        float best = float.NegativeInfinity;
        foreach (var h in hits)
        {
            if (h.transform.IsChildOf(monitor.transform) || h.point.y >= mb.max.y) continue;
            if (h.point.y > best) best = h.point.y;
        }
        if (best > 0.3f) return best;
        var desk = GameObject.Find("Desk");
        return desk != null ? WorldBounds(desk).max.y : mb.min.y;
    }

    private static Bounds WorldBounds(GameObject go)
    {
        var rends = go.GetComponentsInChildren<Renderer>();
        if (rends.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = rends[0].bounds;
        foreach (var r in rends) b.Encapsulate(r.bounds);
        return b;
    }
}
