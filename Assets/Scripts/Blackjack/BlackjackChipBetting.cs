using System.Collections.Generic;
using Oculus.Interaction;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

// Blackjack with real chips: once seated, 4 stacks of grabbable chips (5, 10, 25, 100) appear in front of the player.
// Grab a chip (grip button, or hold left click in desktop mode) and drop it on the glowing yellow circle: it is added
// to the bet. Dropped anywhere else, it goes back to its stack. Then DEAL (button or menu).
// Added at runtime next to every BlackjackTableGame: nothing to set up.
public class BlackjackChipBetting : MonoBehaviour
{
    private static readonly int[] Values = { 5, 10, 25, 100 };
    private const int PerStack = 4;
    private const float DropRadius = 0.13f;

    private BlackjackTableGame game;
    private GameObject chipPrefab;
    private readonly List<Chip> chips = new List<Chip>();
    private GameObject zone;
    private bool spawned;

    private class Chip
    {
        public GameObject go;
        public Rigidbody rb;
        public Grabbable grab;
        public int value;
        public Vector3 home;
        public bool held;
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
        chipPrefab = rou != null ? rou.chipPrefab : null;   // the casino's grabbable chip
        if (chipPrefab == null) chipPrefab = Resources.Load<GameObject>("Chip_VIP");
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

        if (zone != null) zone.SetActive(game.AcceptsChips);
        foreach (var c in chips)
        {
            if (c.go == null) continue;
            bool h = IsHeld(c);
            if (h && !c.held) c.held = true;
            else if (!h && c.held) { c.held = false; Released(c); }
            else if (!h && c.go.transform.position.y < game.betCircle.position.y - 0.4f) Home(c);   // fell off the table
        }
    }

    private bool IsHeld(Chip c)
    {
        if (c.grab != null && c.grab.SelectingPointsCount > 0) return true;
#if UNITY_EDITOR
        if (DesktopTestController.Held != null && DesktopTestController.Held == c.rb) return true;
#endif
        return false;
    }

    private void Released(Chip c)
    {
        Vector3 p = c.go.transform.position, circle = game.betCircle.position;
        Vector3 flat = p - circle; float h = flat.y; flat.y = 0f;
        if (flat.magnitude < DropRadius && h > -0.05f && h < 0.35f && game.DropChip(c.value))
        {
            // the chip joins the bet stack (drawn by the game): a new one comes back to the player's stack
            Home(c);
            return;
        }
        Home(c);
    }

    private void Home(Chip c)
    {
        if (c.rb != null) { c.rb.linearVelocity = Vector3.zero; c.rb.angularVelocity = Vector3.zero; c.rb.position = c.home; }
        c.go.transform.SetPositionAndRotation(c.home, Quaternion.identity);
    }

    private void Spawn()
    {
        spawned = true;
        Transform pc = game.playerChips;
        Vector3 toPlayer = game.seatEyes.position - game.betCircle.position; toPlayer.y = 0f; toPlayer.Normalize();
        Vector3 side = Vector3.Cross(Vector3.up, toPlayer);
        for (int v = 0; v < Values.Length; v++)
        {
            Vector3 basePos = pc.position + side * ((v - 1.5f) * 0.07f) + Vector3.up * 0.004f;
            for (int k = 0; k < PerStack; k++)
            {
                Vector3 pos = basePos + Vector3.up * (k * 0.006f);
                var go = chipPrefab != null ? Instantiate(chipPrefab, pos, Quaternion.identity) : GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.name = "BJ_Chip_" + Values[v];
                go.transform.position = pos;
                if (chipPrefab == null) go.transform.localScale = new Vector3(0.039f, 0.0017f, 0.039f);
                var mat = game.chipMaterials != null && game.chipMaterials.Length > v ? game.chipMaterials[v] : null;
                if (mat != null) foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) r.sharedMaterial = mat;
                var rb = go.GetComponent<Rigidbody>();
                if (rb == null) rb = go.AddComponent<Rigidbody>();
                rb.mass = 0.01f;
                rb.position = pos;
                chips.Add(new Chip { go = go, rb = rb, grab = go.GetComponentInChildren<Grabbable>(), value = Values[v], home = pos });
            }
            Label(Values[v].ToString(), basePos + Vector3.up * 0.06f, toPlayer, 0.35f);
        }

        // glowing yellow drop zone + text
        zone = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        zone.name = "BJ_Bet_Zone";
        Destroy(zone.GetComponent<Collider>());
        zone.transform.SetParent(transform, true);
        zone.transform.position = game.betCircle.position + Vector3.up * 0.001f;
        zone.transform.localScale = Vector3.Scale(new Vector3(DropRadius * 2f, 0.0005f, DropRadius * 2f), Inv(transform.lossyScale));
        if (game.highlightMaterial != null) zone.GetComponent<MeshRenderer>().sharedMaterial = game.highlightMaterial;
        var lbl = Label("DROP YOUR CHIPS HERE", game.betCircle.position + toPlayer * (DropRadius + 0.04f) + Vector3.up * 0.003f, toPlayer, 0.3f, flat: true);
        lbl.transform.SetParent(zone.transform, true);
    }

    private static Vector3 Inv(Vector3 s) => new Vector3(1f / Mathf.Max(s.x, 1e-4f), 1f / Mathf.Max(s.y, 1e-4f), 1f / Mathf.Max(s.z, 1e-4f));

    private readonly List<GameObject> labels = new List<GameObject>();

    private TextMeshPro Label(string txt, Vector3 pos, Vector3 toPlayer, float size, bool flat = false)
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
