using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using TMPro;

// Menu "Casino/ATM": second scene.
//  1. In MainScene, adds to each ATM (ATM_01, ATM_03...) an "ATM" poke button + a return point.
//  2. Creates Assets/Scenes/ATMScene.unity: a room with a big screen and 3D buttons
//     to exchange account money for chips (5 types). EXIT brings the player back to the same ATM.
//  3. Puts MainScene (start scene) and ATMScene in the build scene list.
public static class CasinoAtm
{
    private const string MainScenePath = "Assets/Scenes/MainScene.unity";
    private const string AtmScenePath = "Assets/Scenes/" + AtmTravel.AtmSceneName + ".unity";
    private const string SampleScenePath = "Assets/Scenes/SampleScene.unity";
    private const string Chime = "Assets/ithappy/Casino_Free/Sound/Callum Donaldson - Casino Tones - Ascending Win Chime.wav";
    private const string AmbiencePath = "Assets/Casino/Audio/Casino_Ambience.wav";

    // Size of the ATM button in the casino: 1 = normal size of the poke button, 1.5 = 50% bigger, etc.
    private const float ButtonSize = 1.3f;

    // Text size on the ATM room keypad (1 = default size of the poke button labels)
    private const float KeyLabelSize = 1.8f;
    private const float ChipLabelSize = 0.6f;

    // Size of the whole keypad stand in the ATM room (desk, panel, keys, chips): 1 = original size
    private const float KeypadScale = 0.7f;
    // Distance (m) from the player's spawn point to the keypad (0.5-0.6 = within arm reach)
    private const float KeypadDistance = 0.55f;

    // Shininess of the ATM screen: 0 = matte (no reflection), 1 = mirror
    private const float ScreenGloss = 0.15f;

    private const string PropsFolder = "Assets/ithappy/Casino_Free/Prefabs/Assets/";

    private static readonly string[] ChipMats = { "White_Chip", "Red_Chip", "Blue_Chip", "Green_Chip", "Black_Chip" };
    private static readonly Color[] ChipColors =
    {
        new Color(0.92f, 0.92f, 0.92f), new Color(0.80f, 0.10f, 0.10f), new Color(0.10f, 0.25f, 0.85f),
        new Color(0.10f, 0.60f, 0.20f), new Color(0.08f, 0.08f, 0.08f),
    };

    [MenuItem("Casino/ATM - Build ATM room and ATM buttons", false, 20)]
    public static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var main = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);

        var rig = Object.FindAnyObjectByType<OVRCameraRig>();
        if (rig == null)
        {
            EditorUtility.DisplayDialog("Casino ATM", "OVRCameraRig not found in MainScene.", "OK");
            return;
        }

        // 1. entrances on the casino ATMs
        int added = AddEntrances();
        EditorSceneManager.MarkSceneDirty(main);
        EditorSceneManager.SaveScene(main);

        // 2. ATM room
        bool build = !File.Exists(AtmScenePath) ||
            EditorUtility.DisplayDialog("Casino ATM", AtmScenePath + " already exists. Rebuild it? (manual changes made in that scene will be lost)", "Rebuild", "Keep");
        if (build) BuildAtmScene(rig.gameObject, main);

        // 3. build scenes
        UpdateBuildSettings();

        Debug.Log("[Casino ATM] " + added + " ATM button(s) added in MainScene" + (build ? ", ATMScene built" : "") + ". Build scenes: MainScene, ATMScene.");
    }

    // ------------------------------------------------------------------ MainScene: buttons on the ATMs
    // Running the menu again replaces the existing ATM entrances (button, sign, return point).
    private static int AddEntrances()
    {
        foreach (var old in Object.FindObjectsByType<AtmEntrance>(FindObjectsInactive.Include))
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

        int count = 0;
        // only the ATM models themselves (ATM_01, ATM_03...), never objects we created
        var atms = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude)
            .Where(t => Regex.IsMatch(t.name, @"^ATM_\d+") && PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject))
            .ToList();
        foreach (var m in atms)
        {
            // real meshes only (particles would distort the size)
            var rends = m.GetComponentsInChildren<Renderer>().Where(r => r is MeshRenderer || r is SkinnedMeshRenderer).ToArray();
            if (rends.Length == 0) continue;
            Bounds b = rends[0].bounds;
            foreach (var r in rends) b.Encapsulate(r.bounds);

            // the front of the ithappy models is their +Z axis (like the slot machines)
            Vector3 f = m.forward; f.y = 0f; f.Normalize();
            float ext = Mathf.Abs(f.x) * b.extents.x + Mathf.Abs(f.z) * b.extents.z;
            Vector3 front = new Vector3(b.center.x, m.position.y, b.center.z) + f * ext;
            Quaternion face = Quaternion.LookRotation(-f);   // player looking at the ATM

            var root = new GameObject("ATM_Entrance");
            Undo.RegisterCreatedObjectUndo(root, "ATM");
            root.transform.SetParent(m, true);
            root.transform.SetPositionAndRotation(front, face);

            var back = new GameObject("Return_Point");   // move it if the player reappears in the wrong place
            back.transform.SetParent(root.transform, true);
            back.transform.SetPositionAndRotation(front + f * 0.7f, face);

            var entrance = Undo.AddComponent<AtmEntrance>(root);
            var so = new SerializedObject(entrance);
            so.FindProperty("atmId").stringValue = PathOf(m);
            so.FindProperty("returnPoint").objectReferenceValue = back.transform;
            so.ApplyModifiedPropertiesWithoutUndo();

            var btn = CasinoGames.PokeButton(root.transform, "ATM_Button", front + f * 0.15f + Vector3.up * 1.05f,
                face * Quaternion.Euler(45f, 0f, 0f), "ATM", entrance.Enter);
            if (btn != null)
            {
                btn.transform.localScale *= ButtonSize;   // relative to the prefab's own size
                CasinoFix3.AddRay(btn, entrance.Enter);
            }
            Text3D(root.transform, "ATM_Sign", "CHIPS / ATM", front + f * 0.05f + Vector3.up * (b.max.y - m.position.y + 0.15f),
                face, 0.8f, new Color(1f, 0.85f, 0.3f), new Vector2(0.8f, 0.15f));
            count++;
        }
        return count;
    }

    private static string PathOf(Transform t) => t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name;

    // ------------------------------------------------------------------ ATMScene
    // A small bank vault: marble floor, dark walls with gold trims, columns, safes, gold bars,
    // a big screen and a tilted keypad in front of the player.
    private static void BuildAtmScene(GameObject rig, Scene main)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);

        // player: copy of the casino's VR rig (hands, controllers, poke, ray, locomotion)
        var spawn = new GameObject("Player_Spawn");
        spawn.transform.SetPositionAndRotation(new Vector3(0f, 0f, 0f), Quaternion.identity);
        spawn.AddComponent<AtmRoomSpawn>();
        var player = Object.Instantiate(rig);
        player.name = rig.name;
        player.transform.SetPositionAndRotation(spawn.transform.position, spawn.transform.rotation);

        // materials (existing casino materials are reused, not modified)
        var marble = CasinoSetup.Mat("Marble", new Color(0.85f, 0.83f, 0.8f));
        var wallMat = CasinoSetup.Mat("Black_Wall", new Color(0.06f, 0.06f, 0.07f));
        var panelMat = CasinoSetup.Mat("Burgundy_Wall", new Color(0.35f, 0.05f, 0.08f));
        var ceiling = CasinoSetup.Mat("Ceiling", new Color(0.1f, 0.1f, 0.1f));
        var black = CasinoSetup.Mat("Glossy_Black", new Color(0.03f, 0.03f, 0.03f));
        var wood = CasinoSetup.Mat("Dark_Wood", new Color(0.22f, 0.11f, 0.05f));
        var gold = CasinoSetup.Mat("Gold", new Color(1f, 0.75f, 0.2f));
        var carpet = CasinoSetup.Mat("Red_Carpet", new Color(0.45f, 0.04f, 0.06f));
        var spot = CasinoSetup.Mat("Spot_Ceiling", new Color(1f, 0.95f, 0.8f));

        // lighting: warm ambient; each ceiling spot below has its own light
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.32f, 0.28f, 0.26f);
        RenderSettings.skybox = null;

        // room: 6 m wide (x -3..3), 6 m deep (z -2..4), 3.2 m high
        const float W = 3f, Z0 = -2f, Z1 = 4f, H = 3.2f;
        float zc = (Z0 + Z1) / 2f, depth = Z1 - Z0;
        var room = new GameObject("ATM_Room").transform;
        Box(room, "Floor", new Vector3(0f, -0.05f, zc), new Vector3(2 * W, 0.1f, depth), marble);
        Box(room, "Carpet", new Vector3(0f, 0.005f, 0.6f), new Vector3(2.4f, 0.01f, 3.4f), carpet);
        Box(room, "Ceiling", new Vector3(0f, H + 0.05f, zc), new Vector3(2 * W, 0.1f, depth), ceiling);
        Wall(room, "Wall_North", new Vector3(0f, 0f, Z1), new Vector3(2 * W, H, 0.1f), Vector3.back, wallMat, panelMat, wood, gold);
        Wall(room, "Wall_South", new Vector3(0f, 0f, Z0), new Vector3(2 * W, H, 0.1f), Vector3.forward, wallMat, panelMat, wood, gold);
        Wall(room, "Wall_East", new Vector3(W, 0f, zc), new Vector3(0.1f, H, depth), Vector3.left, wallMat, panelMat, wood, gold);
        Wall(room, "Wall_West", new Vector3(-W, 0f, zc), new Vector3(0.1f, H, depth), Vector3.right, wallMat, panelMat, wood, gold);
        for (int i = 0; i < 6; i++)   // ceiling spots, each with a light just below it
        {
            var pos = new Vector3(i % 2 == 0 ? -1.2f : 1.2f, H - 0.01f, -0.8f + (i / 2) * 1.9f);
            var bulb = Cylinder(room, "Ceiling_Spot", pos, new Vector3(0.18f, 0.01f, 0.18f), spot);
            AddLight(bulb, "Light", pos - Vector3.up * 0.1f, 1.3f, 4.5f);
        }

        // decoration (ithappy props, scaled to a target height and put on the floor)
        Prop(room, "Column_17", new Vector3(-2.6f, 0f, 3.6f), 0f, H);
        Prop(room, "Column_17", new Vector3(2.6f, 0f, 3.6f), 0f, H);
        Prop(room, "Column_17", new Vector3(-2.6f, 0f, -1.6f), 0f, H);
        Prop(room, "Column_17", new Vector3(2.6f, 0f, -1.6f), 0f, H);
        Prop(room, "SafeBox_01", new Vector3(-2.35f, 0f, 2.6f), 90f, 1.5f);
        Prop(room, "SafeBox_01", new Vector3(2.35f, 0f, 2.6f), -90f, 1.5f);
        Prop(room, "Flower_03", new Vector3(-2.55f, 0f, -0.9f), 0f, 1.1f);
        Prop(room, "Flower_03", new Vector3(2.55f, 0f, -0.9f), 0f, 1.1f);
        GoldStand(room, new Vector3(-2.2f, 0f, 0.9f), wood, gold);
        GoldStand(room, new Vector3(2.2f, 0f, 0.9f), wood, gold);

        // big screen on the back wall
        var atm = new GameObject("ATM_Machine").transform;
        const float screenY = 1.85f, screenZ = Z1 - 0.12f;
        Box(atm, "Screen_Frame", new Vector3(0f, screenY, screenZ + 0.03f), new Vector3(3.3f, 1.75f, 0.06f), gold);
        // matte screen material (its own asset, so the glossy slot machine screens are not changed)
        var screenMat = CasinoDecor.Mat("ATM_Screen", new Color(0.02f, 0.03f, 0.05f), 0f, ScreenGloss);
        Box(atm, "Screen", new Vector3(0f, screenY, screenZ), new Vector3(3.1f, 1.55f, 0.06f), screenMat);
        var screen = Text3D(atm, "Screen_Text", "CASINO ATM", new Vector3(0f, screenY, screenZ - 0.04f), Quaternion.identity,
            1f, Color.white, new Vector2(2.9f, 1.4f));
        screen.alignment = TextAlignmentOptions.Left;
        screen.fontStyle = FontStyles.Normal;
        screen.enableAutoSizing = true;
        screen.fontSizeMin = 0.4f;
        screen.fontSizeMax = 1.5f;
        Text3D(atm, "Sign", "CASINO BANK", new Vector3(0f, screenY + 1.05f, screenZ - 0.02f), Quaternion.identity,
            2.2f, new Color(1f, 0.82f, 0.3f), new Vector2(3.2f, 0.35f));

        // tilted desk with the keys, in front of the player
        const float deskTop = 0.8f;
        Box(atm, "Desk", new Vector3(0f, deskTop / 2f, KeypadDistance + 0.12f), new Vector3(1.7f * KeypadScale, deskTop, 0.6f * KeypadScale), wood);
        Box(atm, "Desk_Trim", new Vector3(0f, deskTop + 0.015f, KeypadDistance + 0.12f), new Vector3(1.74f * KeypadScale, 0.03f, 0.64f * KeypadScale), gold);
        var pad = new GameObject("Keypad").transform;
        pad.SetParent(atm, false);
        pad.SetPositionAndRotation(new Vector3(0f, deskTop + 0.18f, KeypadDistance), Quaternion.Euler(45f, 0f, 0f));
        pad.localScale = Vector3.one * KeypadScale;   // scales the panel, keys, chips and labels together
        var slab = Box(pad, "Keypad_Panel", Vector3.zero, Vector3.one, black);
        slab.localPosition = new Vector3(0f, 0f, 0.03f);
        slab.localRotation = Quaternion.identity;
        slab.localScale = new Vector3(1.6f, 0.9f, 0.04f);

        var machine = Undo.AddComponent<AtmMachine>(atm.gameObject);
        var keyAudio = pad.gameObject.AddComponent<AudioSource>();
        CasinoGames.Configure(keyAudio, null);
        var resultAudio = screen.gameObject.AddComponent<AudioSource>();
        CasinoGames.Configure(resultAudio, null);
        resultAudio.maxDistance = 12f;
        var so = new SerializedObject(machine);
        so.FindProperty("screen").objectReferenceValue = screen;
        so.FindProperty("keyAudio").objectReferenceValue = keyAudio;
        so.FindProperty("resultAudio").objectReferenceValue = resultAudio;
        so.FindProperty("successClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(Chime);
        so.ApplyModifiedPropertiesWithoutUndo();

        // one column per chip type: 3D chip with its value + "+" button + "-" button
        int n = CasinoBank.ChipTypes;
        for (int i = 0; i < n; i++)
        {
            float x = (i - (n - 1) / 2f) * 0.3f;
            ChipModel(pad, i, new Vector3(x, 0.32f, -0.01f));
            Key(pad, machine, "Key_Plus_" + CasinoBank.ChipNames[i], new Vector3(x, 0.13f, 0f), "+", AtmKey.KeyAction.AddChip, i);
            Key(pad, machine, "Key_Minus_" + CasinoBank.ChipNames[i], new Vector3(x, -0.05f, 0f), "-", AtmKey.KeyAction.RemoveChip, i);
        }
        Key(pad, machine, "Key_Clear", new Vector3(-0.45f, -0.27f, 0f), "CLEAR", AtmKey.KeyAction.Clear, 0);
        Key(pad, machine, "Key_Buy", new Vector3(0f, -0.27f, 0f), "BUY", AtmKey.KeyAction.Buy, 0);
        Key(pad, machine, "Key_Exit", new Vector3(0.45f, -0.27f, 0f), "EXIT", AtmKey.KeyAction.Exit, 0);

        // spatial ambient sound (speaker in a corner)
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AmbiencePath);
        if (clip != null)
        {
            var speaker = Box(room, "Speaker", new Vector3(-2.75f, 2.7f, Z1 - 0.3f), new Vector3(0.3f, 0.45f, 0.3f), CasinoSetup.Mat("Speaker", Color.black));
            var amb = speaker.gameObject.AddComponent<AudioSource>();
            amb.clip = clip;
            amb.volume = 0.3f;
            amb.loop = true;
            speaker.gameObject.AddComponent<SpatialAudioSource>();
        }

        EditorSceneManager.SaveScene(scene, AtmScenePath);
        SceneManager.SetActiveScene(main);
        EditorSceneManager.CloseScene(scene, true);
    }

    // Wall with a wooden lower panel, a coloured upper panel and gold trims, on the side facing "inward".
    private static void Wall(Transform room, string name, Vector3 basePos, Vector3 size, Vector3 inward, Material wall, Material panel, Material wood, Material gold)
    {
        var w = new GameObject(name).transform;
        w.SetParent(room, false);
        Box(w, "Wall", basePos + Vector3.up * size.y / 2f, size, wall);
        bool alongX = size.x > size.z;
        float length = (alongX ? size.x : size.z) - 0.3f;
        Vector3 Size(float h, float t) => alongX ? new Vector3(length, h, t) : new Vector3(t, h, length);
        Vector3 off(float t) => inward * (0.05f + t / 2f);
        Box(w, "Wainscot", basePos + Vector3.up * 0.5f + off(0.04f), Size(1f, 0.04f), wood);
        Box(w, "Trim_Low", basePos + Vector3.up * 1.0f + off(0.06f), Size(0.05f, 0.06f), gold);
        Box(w, "Panel", basePos + Vector3.up * 2.0f + off(0.02f), Size(1.6f, 0.02f), panel);
        Box(w, "Trim_High", basePos + Vector3.up * (size.y - 0.12f) + off(0.06f), Size(0.06f, 0.06f), gold);
    }

    // Small wooden stand with a pile of gold bars.
    private static void GoldStand(Transform room, Vector3 floorPos, Material wood, Material gold)
    {
        var stand = Box(room, "Gold_Stand", floorPos + Vector3.up * 0.45f, new Vector3(0.6f, 0.9f, 0.6f), wood);
        Box(room, "Gold_Stand_Top", floorPos + Vector3.up * 0.91f, new Vector3(0.64f, 0.02f, 0.64f), gold);
        for (int i = 0; i < 3; i++)
            Prop(room, i == 1 ? "Gold_Ingot_02" : "Gold_Ingot_01", floorPos + new Vector3((i - 1) * 0.15f, 0.92f, 0f), 90f, 0.08f);
        Prop(room, "Gold_Ingot_01", floorPos + new Vector3(-0.07f, 1.0f, 0f), 90f, 0.08f);
        Prop(room, "Gold_Ingot_01", floorPos + new Vector3(0.08f, 1.0f, 0f), 90f, 0.08f);
    }

    // Places an ithappy prefab, scaled so its height is "height", standing on floorPos.
    private static void Prop(Transform parent, string prefabName, Vector3 floorPos, float yRot, float height)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PropsFolder + prefabName + ".prefab");
        if (prefab == null) { Debug.LogWarning("[Casino ATM] Prop not found: " + prefabName); return; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.SetPositionAndRotation(floorPos, Quaternion.Euler(0f, yRot, 0f));
        var rends = go.GetComponentsInChildren<Renderer>().Where(r => r is MeshRenderer || r is SkinnedMeshRenderer).ToArray();
        if (rends.Length == 0) return;
        Bounds b = rends[0].bounds;
        foreach (var r in rends) b.Encapsulate(r.bounds);
        if (b.size.y > 0.0001f) go.transform.localScale *= height / b.size.y;
        b = rends[0].bounds;
        foreach (var r in rends) b.Encapsulate(r.bounds);
        go.transform.position += new Vector3(floorPos.x - b.center.x, floorPos.y - b.min.y, floorPos.z - b.center.z);
    }

    // TextMeshPro text: the text sits at local (0,0,0) inside a holder object that carries the position.
    // (New TMP text resets its own x/y position in this Unity version, which put the text on the floor;
    //  inside a positioned holder that reset no longer matters.)
    private static TextMeshPro Text3D(Transform parent, string name, string text, Vector3 worldPos, Quaternion worldRot, float size, Color color, Vector2 rect)
    {
        var holder = new GameObject(name).transform;
        holder.SetParent(parent, false);
        holder.SetPositionAndRotation(worldPos, worldRot);
        return LocalText(holder, text, size, color, rect);
    }

    private static TextMeshPro LocalText(Transform holder, string text, float size, Color color, Vector2 rect)
    {
        var go = new GameObject("Text");
        go.transform.SetParent(holder, false);
        var tmp = go.AddComponent<TextMeshPro>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = color;
        tmp.richText = true;
        tmp.rectTransform.sizeDelta = rect;
        tmp.rectTransform.anchoredPosition3D = Vector3.zero;
        tmp.rectTransform.localRotation = Quaternion.identity;
        return tmp;
    }

    private static void Key(Transform pad, AtmMachine machine, string name, Vector3 local, string label, AtmKey.KeyAction action, int chip)
    {
        var holder = new GameObject(name);
        holder.transform.SetParent(pad, false);
        holder.transform.localPosition = local;
        var key = holder.AddComponent<AtmKey>();
        key.Setup(machine, action, chip);
        var btn = CasinoGames.PokeButton(holder.transform, "Button", pad.TransformPoint(local), pad.rotation, label, key.Press);
        if (btn == null) return;
        foreach (var t in btn.GetComponentsInChildren<TMP_Text>(true)) t.fontSize *= KeyLabelSize;   // bigger key labels
        CasinoFix3.AddRay(btn, key.Press);
    }

    private static void ChipModel(Transform pad, int i, Vector3 local)
    {
        var chip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        chip.name = "Chip_" + CasinoBank.ChipNames[i];
        Object.DestroyImmediate(chip.GetComponent<Collider>());
        chip.transform.SetParent(pad, false);
        chip.transform.localPosition = local;
        chip.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);   // face turned towards the player
        chip.transform.localScale = new Vector3(0.12f, 0.006f, 0.12f);
        chip.GetComponent<MeshRenderer>().sharedMaterial = CasinoSetup.Mat(ChipMats[i], ChipColors[i]);

        var label = new GameObject("Chip_Value_" + CasinoBank.ChipNames[i]).transform;
        label.SetParent(pad, false);
        label.localPosition = local + new Vector3(0f, 0f, -0.012f);
        label.localRotation = Quaternion.identity;
        LocalText(label, CasinoBank.ChipValues[i].ToString(), ChipLabelSize, i == 0 ? Color.black : Color.white, new Vector2(0.12f, 0.07f));
    }

    private static Transform Box(Transform parent, string name, Vector3 pos, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go.transform;
    }

    private static Transform Cylinder(Transform parent, string name, Vector3 pos, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go.transform;
    }

    private static void AddLight(Transform parent, string name, Vector3 pos, float intensity, float range)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.intensity = intensity;
        l.range = range;
        l.color = new Color(1f, 0.9f, 0.75f);
        l.shadows = LightShadows.None;   // 6 shadow-casting lights would be too heavy for the Quest
    }

    // ------------------------------------------------------------------ build
    private static void UpdateBuildSettings()
    {
        var list = new List<EditorBuildSettingsScene>
        {
            new EditorBuildSettingsScene(MainScenePath, true),
            new EditorBuildSettingsScene(AtmScenePath, true),
        };
        foreach (var s in EditorBuildSettings.scenes)
            if (s.path != MainScenePath && s.path != AtmScenePath && s.path != SampleScenePath) list.Add(s);
        EditorBuildSettings.scenes = list.ToArray();
    }
}
