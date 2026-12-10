using System.Collections.Generic;
using Oculus.Interaction;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

// Blackjack with YOUR chips (the ones bought at the ATM): once seated, your chips (1, 5, 10, 25, 100) are stacked
// in front of you, one stack per value, as many as you own (max 10 shown per stack).
// Grab a chip (grip button, or hold left click in desktop mode) and drop it on the glowing yellow circle, the only
// betting zone of the player, as in a real casino: it is added to your bet. Dropped anywhere else, it goes back.
// Then DEAL. After the round, the stacks show what you own again. Added at runtime: nothing to set up.
public class BlackjackChipBetting : MonoBehaviour
{
    private const int MaxShown = 10;
    private const float DropRadius = 0.13f;

    private BlackjackTableGame game;
    private GameObject chipPrefab;
    private Material whiteMat;
    private readonly List<Chip> chips = new List<Chip>();
    private readonly int[] committed = new int[CasinoBank.ChipTypes];   // chips of each type already in the bet
    private GameObject zone;
    private readonly List<GameObject> labels = new List<GameObject>();
    private bool spawned;
    private Vector3 toPlayer, side;

    private class Chip
    {
        public GameObject go;
        public Rigidbody rb;
        public Grabbable grab;
        public int type;
        public Vector3 home;
        public bool held;
        public bool aimIn;   // VR: the controller ray points into the bet circle while the chip is held
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnLoaded;
        SceneManager.sceneLoaded += OnLoaded;
        Attach();
    }

    private static void OnLoaded(Scene s, LoadSceneMode m) => Attach();

    private static void Attach()
    {
        foreach (var g in FindObjectsByType<BlackjackTableGame>(FindObjectsSortMode.None))
            if (g.GetComponent<BlackjackChipBetting>() == null) g.gameObject.AddComponent<BlackjackChipBetting>();
    }

    private void Awake()
    {
        game = GetComponent<BlackjackTableGame>();
        var rou = FindAnyObjectByType<RouletteTableGame>();
        chipPrefab = rou != null ? rou.chipPrefab : null;      // the casino's grabbable chip
        whiteMat = rou != null ? rou.whiteChipMaterial : null;
    }

    private bool SeatedHere => CasinoPlayer.Seated && CasinoPlayer.SeatPose != null && game.seatEyes != null
                               && CasinoPlayer.SeatPose == game.seatEyes;

    private void Update()
    {
        if (game == null || game.betCircle == null || game.playerChips == null) return;
        bool want = SeatedHere;
        if (want && !spawned) Spawn();
        else if (!want && spawned) Despawn();
        if (!spawned) return;

        if (game.CurrentBet == 0) System.Array.Clear(committed, 0, committed.Length);   // new round: all your chips are back
        if (zone != null) zone.SetActive(game.AcceptsChips);

        bool anyHeld = false;
        foreach (var c in chips)
        {
            if (c.go == null) continue;
            bool h = IsHeld(c);
            anyHeld |= h;
            if (h) c.aimIn = AimInCircle(c);
            if (h && !c.held) c.held = true;
            else if (!h && c.held) { c.held = false; Released(c); }
            else if (!h && c.go.transform.position.y < game.betCircle.position.y - 0.4f) Home(c);   // fell off the table
        }
        if (!anyHeld) SyncStacks();
    }

    private bool IsHeld(Chip c)
    {
        if (c.grab != null && c.grab.SelectingPointsCount > 0) return true;
        if (SimpleGrab.IsHeld(c.rb)) return true;
#if UNITY_EDITOR
        if (DesktopTestController.Held != null && DesktopTestController.Held == c.rb) return true;
#endif
        return false;
    }

    private bool AimInCircle(Chip c)
    {
        if (!SimpleGrab.TryGetAim(c.rb, out Ray ray)) return false;
        var plane = new Plane(Vector3.up, game.betCircle.position);
        if (!plane.Raycast(ray, out float d) || d > 3f) return false;
        Vector3 p = ray.GetPoint(d) - game.betCircle.position; p.y = 0f;
        return p.magnitude < DropRadius;
    }

    private void Released(Chip c)
    {
        Vector3 p = c.go.transform.position, circle = game.betCircle.position;
        Vector3 flat = p - circle; float h = flat.y; flat.y = 0f;
        bool aimed = c.aimIn; c.aimIn = false;
        if ((flat.magnitude < DropRadius && h > -0.05f && h < 0.35f || aimed) && game.DropChip(CasinoBank.ChipValues[c.type]))
        {
            committed[c.type]++;          // the game draws the bet stack on the circle; this chip leaves your stack
            chips.Remove(c);
            Destroy(c.go);
            return;
        }
        Home(c);
    }

    private void Home(Chip c)
    {
        if (c.rb != null) { c.rb.isKinematic = true; c.rb.position = c.home; c.rb.rotation = Quaternion.identity; }
        c.go.transform.SetPositionAndRotation(c.home, Quaternion.identity);
    }

    // one stack per chip type, as many chips as you own (minus those already bet)
    private void SyncStacks()
    {
        for (int t = 0; t < CasinoBank.ChipTypes; t++)
        {
            int want = Mathf.Clamp(CasinoBank.ChipCount(t) - committed[t], 0, MaxShown);
            int have = chips.FindAll(x => x.type == t && x.go != null).Count;
            while (have > want) { var c = chips.FindLast(x => x.type == t); chips.Remove(c); if (c.go) Destroy(c.go); have--; }
            while (have < want) { SpawnChip(t, have); have++; }
        }
        chips.RemoveAll(x => x.go == null);
    }

    // your stacks: a column on the felt, right of the bet circle (1 nearest to you ... 100 farthest)
    private Vector3 StackBase(int t) => new Vector3(0f, game.betCircle.position.y + 0.004f, 0f)
        + Flat(game.betCircle.position - side * 0.22f + toPlayer * (0.12f - t * 0.07f));   // a column on your right of the circle (the buttons are in front of it)
    private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    private void SpawnChip(int t, int index)
    {
        Vector3 pos = StackBase(t) + Vector3.up * (index * 0.006f);
        var go = chipPrefab != null ? Instantiate(chipPrefab, pos, Quaternion.identity) : GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "BJ_Chip_" + CasinoBank.ChipValues[t];
        if (chipPrefab == null) go.transform.localScale = new Vector3(0.039f, 0.0017f, 0.039f);
        var mat = t == 0 ? whiteMat : (game.chipMaterials != null && game.chipMaterials.Length > t - 1 ? game.chipMaterials[t - 1] : null);
        if (mat != null) foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) r.sharedMaterial = mat;
        var rb = go.GetComponent<Rigidbody>();
        if (rb == null) rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.01f;
        rb.isKinematic = true;          // lies still in its stack (no physics: nothing gets thrown around)
        rb.useGravity = false;
        rb.position = pos;
        chips.Add(new Chip { go = go, rb = rb, grab = go.GetComponentInChildren<Grabbable>(), type = t, home = pos });
    }

    private void Spawn()
    {
        spawned = true;
        toPlayer = game.seatEyes.position - game.betCircle.position; toPlayer.y = 0f; toPlayer.Normalize();
        side = Vector3.Cross(Vector3.up, toPlayer);
        System.Array.Clear(committed, 0, committed.Length);
        for (int t = 0; t < CasinoBank.ChipTypes; t++)
            Label(CasinoBank.ChipValues[t].ToString(), StackBase(t) - side * 0.055f + Vector3.up * 0.002f, 0.22f, true);   // on the felt, right of each stack
        SyncStacks();

        // the player's only betting zone: a glowing yellow circle + text
        zone = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        zone.name = "BJ_Bet_Zone";
        Destroy(zone.GetComponent<Collider>());
        zone.transform.position = game.betCircle.position + Vector3.up * 0.0015f;
        zone.transform.localScale = new Vector3(DropRadius * 2f, 0.0005f, DropRadius * 2f);
        if (game.highlightMaterial != null) zone.GetComponent<MeshRenderer>().sharedMaterial = game.highlightMaterial;
        var lbl = Label("DROP CHIPS\nHERE", game.betCircle.position + side * (DropRadius + 0.09f) + Vector3.up * 0.004f, 0.25f, true);   // on the felt, left of the circle
        lbl.transform.SetParent(zone.transform, true);
    }

    private TextMeshPro Label(string txt, Vector3 pos, float size, bool flat)
    {
        var t = new GameObject("BJ_Label_" + txt).AddComponent<TextMeshPro>();
        t.text = txt;
        t.fontSize = size;
        t.fontStyle = FontStyles.Bold;
        t.alignment = TextAlignmentOptions.Center;
        t.color = new Color(1f, 0.85f, 0.1f);
        t.outlineWidth = 0.25f;
        t.outlineColor = new Color32(0, 0, 0, 255);
        t.rectTransform.sizeDelta = new Vector2(0.5f, 0.1f);
        t.transform.position = pos;
        // flat on the felt, readable from the seat; otherwise standing, facing the player
        t.transform.rotation = flat ? Quaternion.LookRotation(Vector3.down, -toPlayer) : Quaternion.LookRotation(-toPlayer);
        labels.Add(t.gameObject);
        return t;
    }

    private void Despawn()
    {
        spawned = false;
        foreach (var c in chips) if (c.go != null) Destroy(c.go);
        chips.Clear();
        foreach (var l in labels) if (l != null) Destroy(l);
        labels.Clear();
        if (zone != null) Destroy(zone);
    }
}
