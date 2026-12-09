using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Oculus.Interaction;
using TMPro;
using D = CasinoDecor;

// Menu "Casino/5": adds an entrance hall to the south and a table games room to the north.
// Central room = slot machines + bar.
public static class CasinoExpansion
{
    private const string P = "Assets/ithappy/Casino_Free/Prefabs/";
    private const string Chime = "Assets/ithappy/Casino_Free/Sound/Callum Donaldson - Casino Tones - Win Bonus Chimes.wav";
    private const string RouletteClip = "Assets/Casino/Audio/Roulette_Spin.wav";

    [MenuItem("Casino/5 - Expand: hall + games room", false, 5)]
    public static void Expand()
    {
        if (GameObject.Find("Casino_Extension") != null)
        {
            EditorUtility.DisplayDialog("Casino", "Already done (object 'Casino_Extension' present). Delete it to start again.", "OK");
            return;
        }
        if (GameObject.Find("Casino_Decor") == null)
        {
            EditorUtility.DisplayDialog("Casino", "Run 'Casino/4 - Decorate the casino' first.", "OK");
            return;
        }

        var ext = new GameObject("Casino_Extension");
        Undo.RegisterCreatedObjectUndo(ext, "Extension casino");
        Transform root = ext.transform;

        // Materials (already created by menu 4, otherwise created again)
        var wall    = D.Mat("Burgundy_Wall",  new Color(0.16f, 0.05f, 0.07f), 0f, 0.2f);
        var ceil    = D.Mat("Ceiling",       new Color(0.06f, 0.05f, 0.05f), 0f, 0.2f);
        var wood    = D.Mat("Dark_Wood",    new Color(0.22f, 0.11f, 0.05f), 0f, 0.55f);
        var gold    = D.Mat("Gold",            new Color(0.95f, 0.72f, 0.25f), 1f, 0.8f);
        var black   = D.Mat("Glossy_Black", new Color(0.03f, 0.03f, 0.03f), 0.2f, 0.85f);
        var leather = D.Mat("Red_Leather",    new Color(0.45f, 0.05f, 0.05f), 0f, 0.5f);
        var felt    = D.Mat("Green_Carpet",    new Color(0.05f, 0.35f, 0.15f), 0f, 0.1f);
        var marble  = D.Mat("Marble",        new Color(0.85f, 0.82f, 0.76f), 0f, 0.9f);
        var wallHall= D.Mat("Black_Wall",      new Color(0.05f, 0.04f, 0.04f), 0.1f, 0.6f);
        var carpetG = D.Mat("Midnight_Blue_Carpet", new Color(0.04f, 0.06f, 0.16f), 0f, 0.1f);
        var red     = D.Mat("Roulette_Red", new Color(0.7f, 0.04f, 0.04f), 0f, 0.4f);
        var green   = D.Mat("Green_Zero",     new Color(0.0f, 0.45f, 0.15f), 0f, 0.4f);
        var white   = D.Mat("White",         new Color(0.95f, 0.95f, 0.95f), 0f, 0.8f);
        var ledGold = D.Emissive("Gold_LED",   new Color(1f, 0.65f, 0.2f), 3f);
        var ledPink = D.Emissive("Pink_LED", new Color(1f, 0.15f, 0.55f), 3f);
        var ledBlue = D.Emissive("Blue_LED", new Color(0.2f, 0.5f, 1f), 3f);
        var lamp    = D.Emissive("Spot_Ceiling", new Color(1f, 0.85f, 0.6f), 4f);

        // =========================================================== 1. OPENING TO THE NORTH
        var northWall = GameObject.Find("North_Wall");
        if (northWall != null)
        {
            Undo.RecordObject(northWall.transform, "Wall");
            northWall.name = "Left_North_Wall";
            northWall.transform.position = new Vector3(-4.625f, 1.75f, 5f);
            northWall.transform.localScale = new Vector3(5.75f, 3.5f, 0.2f);
        }
        var shell = D.Group(root, "Structure");
        D.Box(shell, "Right_North_Wall", new Vector3(4.5f, 1.75f, 5f), new Vector3(6f, 3.5f, 0.2f), wall);
        D.Box(shell, "Games_Room_Lintel", new Vector3(-0.125f, 3.05f, 5f), new Vector3(3.25f, 0.9f, 0.2f), wall);
        var baseboard = GameObject.Find("North_Baseboard");
        if (baseboard != null) Undo.DestroyObjectImmediate(baseboard);
        D.Box(shell, "North_Baseboard_L", new Vector3(-4.625f, 0.05f, 4.88f), new Vector3(5.75f, 0.1f, 0.04f), gold, false);
        D.Box(shell, "North_Baseboard_R", new Vector3(4.5f, 0.05f, 4.88f), new Vector3(6f, 0.1f, 0.04f), gold, false);
        D.Text(shell, "Games_Sign", "TABLE GAMES", new Vector3(-0.125f, 3.05f, 4.88f), 0f, 2.6f, new Color(0.4f, 0.7f, 1f));
        D.Text(shell, "Machines_Sign", "SLOTS & BAR", new Vector3(-0.125f, 3.05f, 5.12f), 180f, 2.0f, new Color(1f, 0.3f, 0.65f));

        // =========================================================== 2. TABLE GAMES ROOM (north)
        var games = D.Group(root, "Table_Games_Room");
        D.Box(games, "Games_Room_Floor", new Vector3(0f, -0.05f, 9f), new Vector3(15f, 0.1f, 8f), carpetG);
        D.Box(games, "Games_Room_Ceiling", new Vector3(0f, 3.6f, 9.05f), new Vector3(15.2f, 0.2f, 8.1f), ceil);
        D.Box(games, "North_Games_Wall",  new Vector3(0f, 1.75f, 13f),  new Vector3(15.2f, 3.5f, 0.2f), wall);
        D.Box(games, "East_Games_Wall",   new Vector3(7.5f, 1.75f, 9f), new Vector3(0.2f, 3.5f, 8f), wall);
        D.Box(games, "West_Games_Wall", new Vector3(-7.5f, 1.75f, 9f), new Vector3(0.2f, 3.5f, 8f), wall);
        D.Box(games, "North_Games_LED",  new Vector3(0f, 3.3f, 12.88f), new Vector3(15f, 0.05f, 0.03f), ledBlue, false);
        D.Box(games, "East_Games_LED",   new Vector3(7.38f, 3.3f, 9f),  new Vector3(0.03f, 0.05f, 8f), ledBlue, false);
        D.Box(games, "West_Games_LED", new Vector3(-7.38f, 3.3f, 9f), new Vector3(0.03f, 0.05f, 8f), ledBlue, false);
        D.Box(games, "North_Games_Baseboard", new Vector3(0f, 0.05f, 12.88f), new Vector3(15f, 0.1f, 0.04f), gold, false);
        D.Box(games, "Aisle_Carpet", new Vector3(0f, 0.005f, 8f), new Vector3(1.4f, 0.01f, 6f), D.Mat("Gold_Carpet", new Color(0.55f, 0.38f, 0.1f), 0.3f, 0.3f), false);
        D.Text(games, "Background_Sign", "CASINO ROYAL", new Vector3(0f, 2.6f, 12.87f), 0f, 4f, new Color(1f, 0.75f, 0.25f));

        // --- Blackjack: the interactive table and its decor are moved
        Vector3 bjOffset = new Vector3(-4f, 0f, 5.8f); // table (0 ; 2,5) -> (-4 ; 8,3)
        var crit = GameObject.Find("Casino_Requirements");
        if (crit != null)
            foreach (string n in new[] { "Table_Blackjack", "Chips", "Deal_Button", "SpawnPoint_Chip" })
            {
                var c = crit.transform.Find(n);
                if (c != null) { Undo.RecordObject(c, "Move"); c.position += bjOffset; }
            }
        var zoneBj = GameObject.Find("Zone_Blackjack");
        if (zoneBj != null) { Undo.RecordObject(zoneBj.transform, "Move"); zoneBj.transform.position += bjOffset; }
        var btnBj = crit != null ? crit.transform.Find("Deal_Button") : null;
        if (btnBj != null) SetLabel(btnBj.gameObject, "CHIP");

        // --- Roulette
        BuildRoulette(games, new Vector3(3.6f, 0f, 8.2f), wood, gold, felt, red, black, green, white, lamp);

        // --- Poker (decor, with grabbable cards and chips)
        var poker = D.Group(games, "Zone_Poker");
        Vector3 pk = new Vector3(-4f, 0f, 11.2f);
        D.Prim(poker, PrimitiveType.Cylinder, "Poker_Leg", pk + new Vector3(0f, 0.36f, 0f), new Vector3(0.35f, 0.36f, 0.35f), black);
        D.Prim(poker, PrimitiveType.Cylinder, "Poker_Border", pk + new Vector3(0f, 0.74f, 0f), new Vector3(2.3f, 0.03f, 1.4f), leather);
        D.Prim(poker, PrimitiveType.Cylinder, "Poker_Felt", pk + new Vector3(0f, 0.76f, 0f), new Vector3(2.0f, 0.01f, 1.15f), felt);
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.PI * 2f / 6f + Mathf.PI / 6f;
            Vector3 seat = pk + new Vector3(Mathf.Cos(a) * 1.55f, 0f, Mathf.Sin(a) * 1.0f);
            if (seat.z < pk.z - 0.5f) continue; // player's side left free
            float rot = Mathf.Atan2(pk.x - seat.x, pk.z - seat.z) * Mathf.Rad2Deg;
            D.Place(P + "Assets/Chair_06.prefab", poker, seat, rot);
        }
        string[] cards = { "Card_39", "Card_44", "Card_48", "Card_53" };
        for (int i = 0; i < cards.Length; i++)
        {
            var c = D.Place(P + "Assets/" + cards[i] + ".prefab", poker, pk + new Vector3(-0.25f + i * 0.14f, 0.775f, 0.1f), 0f);
            if (c != null) D.MakeGrabbableProp(c, 0.01f);
        }
        var chipMats = new[] { D.Mat("Red_Chip", Color.red, 0f, 0.5f), D.Mat("Blue_Chip", Color.blue, 0f, 0.5f), D.Mat("Black_Chip", Color.black, 0f, 0.5f) };
        for (int i = 0; i < 6; i++)
            CasinoSetup.CreateChip("Poker_Chip_" + (i + 1), chipMats[i % 3], poker, pk + new Vector3(-0.3f + i * 0.12f, 0.79f, -0.25f));
        D.Box(poker, "Poker_Panel", new Vector3(-4f, 2.7f, 12.85f), new Vector3(1.6f, 0.45f, 0.04f), black, false);
        D.Text(poker, "Poker_Text", "POKER", new Vector3(-4f, 2.7f, 12.82f), 0f, 3f, new Color(1f, 0.8f, 0.3f));
        D.Spot(poker, "Spot_Poker", pk + new Vector3(0f, 3.45f, 0f), 4.5f, 60f, new Color(1f, 0.85f, 0.65f), false);
        D.Box(poker, "Poker_Lamp", pk + new Vector3(0f, 3.47f, 0f), new Vector3(0.6f, 0.04f, 0.6f), lamp, false);

        // --- Coin VIP
        var vip = D.Group(games, "Coin_VIP");
        D.Place(P + "Assets/Couch_05.prefab", vip, new Vector3(4.5f, 0f, 12.35f), 180f);
        D.Place(P + "Assets/Table_01.prefab", vip, new Vector3(4.5f, 0f, 11.3f), 0f);
        D.Place(P + "Assets/Lamp_05.prefab", vip, new Vector3(6.9f, 0f, 12.5f), 0f);
        D.Place(P + "Assets/Flower_03.prefab", vip, new Vector3(2.4f, 0f, 12.5f), 0f);
        D.Place(P + "Assets/Fence_09.prefab", vip, new Vector3(3.0f, 0f, 10.4f), 0f);
        D.Place(P + "Assets/Fence_09.prefab", vip, new Vector3(6.0f, 0f, 10.4f), 0f);
        D.Box(vip, "VIP_Carpet", new Vector3(4.5f, 0.006f, 11.7f), new Vector3(3.2f, 0.01f, 2.2f), D.Mat("Black_Gold_Carpet", new Color(0.08f, 0.06f, 0.04f), 0.2f, 0.3f), false);
        D.Text(vip, "VIP_Text", "VIP", new Vector3(7.37f, 2.6f, 11.6f), 90f, 4f, new Color(1f, 0.8f, 0.3f));

        // --- Games room lighting
        Lights(games, new[] { new Vector3(0f, 3.45f, 6.5f), new Vector3(0f, 3.45f, 10.5f), new Vector3(-6.5f, 3.45f, 7f), new Vector3(6.5f, 3.45f, 7f) }, lamp);

        // =========================================================== 3. CENTRAL ROOM: machines + bar
        var central = D.Group(root, "Machines_Room");
        foreach (string n in new[] { "Table_06", "Table_06 (1)" })
        {
            var t = GameObject.Find(n);
            if (t != null) Undo.DestroyObjectImmediate(t);
        }
        // left island: 2 rows back to back
        for (int i = 0; i < 3; i++)
        {
            D.Place(P + "Games/Slot_Machine_01.prefab", central, new Vector3(-3.15f, 0f, -1.1f + i * 1.05f), 90f);
            D.Place(P + "Games/Slot_Machine_02.prefab", central, new Vector3(-4.05f, 0f, -1.1f + i * 1.05f), -90f);
        }
        // right island, turned towards the aisle
        for (int i = 0; i < 3; i++)
            D.Place(P + "Games/Slot_Machine_01.prefab", central, new Vector3(3.0f, 0f, -0.6f + i * 1.05f), -90f);
        D.Box(central, "Island_Base_L", new Vector3(-3.6f, 0.03f, 0f), new Vector3(2.2f, 0.06f, 3.4f), black, false);
        D.Box(central, "Island_LED_L", new Vector3(-3.6f, 0.065f, 0f), new Vector3(2.25f, 0.01f, 3.45f), ledPink, false);
        D.Spot(central, "Spot_Island_L", new Vector3(-3.6f, 3.45f, 0f), 4.5f, 70f, new Color(1f, 0.4f, 0.75f), false);
        D.Spot(central, "Spot_Island_R", new Vector3(3.0f, 3.45f, 0.45f), 4.5f, 60f, new Color(1f, 0.4f, 0.75f), false);
        MoveTo("209", new Vector3(6.2f, -1f, -0.55f), 90f);
        MoveTo("Bar_Text", new Vector3(-7.37f, -1f, 2.1f), -90f); // BAR sign readable from the room
        // golden aisle extended from the entrance to the games room
        var aisle = GameObject.Find("Entrance_Carpet");
        if (aisle != null)
        {
            Undo.RecordObject(aisle.transform, "Carpet");
            aisle.transform.position = new Vector3(0f, 0.005f, -2.5f);
            aisle.transform.localScale = new Vector3(1.4f, 0.01f, 15f);
        }

        // =========================================================== 4. ENTRANCE HALL (south)
        var hall = D.Group(root, "Entrance_Hall");
        D.Box(hall, "Hall_Floor", new Vector3(0f, -0.05f, -7.5f), new Vector3(7f, 0.1f, 5f), marble);
        D.Box(hall, "Hall_Ceiling", new Vector3(0f, 3.6f, -7.55f), new Vector3(7.2f, 0.2f, 5.1f), ceil);
        D.Box(hall, "West_Hall_Wall", new Vector3(-3.5f, 1.75f, -7.5f), new Vector3(0.2f, 3.5f, 5f), wallHall);
        D.Box(hall, "East_Hall_Wall",   new Vector3(3.5f, 1.75f, -7.5f),  new Vector3(0.2f, 3.5f, 5f), wallHall);
        D.Box(hall, "South_Hall_Wall_L", new Vector3(-2.5f, 1.75f, -10f), new Vector3(2.2f, 3.5f, 0.2f), wallHall);
        D.Box(hall, "South_Hall_Wall_R", new Vector3(2.5f, 1.75f, -10f),  new Vector3(2.2f, 3.5f, 0.2f), wallHall);
        D.Box(hall, "Door_Lintel", new Vector3(0f, 3.05f, -10f), new Vector3(3f, 0.9f, 0.2f), wallHall);
        D.Box(hall, "LED_Hall_O", new Vector3(-3.38f, 3.3f, -7.5f), new Vector3(0.03f, 0.05f, 5f), ledGold, false);
        D.Box(hall, "LED_Hall_E", new Vector3(3.38f, 3.3f, -7.5f), new Vector3(0.03f, 0.05f, 5f), ledGold, false);
        D.Box(hall, "Door_Frame_L", new Vector3(-1.45f, 1.3f, -10f), new Vector3(0.1f, 2.6f, 0.26f), gold, false);
        D.Box(hall, "Door_Frame_R", new Vector3(1.45f, 1.3f, -10f), new Vector3(0.1f, 2.6f, 0.26f), gold, false);
        D.Box(hall, "Door_Frame_T", new Vector3(0f, 2.6f, -10f), new Vector3(3f, 0.1f, 0.26f), gold, false);
        D.Box(hall, "Hall_Carpet", new Vector3(0f, 0.005f, -7.5f), new Vector3(1.6f, 0.01f, 5f), D.Mat("Red_Carpet", new Color(0.35f, 0.04f, 0.06f), 0f, 0.1f), false);
        // reception
        D.Box(hall, "Reception_Counter", new Vector3(2.5f, 0.55f, -7.3f), new Vector3(0.6f, 1.1f, 2.2f), wood);
        D.Box(hall, "Reception_Top", new Vector3(2.45f, 1.12f, -7.3f), new Vector3(0.75f, 0.05f, 2.3f), gold);
        D.Place(P + "Ready_Characters/3_Actor.prefab", hall, new Vector3(3.05f, 0f, -7.3f), -90f);
        D.Text(hall, "Reception_Text", "RECEPTION", new Vector3(3.38f, 2.4f, -7.3f), 90f, 3f, new Color(1f, 0.8f, 0.3f));
        // waiting lounge
        D.Place(P + "Assets/Couch_05.prefab", hall, new Vector3(-2.9f, 0f, -7.3f), 90f);
        D.Place(P + "Assets/ATM_03.prefab", hall, new Vector3(-3.0f, 0f, -9.2f), 90f);
        D.Place(P + "Assets/Flower_03.prefab", hall, new Vector3(-3.0f, 0f, -5.6f), 0f);
        D.Place(P + "Assets/Flower_03.prefab", hall, new Vector3(3.0f, 0f, -9.5f), 0f);
        D.Place(P + "Assets/Flower_03.prefab", hall, new Vector3(3.0f, 0f, -5.6f), 0f);
        D.Text(hall, "Welcome_Text", "WELCOME", new Vector3(0f, 3.05f, -5.12f), 0f, 3f, new Color(1f, 0.75f, 0.25f));
        // lustre
        D.Prim(hall, PrimitiveType.Cylinder, "Chandelier", new Vector3(0f, 3.3f, -7.5f), new Vector3(0.9f, 0.08f, 0.9f), gold);
        D.Prim(hall, PrimitiveType.Sphere, "Chandelier_Glow", new Vector3(0f, 3.15f, -7.5f), new Vector3(0.5f, 0.3f, 0.5f), lamp);
        Lights(hall, new[] { new Vector3(0f, 3.45f, -6.5f), new Vector3(0f, 3.45f, -9f) }, lamp);
        // outside sign, guard, red carpet moved to the new door
        MoveTo("Outside_Sign", new Vector3(0f, 3.05f, -10.12f), 0f);
        MoveXZ("77_Security", new Vector3(-2.2f, 0f, -10.8f), 180f);
        var tr = GameObject.Find("Outside_Red_Carpet");
        if (tr != null) { Undo.RecordObject(tr.transform, "Felt"); tr.transform.position = new Vector3(0f, 0.005f, -11.6f); }

        // player's starting point: in the hall, facing the casino entrance
        var rig = Object.FindAnyObjectByType<OVRCameraRig>()?.gameObject;   // "Camera Rig" Building Block or old rig
        if (rig != null)
        {
            Undo.RecordObject(rig.transform, "Spawn");
            rig.transform.position = new Vector3(0f, 0f, -9.2f);
            rig.transform.rotation = Quaternion.identity;
        }

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Selection.activeGameObject = ext;
        Debug.Log("[Casino] Expansion done: hall + slot machine room + games room. Press Ctrl+S.");
    }

    [MenuItem("Casino/Reload the saved scene (discards unsaved changes)", false, 50)]
    public static void Reload()
    {
        var scene = SceneManager.GetActiveScene();
        EditorSceneManager.OpenScene(scene.path, OpenSceneMode.Single);
    }

    // =================================================================== Roulette
    private static void BuildRoulette(Transform parent, Vector3 o, Material wood, Material gold, Material felt,
        Material red, Material black, Material green, Material white, Material lamp)
    {
        var z = D.Group(parent, "Zone_Roulette");
        // table
        D.Box(z, "Roulette_Leg_L", o + new Vector3(-0.9f, 0.36f, 0f), new Vector3(0.15f, 0.72f, 0.8f), wood);
        D.Box(z, "Roulette_Leg_R", o + new Vector3(0.9f, 0.36f, 0f), new Vector3(0.15f, 0.72f, 0.8f), wood);
        D.Box(z, "Roulette_Tabletop", o + new Vector3(0f, 0.73f, 0f), new Vector3(2.6f, 0.04f, 1.2f), wood);
        D.Box(z, "Roulette_Felt", o + new Vector3(0f, 0.752f, 0f), new Vector3(2.5f, 0.005f, 1.1f), felt, false);

        // betting grid: 0 + 12 columns x 3 rows
        Vector3 g0 = o + new Vector3(-0.15f, 0.757f, 0f);
        float cw = 0.11f, ch = 0.26f;
        var grid = D.Group(z, "Betting_Grid");
        var zero = D.Box(grid, "Cell_0", g0 + new Vector3(-cw, 0f, 0f), new Vector3(cw * 0.95f, 0.003f, ch * 3f), green, false);
        FlatText(grid, "0", g0 + new Vector3(-cw, 0.004f, 0f), 0.6f);
        for (int col = 0; col < 12; col++)
            for (int row = 0; row < 3; row++)
            {
                int n = col * 3 + (row + 1);
                Vector3 p = g0 + new Vector3(col * cw, 0f, (row - 1) * ch);
                D.Box(grid, "Cell_" + n, p, new Vector3(cw * 0.92f, 0.003f, ch * 0.92f), RouletteWheel.IsRed(n) ? red : black, false);
                FlatText(grid, n.ToString(), p + new Vector3(0f, 0.004f, 0f), 0.5f);
            }

        // wheel
        Vector3 wc = o + new Vector3(-0.85f, 0.75f, 0f);
        D.Prim(z, PrimitiveType.Cylinder, "Bowl", wc + new Vector3(0f, 0.03f, 0f), new Vector3(0.92f, 0.03f, 0.92f), wood);
        var wheel = new GameObject("Wheel").transform;
        wheel.SetParent(z, false);
        wheel.position = wc + new Vector3(0f, 0.065f, 0f);
        var disc = D.Prim(wheel, PrimitiveType.Cylinder, "Disc", wheel.position, new Vector3(0.74f, 0.01f, 0.74f), black);
        Object.DestroyImmediate(disc.GetComponent<Collider>());
        var cone = D.Prim(wheel, PrimitiveType.Cylinder, "Center", wheel.position + new Vector3(0f, 0.03f, 0f), new Vector3(0.22f, 0.03f, 0.22f), gold);
        Object.DestroyImmediate(cone.GetComponent<Collider>());
        var handle = D.Prim(wheel, PrimitiveType.Cube, "Crossbar", wheel.position + new Vector3(0f, 0.07f, 0f), new Vector3(0.25f, 0.02f, 0.03f), gold);
        Object.DestroyImmediate(handle.GetComponent<Collider>());
        int count = RouletteWheel.Order.Length;
        for (int i = 0; i < count; i++)
        {
            int n = RouletteWheel.Order[i];
            var pocket = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pocket.name = "Cell_" + n;
            Object.DestroyImmediate(pocket.GetComponent<Collider>());
            pocket.transform.SetParent(wheel, false);
            Quaternion r = Quaternion.Euler(0f, i * 360f / count, 0f);
            pocket.transform.localRotation = r;
            pocket.transform.localPosition = r * new Vector3(0f, 0.012f, 0.3f);
            pocket.transform.localScale = new Vector3(0.048f, 0.01f, 0.07f);
            pocket.GetComponent<MeshRenderer>().sharedMaterial = n == 0 ? green : (RouletteWheel.IsRed(n) ? red : black);
        }
        var ballPivot = new GameObject("Ball_Pivot").transform;
        ballPivot.SetParent(z, false);
        ballPivot.position = wheel.position;
        var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        ball.name = "Ball";
        Object.DestroyImmediate(ball.GetComponent<Collider>());
        ball.transform.SetParent(ballPivot, false);
        ball.transform.localPosition = new Vector3(0f, 0.03f, 0.3f);
        ball.transform.localScale = Vector3.one * 0.025f;
        ball.GetComponent<MeshRenderer>().sharedMaterial = white;

        // result panel
        D.Box(z, "Roulette_Panel", o + new Vector3(0f, 2.55f, 0.9f), new Vector3(2f, 0.7f, 0.04f), black, false);
        D.Text(z, "Roulette_Title", "ROULETTE", o + new Vector3(0f, 2.75f, 0.87f), 0f, 2.6f, new Color(1f, 0.8f, 0.3f));
        var resGo = new GameObject("Roulette_Result");
        resGo.transform.SetParent(z, false);
        var res = resGo.AddComponent<TextMeshPro>();
        res.text = "Place your bets";
        res.fontSize = 2.2f;
        res.alignment = TextAlignmentOptions.Center;
        res.rectTransform.sizeDelta = new Vector2(2f, 0.4f);
        resGo.transform.position = o + new Vector3(0f, 2.4f, 0.87f);
        D.Box(z, "Cable_Roulette_G", o + new Vector3(-0.8f, 3.1f, 0.9f), new Vector3(0.01f, 0.4f, 0.01f), black, false);
        D.Box(z, "Cable_Roulette_D", o + new Vector3(0.8f, 3.1f, 0.9f), new Vector3(0.01f, 0.4f, 0.01f), black, false);

        // logic + sounds
        var rw = z.gameObject.AddComponent<RouletteWheel>();
        var spin = z.gameObject.AddComponent<AudioSource>();
        spin.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(RouletteClip);
        spin.playOnAwake = false; spin.spatialBlend = 1f; spin.spatialize = true; spin.minDistance = 1f; spin.maxDistance = 12f;
        var win = resGo.AddComponent<AudioSource>();
        win.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Chime);
        win.playOnAwake = false; win.spatialBlend = 1f; win.spatialize = true; win.minDistance = 1f; win.maxDistance = 12f;
        var so = new SerializedObject(rw);
        so.FindProperty("wheel").objectReferenceValue = wheel;
        so.FindProperty("ballPivot").objectReferenceValue = ballPivot;
        so.FindProperty("spinAudio").objectReferenceValue = spin;
        so.FindProperty("winAudio").objectReferenceValue = win;
        so.FindProperty("resultText").objectReferenceValue = res;
        so.ApplyModifiedProperties();

        // "SPIN" poke button
        var btn = CreatePokeButton(z, "Spin_Button", o + new Vector3(1.05f, 0.82f, -0.42f), "SPIN");
        if (btn != null)
        {
            var poke = btn.GetComponentInChildren<PokeInteractable>(true);
            if (poke != null)
            {
                var wrapper = Undo.AddComponent<InteractableUnityEventWrapper>(btn);
                wrapper.InjectAllInteractableUnityEventWrapper(poke);
                UnityEventTools.AddPersistentListener(wrapper.WhenSelect, rw.Spin);
                EditorUtility.SetDirty(wrapper);
            }
        }

        // grabbable chips
        var chipMats = new[] { D.Mat("Red_Chip", Color.red, 0f, 0.5f), D.Mat("Green_Chip", Color.green, 0f, 0.5f), D.Mat("White_Chip", Color.white, 0f, 0.5f) };
        for (int i = 0; i < 6; i++)
            CasinoSetup.CreateChip("Roulette_Chip_" + (i + 1), chipMats[i % 3], z, o + new Vector3(0.3f + i * 0.1f, 0.775f, -0.48f));

        // stools + spotlight
        D.Stool(z, o + new Vector3(-0.6f, 0f, -0.95f), black, D.Mat("Red_Leather", new Color(0.45f, 0.05f, 0.05f), 0f, 0.5f));
        D.Stool(z, o + new Vector3(0.7f, 0f, -0.95f), black, D.Mat("Red_Leather", new Color(0.45f, 0.05f, 0.05f), 0f, 0.5f));
        D.Spot(z, "Spot_Roulette", o + new Vector3(0f, 3.45f, 0f), 4.5f, 60f, new Color(1f, 0.88f, 0.7f), true);
        D.Box(z, "Roulette_Lamp", o + new Vector3(0f, 3.47f, 0f), new Vector3(0.8f, 0.04f, 0.4f), lamp, false);
    }

    // =================================================================== helpers
    private static GameObject CreatePokeButton(Transform parent, string name, Vector3 pos, string label)
    {
        string path = AssetDatabase.FindAssets("OculusInteractionSamplePokeButton t:Prefab")
            .Select(AssetDatabase.GUIDToAssetPath)
            .FirstOrDefault(p => p.EndsWith("/OculusInteractionSamplePokeButton.prefab"));
        var prefab = path != null ? AssetDatabase.LoadAssetAtPath<GameObject>(path) : null;
        if (prefab == null) { Debug.LogError("[Casino] Poke button prefab not found."); return null; }
        var btn = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        btn.name = name;
        btn.transform.position = pos;
        btn.transform.rotation = Quaternion.Euler(45f, 0f, 0f);
        SetLabel(btn, label);
        return btn;
    }

    private static void SetLabel(GameObject btn, string label)
    {
        foreach (var t in btn.GetComponentsInChildren<TMP_Text>(true))
        {
            Undo.RecordObject(t, "Label");
            t.text = label;
            EditorUtility.SetDirty(t);
        }
    }

    private static void FlatText(Transform parent, string text, Vector3 pos, float size)
    {
        var go = new GameObject("N_" + text);
        go.transform.SetParent(parent, false);
        var tmp = go.AddComponent<TextMeshPro>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
        tmp.rectTransform.sizeDelta = new Vector2(0.1f, 0.1f);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
    }

    private static void Lights(Transform parent, Vector3[] positions, Material lamp)
    {
        for (int i = 0; i < positions.Length; i++)
        {
            D.Box(parent, "CeilingLight_" + i, positions[i] + new Vector3(0f, 0.02f, 0f), new Vector3(0.4f, 0.03f, 0.4f), lamp, false);
            var l = new GameObject("Light_" + i).AddComponent<Light>();
            l.transform.SetParent(parent, false);
            l.transform.position = positions[i] - new Vector3(0f, 0.3f, 0f);
            l.type = LightType.Point;
            l.range = 6f;
            l.intensity = 1.6f;
            l.color = new Color(1f, 0.78f, 0.55f);
            l.shadows = LightShadows.None;
        }
    }

    private static void MoveTo(string objName, Vector3 pos, float rotY)
    {
        var go = GameObject.Find(objName);
        if (go == null) return;
        Undo.RecordObject(go.transform, "Move");
        if (pos.y < 0f) pos.y = go.transform.position.y; // y < 0: keep the current height
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, rotY, 0f);
    }

    private static void MoveXZ(string objName, Vector3 pos, float rotY)
    {
        var go = GameObject.Find(objName);
        if (go == null) return;
        Undo.RecordObject(go.transform, "Move");
        go.transform.position = new Vector3(pos.x, go.transform.position.y, pos.z);
        go.transform.rotation = Quaternion.Euler(0f, rotY, 0f);
    }
}
