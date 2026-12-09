using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using B = CasinoBlackjackScene;
using D = CasinoDecor;

// Menu "Casino/17": turns the decorative poker table of MainScene (Zone_Poker) into a playable Casino Hold'em table,
// with the same ideas as the blackjack table: a dealer who deals with his hands, grabbable chips, poke buttons whose
// role changes, a guided tutorial (yellow frame), PLAY to sit down and LEAVE to stand up.
// The existing table (felt, border, chairs) is kept. Only the loose decorative cards and chips are disabled, and the
// NPC sitting at the dealer's place moves to a free chair. Can be run again: the dealer table is rebuilt.
public static class CasinoPokerScene
{
    private const string MainPath = "Assets/Scenes/MainScene.unity";
    private const string RootName = "Poker_Dealer_Table";
    private const string Pack = "Assets/ithappy/Casino_Free/";
    private const string DealerPrefab = Pack + "Prefabs/Ready_Characters/31_Cashier.prefab";
    private const string CardsMat = Pack + "Materials/Cards.mat";
    private const string Chime = Pack + "Sound/Callum Donaldson - Casino Tones - Win Bonus Chimes.wav";
    private const string ChipPrefabPath = "Assets/Casino/Prefabs/Chip.prefab";
    private const string WhiteChipPath = "Assets/Casino/Materials/White_Chip.mat";

    // Center of the oval poker table (Zone_Poker) and the dealer's seat (far side, against the north wall).
    private static readonly Vector3 Center = new Vector3(-4f, 0f, 11.2f);
    private static readonly Vector3 DealerSeat = new Vector3(-4f, 0f, 12.2f);
    private static readonly Vector3 FreeSeat = new Vector3(-5.34f, 0f, 11.7f);

    [MenuItem("Casino/17 - Install the poker table with a dealer", false, 17)]
    public static void Install()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.OpenScene(MainPath, OpenSceneMode.Single);
        var all = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToList();

        var felt = all.FirstOrDefault(t => t.name == "Tapis_Poker" || t.name == "Poker_Felt");
        if (felt == null) { EditorUtility.DisplayDialog("Casino", "Poker table not found (Tapis_Poker / Poker_Felt).", "OK"); return; }

        foreach (var old in all.Where(t => t != null && t.name == RootName).ToList()) Object.DestroyImmediate(old.gameObject);
        all = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToList();

        FixTable(felt);

        // top of the felt (Unity cylinder: 2 units high)
        float H = felt.position.y + felt.lossyScale.y + 0.001f;
        Vector3 c = new Vector3(felt.position.x, 0f, felt.position.z);

        CleanDecor(all, felt.parent, c);
        var game = Build(c, H);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = game.transform.parent.gameObject;
        Debug.Log("[Casino] Poker table with a dealer installed (felt at " + H.ToString("0.000") + " m).");
        EditorUtility.DisplayDialog("Casino",
            "It's ready!\n\nThe poker table now has a dealer (Casino Hold'em).\n" +
            "Press Play, go to the poker table and press PLAY: you sit down and the tutorial starts.", "OK");
    }

    // Loose decorative cards and chips off, the chair at the dealer's place off, the NPC sitting there moves.
    private static void CleanDecor(List<Transform> all, Transform zone, Vector3 c)
    {
        var hidden = new List<string>();
        if (zone != null)
            foreach (Transform t in zone)
            {
                bool loose = t.name.StartsWith("Card_") || t.name.StartsWith("Jeton_Poker") || t.name.StartsWith("Poker_Chip");
                bool dealerChair = t.name.Contains("Chair") && Flat(t.position - DealerSeat) < 0.3f;
                if (!loose && !dealerChair) continue;
                Undo.RecordObject(t.gameObject, "Hide");
                t.gameObject.SetActive(false);
                hidden.Add(t.name);
            }

        // the free chair the NPC moves to
        Transform free = zone != null ? zone.Cast<Transform>().FirstOrDefault(t => t.name.Contains("Chair") && Flat(t.position - FreeSeat) < 0.3f) : null;
        foreach (var npc in all.Where(t => t.name.StartsWith("Joueur_Poker") || t.name.StartsWith("Poker_Player")))
        {
            if (Flat(npc.position - DealerSeat) > 0.4f) continue;
            Undo.RecordObject(npc, "Move NPC");
            Vector3 to = free != null ? new Vector3(free.position.x, npc.position.y, free.position.z) : new Vector3(FreeSeat.x, npc.position.y, FreeSeat.z);
            float yaw = free != null ? free.eulerAngles.y : Mathf.Atan2(c.x - FreeSeat.x, c.z - FreeSeat.z) * Mathf.Rad2Deg;
            npc.SetPositionAndRotation(to, Quaternion.Euler(0f, yaw, 0f));
            var walker = npc.GetComponent<NpcAnimator>();
            if (walker != null && walker.waypoints != null && walker.waypoints.Length > 0) walker.waypoints = new[] { to };
            hidden.Add(npc.name + " (moved to a free chair)");
        }
        Debug.Log("[Casino] Poker decor: " + (hidden.Count > 0 ? string.Join(", ", hidden) : "nothing to change"));
    }

    private static float Flat(Vector3 d) { d.y = 0f; return d.magnitude; }

    // The old table is made of flattened Unity cylinders:
    //  - their capsule collider becomes a big invisible sphere (radius ~1.15 m) that swallows clicks, rays and chips;
    //    it is replaced by a collider with the real shape of the cylinder;
    //  - the felt and the border have their top at the same height: they flicker (z-fighting). The felt goes up 3 mm.
    private const float FeltLift = 0.003f;

    private static void FixTable(Transform felt)
    {
        var parts = new List<Transform> { felt };
        if (felt.parent != null)
            foreach (Transform t in felt.parent)
                if (t.name == "Bordure_Poker" || t.name == "Poker_Border" || t.name == "Pied_Poker" || t.name == "Poker_Leg") parts.Add(t);

        foreach (var t in parts)
        {
            var capsule = t.GetComponent<CapsuleCollider>();
            if (capsule == null) continue;
            var mesh = t.GetComponent<MeshFilter>() != null ? t.GetComponent<MeshFilter>().sharedMesh : null;
            Undo.DestroyObjectImmediate(capsule);
            if (mesh != null && t.GetComponent<MeshCollider>() == null) Undo.AddComponent<MeshCollider>(t.gameObject).sharedMesh = mesh;
        }

        var border = parts.FirstOrDefault(t => t.name == "Bordure_Poker" || t.name == "Poker_Border");
        if (border != null)
        {
            float borderTop = border.position.y + border.lossyScale.y;
            float feltTop = felt.position.y + felt.lossyScale.y;
            if (feltTop < borderTop + FeltLift * 0.5f)
            {
                Undo.RecordObject(felt, "Lift felt");
                felt.position += Vector3.up * (borderTop + FeltLift - feltTop);
            }
        }
        Debug.Log("[Casino] Poker table: colliders fixed (" + string.Join(", ", parts.Select(p => p.name)) + "), felt above the border.");
    }

    // Everything is placed in world space; the player sits on the -Z side and looks towards +Z (the dealer).
    private static PokerTableGame Build(Vector3 c, float H)
    {
        var root = new GameObject(RootName).transform;
        root.position = Vector3.zero;

        var black = D.Mat("Glossy_Black", new Color(0.03f, 0.03f, 0.03f), 0.2f, 0.85f);
        var gold = D.Mat("Glossy_Gold", new Color(0.85f, 0.65f, 0.25f), 1f, 0.7f);
        var white = D.Mat("White", Color.white, 0f, 0.3f);
        var red = D.Mat("Red_Leather", new Color(0.5f, 0.05f, 0.05f), 0f, 0.5f);
        Vector3 P(float x, float y, float z) => c + new Vector3(x, y, z);

        // -- dealer, behind the table facing the player
        var dealerGo = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(DealerPrefab));
        dealerGo.name = "Dealer";
        dealerGo.transform.SetParent(root, false);
        dealerGo.transform.SetPositionAndRotation(P(0f, 0f, 1.0f), Quaternion.Euler(0f, 180f, 0f));
        var anim = dealerGo.GetComponentInChildren<Animator>();
        BlackjackDealer dealer = null;
        if (anim != null)
        {
            dealer = anim.gameObject.AddComponent<BlackjackDealer>();
            anim.runtimeAnimatorController = B.DealerController();
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            dealer.rightRest = B.Marker(root, "Hand_Right_Rest", P(-0.2f, H + 0.035f, 0.5f), Quaternion.identity);
            dealer.leftRest = B.Marker(root, "Hand_Left_Rest", P(0.22f, H + 0.035f, 0.5f), Quaternion.identity);
        }

        // -- shoe (on the player's right), discard tray (on the left), chip tray in front of the dealer
        Vector3 handoff = P(0.08f, H + 0.006f, 0.5f);
        Vector3 shoePos = P(0.45f, H, 0.42f);
        Vector3 shoeDir = handoff - shoePos; shoeDir.y = 0f; shoeDir.Normalize();
        var shoe = new GameObject("Shoe").transform;
        shoe.SetParent(root, false);
        shoe.SetPositionAndRotation(shoePos, Quaternion.LookRotation(shoeDir));
        B.Child(shoe, PrimitiveType.Cube, "Body", new Vector3(0f, 0.04f, 0f), new Vector3(0.11f, 0.08f, 0.2f), black);
        B.Child(shoe, PrimitiveType.Cube, "Cards", new Vector3(0f, 0.065f, -0.01f), new Vector3(0.066f, 0.04f, 0.17f), white);
        B.Child(shoe, PrimitiveType.Cube, "Face_Red", new Vector3(0f, 0.03f, 0.1f), new Vector3(0.1f, 0.05f, 0.01f), red);

        var tray = new GameObject("Discard").transform;
        tray.SetParent(root, false);
        tray.position = P(-0.45f, H, 0.42f);
        B.Child(tray, PrimitiveType.Cube, "Tray", new Vector3(0f, 0.03f, 0f), new Vector3(0.1f, 0.06f, 0.13f), black);
        D.Box(root, "Chip_Tray", P(0f, H + 0.012f, 0.6f), new Vector3(0.4f, 0.024f, 0.1f), black);

        // -- ANTE and CALL circles in front of the player, felt texts
        B.MeshObj(root, "Ante_Circle", Ring("Poker_Ante_Circle", 0.055f, 0.062f), gold, false).transform.position = P(-0.07f, H + 0.0006f, -0.28f);
        B.MeshObj(root, "Call_Circle", Ring("Poker_Call_Circle", 0.055f, 0.062f), gold, false).transform.position = P(0.07f, H + 0.0006f, -0.28f);
        B.FeltText(root, "ANTE", P(-0.07f, H + 0.001f, -0.355f), 0.14f);
        B.FeltText(root, "CALL", P(0.07f, H + 0.001f, -0.355f), 0.14f);
        B.FeltText(root, "CASINO HOLD'EM", P(0f, H + 0.001f, 0.27f), 0.3f);
        B.FeltText(root, "Dealer qualifies with a pair of 4s or better", P(0f, H + 0.001f, 0.23f), 0.15f);

        // -- the player's stool and information panel
        Vector3 eyes = P(0f, H + 0.47f, -0.92f);
        D.Stool(D.Group(root, "Stools"), P(0f, 0f, -1.05f), black, red, 0.62f);
        var panel = new GameObject("Info_Panel").transform;
        panel.SetParent(root, false);
        Vector3 panelPos = P(-0.42f, H + 0.13f, -0.42f);
        panel.SetPositionAndRotation(panelPos, Quaternion.LookRotation(panelPos - eyes));
        B.Child(panel, PrimitiveType.Cube, "Background", new Vector3(0f, 0f, 0.008f), new Vector3(0.38f, 0.23f, 0.01f), black);
        B.Child(panel, PrimitiveType.Cube, "Trim", new Vector3(0f, 0f, 0.014f), new Vector3(0.392f, 0.242f, 0.004f), gold);
        var pole = D.Prim(root, PrimitiveType.Cylinder, "Panel_Leg", new Vector3(panelPos.x, H + 0.03f, panelPos.z + 0.02f), new Vector3(0.015f, 0.03f, 0.015f), gold);
        Object.DestroyImmediate(pole.GetComponent<Collider>());
        var info = B.MakeScreen(panel, "Text", Vector3.zero, new Vector2(0.35f, 0.21f), 0.3f);
        info.text = "POKER";

        // -- the game
        var gameGo = new GameObject("Poker_Dealer_Game");
        gameGo.transform.SetParent(root, false);
        var game = gameGo.AddComponent<PokerTableGame>();
        var g = gameGo.transform;
        game.dealer = dealer;
        game.cardMaterial = AssetDatabase.LoadAssetAtPath<Material>(CardsMat);
        game.shoeExit = B.Marker(g, "Shoe_Exit", shoePos + shoeDir * 0.12f + Vector3.up * 0.006f, Quaternion.LookRotation(shoeDir));
        game.handoff = B.Marker(g, "Passage_Hand", handoff, Quaternion.identity);
        game.playerSpot = B.Marker(g, "Player_Cards", P(-0.035f, H + 0.0012f, -0.12f), Quaternion.identity);
        game.boardSpot = B.Marker(g, "Board_Cards", P(-0.14f, H + 0.0012f, 0.12f), Quaternion.identity);
        game.dealerSpot = B.Marker(g, "Dealer_Cards", P(-0.035f, H + 0.0012f, 0.38f), Quaternion.identity);
        game.discard = B.Marker(g, "Top_Discard", P(-0.45f, H + 0.065f, 0.42f), Quaternion.identity);
        game.anteCircle = B.Marker(g, "Ante", P(-0.07f, H + 0.001f, -0.28f), Quaternion.identity);
        game.callCircle = B.Marker(g, "Call", P(0.07f, H + 0.001f, -0.28f), Quaternion.identity);
        game.playerChips = B.Marker(g, "Player_Chips", P(0.25f, H + 0.001f, -0.45f), Quaternion.identity);
        game.chipTray = B.Marker(g, "Dealer_Chips", P(0.1f, H + 0.026f, 0.6f), Quaternion.identity);
        game.chipMaterials = new[]
        {
            AssetDatabase.LoadAssetAtPath<Material>("Assets/Casino/Materials/Red_Chip.mat"),
            AssetDatabase.LoadAssetAtPath<Material>("Assets/Casino/Materials/Blue_Chip.mat"),
            AssetDatabase.LoadAssetAtPath<Material>("Assets/Casino/Materials/Green_Chip.mat"),
            AssetDatabase.LoadAssetAtPath<Material>("Assets/Casino/Materials/Black_Chip.mat"),
        };
        game.chipPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ChipPrefabPath);
        game.whiteChipMaterial = AssetDatabase.LoadAssetAtPath<Material>(WhiteChipPath);
        if (game.chipPrefab == null) Debug.LogError("[Casino] Chip prefab not found: " + ChipPrefabPath);
        game.seatEyes = B.Marker(g, "Seated_Eyes", eyes, Quaternion.Euler(20f, 0f, 0f));
        game.standSpot = B.Marker(g, "Stand_Spot", P(0f, 0f, -1.5f), Quaternion.identity);
        game.screen = info;
        game.winClip = AssetDatabase.LoadAssetAtPath<AudioClip>(Chime);
        game.highlightMaterial = D.Emissive("Yellow_Highlight", new Color(1f, 0.8f, 0.1f), 3f);
        game.playerHandText = B.Badge(g, "Player_Badge", P(-0.24f, H + 0.07f, -0.12f), black);
        game.dealerHandText = B.Badge(g, "Dealer_Badge", P(-0.24f, H + 0.07f, 0.38f), black);

        var sfx = new GameObject("Sounds").AddComponent<AudioSource>();
        sfx.transform.SetParent(root, false);
        sfx.playOnAwake = false;
        sfx.spatialBlend = 0.8f;
        sfx.minDistance = 0.6f;
        sfx.maxDistance = 6f;
        game.sfx = sfx;

        // -- 6 poke buttons whose role changes (PLAY, DEAL, CALL, FOLD ...), centered by the game
        var row = new GameObject("Buttons").transform;
        row.SetParent(root, false);
        row.position = P(0f, H + 0.03f, -0.56f);
        UnityEngine.Events.UnityAction[] calls = { game.Slot0, game.Slot1, game.Slot2, game.Slot3, game.Slot4, game.Slot5 };
        game.slots = new GameObject[calls.Length];
        for (int i = 0; i < calls.Length; i++)
            game.slots[i] = B.SlotButton(row, "Button_" + i, row.TransformPoint(new Vector3((i - 2.5f) * game.slotSpacing, 0f, 0f)), calls[i], game.slotSpacing * 0.85f);

        return game;
    }

    // flat gold ring (circle drawn on the felt)
    private static Mesh Ring(string name, float r1, float r2)
    {
        var v = new List<Vector3>(); var tri = new List<int>();
        const int s = 48;
        for (int k = 0; k <= s; k++)
        {
            float a = (float)k / s * Mathf.PI * 2f;
            v.Add(new Vector3(Mathf.Cos(a) * r1, 0f, Mathf.Sin(a) * r1));
            v.Add(new Vector3(Mathf.Cos(a) * r2, 0f, Mathf.Sin(a) * r2));
            if (k > 0)
            {
                int i0 = (k - 1) * 2, o0 = i0 + 1, i1 = k * 2, o1 = i1 + 1;
                tri.AddRange(new[] { i0, o1, o0, i0, i1, o1 });
            }
        }
        var m = new Mesh { name = name };
        m.SetVertices(v); m.SetTriangles(tri, 0); m.RecalculateNormals();
        return B.SaveMesh(m);
    }
}
