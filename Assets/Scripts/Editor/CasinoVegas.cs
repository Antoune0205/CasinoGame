using System.Collections.Generic;
using System.IO;
using System.Linq;
using Oculus.Interaction.Locomotion;
using Oculus.Interaction.Surfaces;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using D = CasinoDecor;

// Menu "Casino/11": Las Vegas style exterior, at night.
//  - night sky (stars + city glow), light purple haze;
//  - monumental facade: giant sign with chasing bulbs, neons on the roof, lit golden pilasters;
//  - entrance marquee (covered drop-off) with a ceiling of bulbs, LED message screen, red carpet and ropes;
//  - hotel tower with lit windows, glowing "ROYAL" totem, two dancing fountains, palm trees;
//  - avenue with a median, streetlights, moving cars, lit skyscrapers on the horizon;
//  - the forecourt is accessible (teleportation), and the player starts outside, facing the casino.
// Can be run again: everything is in "Casino_Vegas", rebuilt every time.
public static class CasinoVegas
{
    private const string RootName = "Casino_Vegas";
    private const string TexDir = "Assets/Casino/Textures/Vegas";
    private const string MeshDir = "Assets/Casino/Meshes";

    // facade (front face) and forecourt
    private const float FacadeZ = -10.45f;      // front face of the facade
    private const float FacadeHalfW = 14f;
    private const float FacadeH = 7.5f;
    private const float PlazaEndZ = -25.5f;     // edge of the sidewalk (start of the road)
    private const float RoadZ = -32f;           // center of the avenue

    private static Mesh bulbMesh;

    [MenuItem("Casino/11 - Las Vegas exterior (facade, forecourt, avenue)", false, 11)]
    public static void Build()
    {
        var old = GameObject.Find(RootName);
        if (old != null) Undo.DestroyObjectImmediate(old);
        if (!AssetDatabase.IsValidFolder(TexDir)) AssetDatabase.CreateFolder("Assets/Casino/Textures", "Vegas");
        if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder("Assets/Casino", "Meshes");

        var root = new GameObject(RootName).transform;
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Vegas");
        bulbMesh = BulbMesh();

        var M = new Mats();
        Sky();
        Facade(D.Group(root, "Facade"), M);
        Canopy(D.Group(root, "Entrance_Marquee"), M);
        Plaza(D.Group(root, "Forecourt"), M);
        Fountain(D.Group(root, "West_Fountain"), new Vector3(-8f, 0f, -17.5f), M, 0);
        Fountain(D.Group(root, "East_Fountain"), new Vector3(8f, 0f, -17.5f), M, 1);
        Pylon(D.Group(root, "Totem_Royal"), new Vector3(11.8f, 0f, -22.6f), M);
        Street(D.Group(root, "Avenue"), M);
        Palms(D.Group(root, "Palms"), M);
        Hotel(D.Group(root, "Hotel_Tower"), M);
        Skyline(D.Group(root, "City_Horizon"), M);
        Access(root);

        EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        Selection.activeGameObject = root.gameObject;
        Debug.Log("[Casino] Las Vegas exterior built. Press Ctrl+S.");
        EditorUtility.DisplayDialog("Casino",
            "Las Vegas exterior built!\n\nPress Play: you start outside, facing the casino.\nPress Ctrl+S to keep the scene.", "OK");
    }

    // ================================================================ materials

    private class Mats
    {
        public Material stone = D.Mat("Stone_Facade", new Color(0.62f, 0.52f, 0.40f), 0f, 0.35f);
        public Material stoneDark = D.Mat("Dark_Facade", new Color(0.13f, 0.10f, 0.10f), 0f, 0.3f);
        public Material gold = D.Mat("Gold", new Color(0.95f, 0.72f, 0.25f), 1f, 0.8f);
        public Material black = D.Mat("Glossy_Black", new Color(0.03f, 0.03f, 0.03f), 0.2f, 0.85f);
        public Material asphalt = D.Mat("Asphalt", new Color(0.045f, 0.045f, 0.05f), 0f, 0.35f);
        public Material concrete = D.Mat("Sidewalk", new Color(0.30f, 0.29f, 0.28f), 0f, 0.2f);
        public Material ground = D.Mat("Night_Floor", new Color(0.08f, 0.065f, 0.06f), 0f, 0.1f);
        public Material lineWhite = D.Mat("White_Marking", new Color(0.8f, 0.8f, 0.78f), 0f, 0.3f);
        public Material lineYellow = D.Mat("Yellow_Marking", new Color(0.85f, 0.62f, 0.1f), 0f, 0.3f);
        public Material carpet = D.Mat("Red_Carpet", new Color(0.35f, 0.04f, 0.06f), 0f, 0.1f);
        public Material metal = D.Mat("Dark_Metal", new Color(0.08f, 0.08f, 0.09f), 0.8f, 0.5f);
        public Material trunk = D.Mat("Palm_Trunk", new Color(0.30f, 0.21f, 0.13f), 0f, 0.15f);
        public Material leaf = D.Mat("Palm_Leaf", new Color(0.16f, 0.42f, 0.14f), 0f, 0.35f);
        public Material neonPink = D.Emissive("Pink_Neon", new Color(1f, 0.15f, 0.6f), 4f);
        public Material neonBlue = D.Emissive("Blue_Neon", new Color(0.15f, 0.55f, 1f), 4f);
        public Material neonGold = D.Emissive("Gold_Neon", new Color(1f, 0.7f, 0.25f), 4f);
        public Material neonRed = D.Emissive("Red_Neon", new Color(1f, 0.08f, 0.05f), 4f);
        public Material bulbOn = D.Emissive("Bulb_On", new Color(1f, 0.82f, 0.45f), 5f);
        public Material bulbOff = D.Mat("Bulb_Off", new Color(0.30f, 0.24f, 0.15f), 0f, 0.8f);
        public Material lamp = D.Emissive("Streetlight_Glow", new Color(1f, 0.8f, 0.5f), 4f);
        public Material water = D.Emissive("Fountain_Water", new Color(0.06f, 0.25f, 0.45f), 0.8f);
        public Material headlight = D.Emissive("Headlight", new Color(1f, 0.95f, 0.85f), 5f);
        public Material taillight = D.Emissive("Back_Light", new Color(1f, 0.05f, 0.05f), 4f);
        public Material ledScreen = D.Mat("Screen_LED", new Color(0.01f, 0.01f, 0.015f), 0.3f, 0.9f);
        public Material windows, hotelWindows, paving, spray;
        public Material textGold, textPink, textBlue;

        public Mats()
        {
            var win = WindowTexture();
            windows = Glass("City_Windows", win, new Color(0.45f, 0.45f, 0.5f), new Color(1f, 0.85f, 0.65f) * 1.5f);
            hotelWindows = Glass("Hotel_Windows", win, new Color(0.55f, 0.42f, 0.25f), new Color(1f, 0.75f, 0.42f) * 1.7f);
            paving = D.Mat("Forecourt_Paving", Color.white, 0f, 0.55f);
            var tiles = PavingTexture();
            paving.SetTexture("_BaseMap", tiles);
            paving.mainTexture = tiles;
            paving.SetTextureScale("_BaseMap", new Vector2(14f, 7f));
            paving.mainTextureScale = new Vector2(14f, 7f);
            EditorUtility.SetDirty(paving);
            spray = SprayMaterial();
        }
    }

    private static Material Glass(string name, Texture2D tex, Color baseC, Color emission)
    {
        var m = D.Mat(name, baseC, 0.4f, 0.85f);
        m.SetColor("_BaseColor", baseC);
        m.SetTexture("_BaseMap", tex);
        m.mainTexture = tex;
        m.EnableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        m.SetTexture("_EmissionMap", tex);
        m.SetColor("_EmissionColor", emission);
        EditorUtility.SetDirty(m);
        return m;
    }

    // fountain droplets: additive URP particles
    private static Material SprayMaterial()
    {
        const string path = "Assets/Casino/Materials/Water_Particles.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            AssetDatabase.CreateAsset(m, path);
        }
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/ithappy/Casino_Free/VFX/FX_Textures/Circle02.png");
        if (tex != null) m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", new Color(0.75f, 0.9f, 1f, 0.6f));
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 2f);   // additive
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.One);
        m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(m);
        return m;
    }

    // TextMeshPro "neon" text material: HDR face (caught by the bloom) + glow
    private static Material NeonText(TMP_Text sample, string name, Color face, Color glow)
    {
        string path = "Assets/Casino/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(sample.font.material);
            AssetDatabase.CreateAsset(m, path);
        }
        if (m.HasProperty("_FaceColor")) m.SetColor("_FaceColor", face);
        m.EnableKeyword("GLOW_ON");
        if (m.HasProperty("_GlowColor")) m.SetColor("_GlowColor", glow);
        if (m.HasProperty("_GlowOffset")) m.SetFloat("_GlowOffset", 0f);
        if (m.HasProperty("_GlowInner")) m.SetFloat("_GlowInner", 0.1f);
        if (m.HasProperty("_GlowOuter")) m.SetFloat("_GlowOuter", 0.45f);
        if (m.HasProperty("_GlowPower")) m.SetFloat("_GlowPower", 0.8f);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static TextMeshPro Sign(Transform parent, string name, string text, Vector3 pos, Quaternion rot, float size, Material neon, Vector2 rect)
    {
        var t = CasinoGames.MakeText(parent, name, text, pos, rot, size, Color.white, rect);
        t.textWrappingMode = TextWrappingModes.NoWrap;
        if (neon != null) t.fontSharedMaterial = neon;
        return t;
    }

    private static void EnsureTextMats(Mats M, Transform anyParent)
    {
        if (M.textGold != null) return;
        var sample = CasinoGames.MakeText(anyParent, "tmp", "", Vector3.zero, Quaternion.identity, 1f, Color.white, Vector2.one);
        M.textGold = NeonText(sample, "TMP_Gold_Neon", new Color(1f, 0.75f, 0.3f) * 2.2f, new Color(1f, 0.45f, 0.05f, 0.8f));
        M.textPink = NeonText(sample, "TMP_Pink_Neon", new Color(1f, 0.3f, 0.75f) * 2.2f, new Color(1f, 0.05f, 0.5f, 0.8f));
        M.textBlue = NeonText(sample, "TMP_Blue_Neon", new Color(0.4f, 0.75f, 1f) * 2.2f, new Color(0.05f, 0.4f, 1f, 0.8f));
        Object.DestroyImmediate(sample.gameObject);
    }

    // ================================================================ night sky

    private static void Sky()
    {
        const int W = 2048, H = 1024;
        var px = new Color32[W * H];
        var rng = new System.Random(7);
        Color ground = new Color(0.02f, 0.015f, 0.02f);
        Color glow = new Color(0.62f, 0.28f, 0.22f);       // orange glow of the city
        Color mid = new Color(0.13f, 0.05f, 0.20f);        // violet
        Color zenith = new Color(0.008f, 0.01f, 0.035f);   // midnight blue
        for (int y = 0; y < H; y++)
        {
            float e = (y / (float)(H - 1) - 0.5f) * 180f;   // elevation in degrees
            Color c;
            if (e < 0f) c = Color.Lerp(glow * 0.35f, ground, Mathf.Clamp01(-e / 6f));
            else
            {
                float a = Mathf.Clamp01(e / 14f), b = Mathf.Clamp01((e - 10f) / 45f);
                c = Color.Lerp(Color.Lerp(glow, mid, Mathf.SmoothStep(0f, 1f, a)), zenith, Mathf.SmoothStep(0f, 1f, b));
            }
            var c32 = (Color32)c;
            for (int x = 0; x < W; x++) px[y * W + x] = c32;
        }
        // stars (few near the horizon: light pollution)
        for (int i = 0; i < 2600; i++)
        {
            int x = rng.Next(W), y = rng.Next(H / 2 + 60, H);
            float e = (y / (float)(H - 1) - 0.5f) * 180f;
            float k = (float)rng.NextDouble() * Mathf.Clamp01((e - 12f) / 30f);
            if (k < 0.05f) continue;
            byte v = (byte)Mathf.Clamp(120 + 135 * k, 0, 255);
            px[y * W + x] = new Color32(v, v, (byte)Mathf.Min(255, v + 10), 255);
            if (k > 0.8f && x + 1 < W) px[y * W + x + 1] = new Color32((byte)(v / 2), (byte)(v / 2), (byte)(v / 2), 255);
        }
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.SetPixels32(px);
        var asset = SaveTexture(tex, "Vegas_Night_Sky", TextureWrapMode.Clamp, false);

        const string path = "Assets/Casino/Materials/Vegas_Night_Sky.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Skybox/Panoramic")); AssetDatabase.CreateAsset(m, path); }
        m.SetTexture("_MainTex", asset);
        m.SetFloat("_Mapping", 1f);      // latitude-longitude
        m.SetFloat("_ImageType", 0f);    // 360
        m.SetFloat("_Exposure", 1f);
        EditorUtility.SetDirty(m);
        RenderSettings.skybox = m;

        // the sun becomes moonlight (the inside is under a ceiling: little effect there)
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude))
            if (l.type == LightType.Directional)
            {
                Undo.RecordObject(l, "Moon");
                l.color = new Color(0.55f, 0.62f, 0.9f);
                l.intensity = Mathf.Min(l.intensity, 0.35f);
            }

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogColor = new Color(0.07f, 0.035f, 0.09f);
        RenderSettings.fogDensity = 0.006f;
    }

    // ================================================================ facade

    private static void Facade(Transform f, Mats M)
    {
        EnsureTextMats(M, f);
        float zc = FacadeZ + 0.15f, depth = 0.3f, y0 = -0.2f, h = FacadeH - y0;
        // wall with the opening of the hall door (x +-1.5, height 2.7)
        D.Box(f, "Left_Facade", new Vector3(-(FacadeHalfW + 1.5f) / 2f, y0 + h / 2f, zc), new Vector3(FacadeHalfW - 1.5f, h, depth), M.stone);
        D.Box(f, "Right_Facade", new Vector3((FacadeHalfW + 1.5f) / 2f, y0 + h / 2f, zc), new Vector3(FacadeHalfW - 1.5f, h, depth), M.stone);
        D.Box(f, "Facade_Above_Door", new Vector3(0f, (2.7f + FacadeH) / 2f, zc), new Vector3(3f, FacadeH - 2.7f, depth), M.stone);
        D.Box(f, "Frame_L", new Vector3(-1.55f, 1.35f, zc), new Vector3(0.12f, 2.8f, depth + 0.08f), M.gold, false);
        D.Box(f, "Frame_R", new Vector3(1.55f, 1.35f, zc), new Vector3(0.12f, 2.8f, depth + 0.08f), M.gold, false);
        D.Box(f, "Frame_T", new Vector3(0f, 2.75f, zc), new Vector3(3.22f, 0.12f, depth + 0.08f), M.gold, false);

        // building shell (hides the room boxes, seen from the forecourt) + wings behind the facade
        float back = 13.35f, len = back - (FacadeZ + 0.3f);
        float zMid = (back + FacadeZ + 0.3f) / 2f;
        D.Box(f, "West_Shell", new Vector3(-7.75f, y0 + h / 2f, zMid), new Vector3(0.2f, h, len), M.stoneDark);
        D.Box(f, "East_Shell", new Vector3(7.75f, y0 + h / 2f, zMid), new Vector3(0.2f, h, len), M.stoneDark);
        D.Box(f, "North_Shell", new Vector3(0f, y0 + h / 2f, back), new Vector3(15.7f, h, 0.2f), M.stoneDark);
        D.Box(f, "Roof", new Vector3(0f, FacadeH + 0.05f, zMid), new Vector3(15.7f, 0.1f, len), M.stoneDark, false);
        foreach (float s in new[] { -1f, 1f })
            D.Box(f, s < 0 ? "West_Wing" : "East_Wing", new Vector3(s * (7.85f + FacadeHalfW) / 2f, y0 + h / 2f, (FacadeZ + 0.3f - 4f) / 2f),
                  new Vector3(FacadeHalfW - 7.85f, h, -4f - (FacadeZ + 0.3f)), M.stoneDark);

        // dark base, golden pilasters, cornice
        float baseW = FacadeHalfW - 1.62f;   // interrupted in front of the door
        D.Box(f, "Base_L", new Vector3(-(FacadeHalfW + 1.62f) / 2f, 0.25f, FacadeZ - 0.05f), new Vector3(baseW, 0.5f, 0.1f), M.black, false);
        D.Box(f, "Base_R", new Vector3((FacadeHalfW + 1.62f) / 2f, 0.25f, FacadeZ - 0.05f), new Vector3(baseW, 0.5f, 0.1f), M.black, false);

        // the golden aisle (room -> hall) and the hall's red carpet were on top of each other at the same height
        // (they flickered into each other): the aisle now stops at the hall entrance.
        var aisle = GameObject.Find("Entrance_Carpet");
        if (aisle != null)
        {
            Undo.RecordObject(aisle.transform, "Carpet");
            aisle.transform.position = new Vector3(0f, 0.005f, 0f);
            aisle.transform.localScale = new Vector3(1.4f, 0.01f, 10f);
        }
        var hallCarpet = GameObject.Find("Hall_Carpet");
        if (hallCarpet != null)
        {
            Undo.RecordObject(hallCarpet.transform, "Felt");
            hallCarpet.transform.position = new Vector3(0f, 0.007f, -7.55f);   // up to the door's threshold
            hallCarpet.transform.localScale = new Vector3(1.6f, 0.01f, 4.9f);
        }
        foreach (float x in new[] { -12.75f, -9.5f, -6.25f, -3f, 3f, 6.25f, 9.5f, 12.75f })
        {
            D.Box(f, "Pilaster", new Vector3(x, 2.45f, FacadeZ - 0.08f), new Vector3(0.28f, 4.9f, 0.16f), M.gold, false);
            D.Box(f, "Sconce", new Vector3(x, 0.55f, FacadeZ - 0.22f), new Vector3(0.3f, 0.1f, 0.14f), M.lamp, false);
        }
        D.Box(f, "Cornice", new Vector3(0f, FacadeH + 0.1f, FacadeZ - 0.12f), new Vector3(2f * FacadeHalfW + 0.4f, 0.25f, 0.4f), M.gold, false);

        // neons on the roof
        D.Box(f, "Pink_Roof_Neon", new Vector3(0f, FacadeH + 0.32f, FacadeZ - 0.2f), new Vector3(2f * FacadeHalfW + 0.4f, 0.07f, 0.07f), M.neonPink, false);
        D.Box(f, "Blue_Facade_Neon", new Vector3(0f, 4.75f, FacadeZ - 0.1f), new Vector3(2f * FacadeHalfW, 0.06f, 0.06f), M.neonBlue, false);
        foreach (float s in new[] { -1f, 1f })
            D.Box(f, "Neon_Angle", new Vector3(s * (FacadeHalfW - 0.05f), FacadeH / 2f, FacadeZ - 0.1f), new Vector3(0.07f, FacadeH, 0.07f), M.neonPink, false);

        // giant sign: black banner, neon letters, chasing bulbs
        D.Box(f, "Sign_Banner", new Vector3(0f, 6.0f, FacadeZ - 0.09f), new Vector3(26f, 2.0f, 0.14f), M.black, false);
        Sign(f, "Sign_CASINO_ROYAL", "CASINO ROYAL", new Vector3(0f, 6.0f, FacadeZ - 0.18f), Quaternion.identity, 15f, M.textGold, new Vector2(24f, 2f));
        var bulbs = new List<Renderer>();
        BulbLine(f, new Vector3(-13f, 7.05f, FacadeZ - 0.2f), new Vector3(13f, 7.05f, FacadeZ - 0.2f), 0.3f, 0.1f, M.bulbOff, bulbs);
        BulbLine(f, new Vector3(13f, 4.95f, FacadeZ - 0.2f), new Vector3(-13f, 4.95f, FacadeZ - 0.2f), 0.3f, 0.1f, M.bulbOff, bulbs);
        Chaser(f.gameObject, bulbs, M, 3, 9f, false);

        // facade lit from below (4 spotlights)
        foreach (float x in new[] { -10f, -4.8f, 4.8f, 10f })
            UpLight(f, "Spotlight_Facade", new Vector3(x, 0.15f, FacadeZ - 1.6f), new Vector3(x, 6f, FacadeZ), new Color(1f, 0.78f, 0.5f), 12f, 55f, 4f);

        // the old outside red carpet is replaced by the forecourt's one
        var oldCarpet = GameObject.Find("Outside_Red_Carpet");
        if (oldCarpet != null) { Undo.RecordObject(oldCarpet, "Hide"); oldCarpet.SetActive(false); }
    }

    // ================================================================ entrance marquee

    private static void Canopy(Transform c, Mats M)
    {
        EnsureTextMats(M, c);
        float z0 = FacadeZ, z1 = FacadeZ - 4.6f, zm = (z0 + z1) / 2f, y = 3.55f;
        D.Box(c, "Awning", new Vector3(0f, y, zm), new Vector3(9f, 0.35f, 4.6f), M.black, false);
        D.Box(c, "Gold_Rim_Awning", new Vector3(0f, y, z1 - 0.03f), new Vector3(9.1f, 0.4f, 0.06f), M.gold, false);
        D.Box(c, "Neon_Awning", new Vector3(0f, y - 0.2f, z1 - 0.05f), new Vector3(9.1f, 0.05f, 0.05f), M.neonPink, false);
        foreach (float x in new[] { -4.2f, 4.2f })
        {
            var col = D.Prim(c, PrimitiveType.Cylinder, "Column", new Vector3(x, (y - 0.17f) / 2f, z1 + 0.35f), new Vector3(0.36f, (y - 0.17f) / 2f, 0.36f), M.gold);
            col.name = "Column";
            D.Prim(c, PrimitiveType.Cylinder, "Base_Column", new Vector3(x, 0.1f, z1 + 0.35f), new Vector3(0.6f, 0.1f, 0.6f), M.black);
        }

        // ceiling of bulbs (twinkling) + chasing border
        var under = new List<Renderer>();
        for (float x = -4.2f; x <= 4.21f; x += 0.5f)
            for (float z = z0 - 0.35f; z >= z1 + 0.3f; z -= 0.5f)
                under.Add(Bulb(c, new Vector3(x, y - 0.2f, z), 0.08f, M.bulbOff));
        Chaser(c.gameObject, under, M, 4, 4f, true);
        var edge = new List<Renderer>();
        BulbLine(c, new Vector3(-4.4f, y, z1 - 0.08f), new Vector3(4.4f, y, z1 - 0.08f), 0.3f, 0.09f, M.bulbOff, edge);

        // LED message screen on the awning, framed with bulbs
        float by = y + 0.75f, bz = z1 + 0.15f;
        D.Box(c, "Screen_Frame", new Vector3(0f, by, bz), new Vector3(7.2f, 1.2f, 0.18f), M.gold, false);
        D.Box(c, "Screen", new Vector3(0f, by, bz - 0.06f), new Vector3(7f, 1f, 0.1f), M.ledScreen, false);
        var t = Sign(c, "Screen_Text", "WELCOME", new Vector3(0f, by, bz - 0.12f), Quaternion.identity, 7f, M.textPink, new Vector2(6.8f, 0.95f));
        t.enableAutoSizing = true; t.fontSizeMax = 7f; t.fontSizeMin = 2f;
        var board = c.gameObject.AddComponent<MarqueeBoard>();
        board.text = t;
        board.messages = new[] { "WELCOME", "BLACKJACK PAYS 3 TO 2", "ROULETTE  -  LIVE DEALERS", "JACKPOT  $1,000,000", "OPEN 24 / 7" };
        board.colors = new[] { new Color(1f, 0.8f, 0.4f), new Color(1f, 1f, 1f), new Color(0.6f, 0.85f, 1f), new Color(1f, 0.85f, 0.3f), new Color(1f, 0.6f, 0.9f) };
        BulbLine(c, new Vector3(-3.6f, by + 0.6f, bz - 0.1f), new Vector3(3.6f, by + 0.6f, bz - 0.1f), 0.3f, 0.08f, M.bulbOff, edge);
        BulbLine(c, new Vector3(3.6f, by - 0.6f, bz - 0.1f), new Vector3(-3.6f, by - 0.6f, bz - 0.1f), 0.3f, 0.08f, M.bulbOff, edge);
        var ch = c.gameObject.AddComponent<NeonChaser>();
        ch.bulbs = edge.ToArray(); ch.onMaterial = M.bulbOn; ch.offMaterial = M.bulbOff; ch.pattern = 2; ch.speed = 6f;

        var l = new GameObject("Marquee_Light").AddComponent<Light>();
        l.transform.SetParent(c, false);
        l.transform.position = new Vector3(0f, y - 0.6f, zm);
        l.type = LightType.Point; l.range = 8f; l.intensity = 3f; l.color = new Color(1f, 0.8f, 0.55f); l.shadows = LightShadows.None;

        // red carpet to the sidewalk + golden ropes
        float cz0 = FacadeZ - 0.02f, cz1 = PlazaEndZ + 0.6f;
        D.Box(c, "Red_Carpet", new Vector3(0f, 0.006f, (cz0 + cz1) / 2f), new Vector3(2.2f, 0.012f, cz0 - cz1), M.carpet, false);
        foreach (float x in new[] { -1.35f, 1.35f })
        {
            Vector3? prev = null;
            for (float z = FacadeZ - 0.8f; z >= z1; z -= 1.25f)
            {
                var p = new Vector3(x, 0f, z);
                D.Prim(c, PrimitiveType.Cylinder, "Post", p + new Vector3(0f, 0.45f, 0f), new Vector3(0.07f, 0.45f, 0.07f), M.gold);
                var top = D.Prim(c, PrimitiveType.Sphere, "Post_Ball", p + new Vector3(0f, 0.93f, 0f), Vector3.one * 0.1f, M.gold);
                Object.DestroyImmediate(top.GetComponent<Collider>());
                var foot = D.Prim(c, PrimitiveType.Cylinder, "Post_Leg", p + new Vector3(0f, 0.015f, 0f), new Vector3(0.3f, 0.015f, 0.3f), M.gold);
                Object.DestroyImmediate(foot.GetComponent<Collider>());
                if (prev.HasValue)
                {
                    Vector3 a = prev.Value + Vector3.up * 0.82f, b = p + Vector3.up * 0.82f;
                    var rope = D.Prim(c, PrimitiveType.Cylinder, "Rope", (a + b) / 2f - Vector3.up * 0.06f, new Vector3(0.035f, Vector3.Distance(a, b) / 2f, 0.035f), M.carpet);
                    rope.transform.rotation = Quaternion.FromToRotation(Vector3.up, b - a);
                    Object.DestroyImmediate(rope.GetComponent<Collider>());
                }
                prev = p;
            }
        }
    }

    // ================================================================ forecourt

    private static void Plaza(Transform p, Mats M)
    {
        float z0 = FacadeZ, z1 = PlazaEndZ;
        D.Box(p, "Paving", new Vector3(0f, -0.04f, (z0 + z1) / 2f), new Vector3(34f, 0.08f, z0 - z1), M.paving);
        D.Box(p, "Sidewalk_Border", new Vector3(0f, -0.075f, z1 - 0.1f), new Vector3(260f, 0.15f, 0.2f), M.concrete, false);
        // big night floor all around
        D.Box(p, "Outside_Floor", new Vector3(0f, -0.26f, 0f), new Vector3(600f, 0.2f, 600f), M.ground, false);
        // sidewalk extended along the avenue
        D.Box(p, "West_Sidewalk", new Vector3(-80f - 17f, -0.04f, z1 + 1f), new Vector3(160f, 0.08f, 2f), M.concrete, false);
        D.Box(p, "East_Sidewalk", new Vector3(80f + 17f, -0.04f, z1 + 1f), new Vector3(160f, 0.08f, 2f), M.concrete, false);
    }

    // ================================================================ fountains

    private static void Fountain(Transform f, Vector3 center, Mats M, int seed)
    {
        f.position = center;
        var basin = MeshObj(f, "Pool", Lathe("Vegas_Pool", new[]
        {
            new Vector2(2.6f, 0f), new Vector2(2.6f, 0.5f), new Vector2(2.35f, 0.55f), new Vector2(2.3f, 0.35f), new Vector2(0f, 0.35f),
        }), M.stone);
        basin.AddComponent<MeshCollider>().sharedMesh = basin.GetComponent<MeshFilter>().sharedMesh;
        var water = D.Prim(f, PrimitiveType.Cylinder, "Water", center + new Vector3(0f, 0.42f, 0f), new Vector3(4.62f, 0.01f, 4.62f), M.water);
        Object.DestroyImmediate(water.GetComponent<Collider>());
        var ring = MeshObj(f, "LED_Ring", Lathe("Vegas_LED_Ring", new[] { new Vector2(2.36f, 0.43f), new Vector2(2.36f, 0.49f) }), M.neonBlue);
        ring.transform.localPosition = Vector3.zero;
        var ped = D.Prim(f, PrimitiveType.Cylinder, "Center_Basin", center + new Vector3(0f, 0.6f, 0f), new Vector3(0.6f, 0.25f, 0.6f), M.stone);
        Object.DestroyImmediate(ped.GetComponent<Collider>());

        var jets = new List<ParticleSystem>();
        jets.Add(Jet(f, "Jet_Center", new Vector3(0f, 0.85f, 0f), 1.6f, M));
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 4f;
            jets.Add(Jet(f, "Jet_" + i, new Vector3(Mathf.Sin(a) * 1.4f, 0.42f, Mathf.Cos(a) * 1.4f), 1f, M));
        }
        var show = f.gameObject.AddComponent<FountainShow>();
        show.jets = jets.ToArray();
        show.baseSpeed = 6.5f;
        show.figureTime = 8f + seed;

        var l = new GameObject("Fountain_Light").AddComponent<Light>();
        l.transform.SetParent(f, false);
        l.transform.localPosition = new Vector3(0f, 1.2f, 0f);
        l.type = LightType.Point; l.range = 7f; l.intensity = 2.5f; l.color = new Color(0.35f, 0.6f, 1f); l.shadows = LightShadows.None;
    }

    private static ParticleSystem Jet(Transform parent, string name, Vector3 local, float power, Mats M)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = local;
        go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);   // the cone emits towards +Z -> upward
        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.startLifetime = 1.5f * power;
        main.startSpeed = 6.5f * power;
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
        main.gravityModifier = 1f;
        main.maxParticles = 220;
        main.startColor = new Color(0.8f, 0.92f, 1f, 0.55f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var em = ps.emission;
        em.rateOverTime = 70f;
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Cone;
        sh.angle = 3f;
        sh.radius = 0.04f;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0.8f, 0f), new GradientAlphaKey(0.6f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f));
        go.GetComponent<ParticleSystemRenderer>().sharedMaterial = M.spray;
        if (power > 1.2f) main.startSpeed = 6.5f * power;
        return ps;
    }

    // ================================================================ glowing totem

    private static void Pylon(Transform t, Vector3 at, Mats M)
    {
        EnsureTextMats(M, t);
        t.position = at;
        foreach (float x in new[] { -1.2f, 1.2f })
            D.Box(t, "Leg", at + new Vector3(x, 4f, 0f), new Vector3(0.5f, 8f, 0.5f), M.gold);
        D.Box(t, "Panel", at + new Vector3(0f, 12.5f, 0f), new Vector3(3.2f, 9f, 0.6f), M.black, false);
        D.Box(t, "Rim_Panel", at + new Vector3(0f, 12.5f, 0f), new Vector3(3.4f, 9.2f, 0.5f), M.gold, false);
        D.Box(t, "Header", at + new Vector3(0f, 17.9f, 0f), new Vector3(5.4f, 1.8f, 0.7f), M.black, false);
        D.Box(t, "Neon_Header", at + new Vector3(0f, 17.9f, 0f), new Vector3(5.6f, 2.0f, 0.6f), M.neonPink, false);

        string letters = "ROYAL";
        foreach (var face in new[] { -1f, 1f })   // letters on both faces
        {
            var rot = face < 0 ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
            float z = face * 0.32f;
            for (int i = 0; i < letters.Length; i++)
                Sign(t, "Letter_" + letters[i], letters[i].ToString(), at + new Vector3(0f, 16.0f - i * 1.6f, z), rot, 14f, M.textGold, new Vector2(2.8f, 1.6f));
            Sign(t, "Text_Header", "CASINO", at + new Vector3(0f, 17.9f, face * 0.37f), rot, 10f, M.textBlue, new Vector2(5f, 1.6f));
            // LED screen between the legs
            var tx = Sign(t, "Screen_Totem", "JACKPOT", at + new Vector3(0f, 6.4f, face * 0.2f), rot, 6f, M.textPink, new Vector2(2.2f, 1.6f));
            tx.enableAutoSizing = true; tx.fontSizeMax = 6f; tx.fontSizeMin = 2f;
            tx.textWrappingMode = TextWrappingModes.Normal;
            var b = t.gameObject.AddComponent<MarqueeBoard>();
            b.text = tx;
            b.messages = new[] { "JACKPOT", "$1,000,000", "BLACK\nJACK", "ROULETTE", "LIVE\nTONIGHT" };
            b.colors = new[] { new Color(1f, 0.85f, 0.3f), new Color(0.5f, 1f, 0.5f), Color.white, new Color(1f, 0.4f, 0.4f), new Color(0.6f, 0.8f, 1f) };
            b.hold = 2.2f;
        }
        D.Box(t, "Screen_Totem_Background", at + new Vector3(0f, 6.4f, 0f), new Vector3(2.4f, 1.8f, 0.3f), M.ledScreen, false);

        // star of sparkles at the top
        for (int i = 0; i < 8; i++)
        {
            var ray = D.Box(t, "Sparkle", at + new Vector3(0f, 20.1f, 0f), new Vector3(0.12f, i % 2 == 0 ? 2.2f : 1.3f, 0.12f), M.neonGold, false);
            ray.transform.rotation = Quaternion.Euler(0f, 0f, i * 22.5f);
        }

        // bulbs on the edges of the panel and the header (visible from both sides)
        var bulbs = new List<Renderer>();
        Vector3 c = at + new Vector3(0f, 12.5f, 0f);
        BulbLine(t, c + new Vector3(-1.75f, -4.6f, 0f), c + new Vector3(-1.75f, 4.6f, 0f), 0.32f, 0.12f, M.bulbOff, bulbs);
        BulbLine(t, c + new Vector3(-1.75f, 4.65f, 0f), c + new Vector3(1.75f, 4.65f, 0f), 0.32f, 0.12f, M.bulbOff, bulbs);
        BulbLine(t, c + new Vector3(1.75f, 4.6f, 0f), c + new Vector3(1.75f, -4.6f, 0f), 0.32f, 0.12f, M.bulbOff, bulbs);
        BulbLine(t, c + new Vector3(1.75f, -4.65f, 0f), c + new Vector3(-1.75f, -4.65f, 0f), 0.32f, 0.12f, M.bulbOff, bulbs);
        Chaser(t.gameObject, bulbs, M, 4, 10f, false);
        UpLight(t, "Spotlight_Totem", at + new Vector3(0f, 0.2f, 2.5f), at + new Vector3(0f, 12f, 0f), new Color(1f, 0.85f, 0.6f), 18f, 30f, 6f);
    }

    // ================================================================ avenue

    private static void Street(Transform s, Mats M)
    {
        float roadW = 13f, half = 130f;
        D.Box(s, "Road", new Vector3(0f, -0.19f, RoadZ), new Vector3(2f * half, 0.08f, roadW), M.asphalt, false);
        D.Box(s, "Median", new Vector3(0f, -0.07f, RoadZ), new Vector3(2f * half, 0.16f, 1.2f), M.concrete, false);
        D.Box(s, "Sidewalk_Opposite", new Vector3(0f, -0.08f, RoadZ - roadW / 2f - 1f), new Vector3(2f * half, 0.16f, 2f), M.concrete, false);

        // markings: white dashes between the lanes, yellow lines along the median (a single mesh)
        var marks = new GameObject("tmp_marks").transform;
        foreach (float z in new[] { RoadZ + 3.25f, RoadZ - 3.25f })
            for (float x = -half; x < half; x += 9f)
                D.Box(marks, "Dotted", new Vector3(x, -0.148f, z), new Vector3(3f, 0.004f, 0.15f), M.lineWhite, false);
        foreach (float z in new[] { RoadZ + 0.75f, RoadZ - 0.75f })
            D.Box(marks, "Yellow_Line", new Vector3(0f, -0.148f, z), new Vector3(2f * half, 0.004f, 0.12f), M.lineYellow, false);
        Combined(s, "Markings", marks, "Vegas_Markings");

        // streetlights (one merged model, instanced)
        var lampProto = Proto("Vegas_Streetlight", b =>
        {
            Part(b, PrimitiveType.Cylinder, new Vector3(0f, 3.5f, 0f), new Vector3(0.16f, 3.5f, 0.16f), Quaternion.identity, M.metal);
            Part(b, PrimitiveType.Cylinder, new Vector3(0f, 0.3f, 0f), new Vector3(0.32f, 0.3f, 0.32f), Quaternion.identity, M.metal);
            Part(b, PrimitiveType.Cube, new Vector3(0f, 7f, -0.9f), new Vector3(0.1f, 0.1f, 1.8f), Quaternion.identity, M.metal);
            Part(b, PrimitiveType.Cube, new Vector3(0f, 6.93f, -1.75f), new Vector3(0.45f, 0.12f, 0.7f), Quaternion.identity, M.metal);
            Part(b, PrimitiveType.Cube, new Vector3(0f, 6.86f, -1.75f), new Vector3(0.38f, 0.03f, 0.6f), Quaternion.identity, M.lamp);
        });
        for (float x = -96f; x <= 96f; x += 16f)
        {
            Instance(s, "Streetlight", lampProto, new Vector3(x + 8f, 0f, PlazaEndZ - 0.5f), 0f);
            Instance(s, "Streetlight", lampProto, new Vector3(x, 0f, RoadZ - roadW / 2f - 0.6f), 180f);
        }

        // moving cars (headlights and tail lights)
        var colors = new[]
        {
            D.Mat("Black_Body", new Color(0.02f, 0.02f, 0.025f), 0.6f, 0.85f),
            D.Mat("White_Body", new Color(0.8f, 0.8f, 0.82f), 0.6f, 0.85f),
            D.Mat("Red_Body", new Color(0.45f, 0.02f, 0.03f), 0.6f, 0.85f),
            D.Mat("Yellow_Body", new Color(0.8f, 0.6f, 0.05f), 0.5f, 0.8f),   // taxi
        };
        var protos = colors.Select((m, i) => Proto("Vegas_Car_" + i, b =>
        {
            Part(b, PrimitiveType.Cube, new Vector3(0f, 0.55f, 0f), new Vector3(4.4f, 0.7f, 1.85f), Quaternion.identity, m);
            Part(b, PrimitiveType.Cube, new Vector3(-0.3f, 1.12f, 0f), new Vector3(2.3f, 0.55f, 1.65f), Quaternion.identity, M.black);
            foreach (float z in new[] { -0.6f, 0.6f })
            {
                Part(b, PrimitiveType.Cube, new Vector3(2.21f, 0.62f, z), new Vector3(0.04f, 0.14f, 0.35f), Quaternion.identity, M.headlight);
                Part(b, PrimitiveType.Cube, new Vector3(-2.21f, 0.64f, z), new Vector3(0.04f, 0.12f, 0.4f), Quaternion.identity, M.taillight);
                foreach (float x in new[] { -1.4f, 1.4f })
                    Part(b, PrimitiveType.Cylinder, new Vector3(x, 0.34f, z * 1.5f), new Vector3(0.66f, 0.12f, 0.66f), Quaternion.Euler(90f, 0f, 0f), M.black);
            }
        })).ToArray();
        var traffic = new GameObject("Circulation").transform;
        traffic.SetParent(s, false);
        traffic.localPosition = new Vector3(0f, -0.15f, 0f);
        var rng = new System.Random(3);
        var cars = new List<Transform>();
        var speeds = new List<float>();
        float[] lanes = { RoadZ + 4.9f, RoadZ + 1.9f, RoadZ - 1.9f, RoadZ - 4.9f };
        for (int lane = 0; lane < 4; lane++)
        {
            float dir = lane < 2 ? -1f : 1f;
            for (int k = 0; k < 4; k++)
            {
                float x = -120f + k * 60f + (float)rng.NextDouble() * 25f;
                var car = Instance(traffic, "Car", protos[rng.Next(protos.Length)], new Vector3(x, 0f, lanes[lane]), dir > 0 ? 0f : 180f);
                car.transform.localPosition = new Vector3(x, 0f, lanes[lane]);
                cars.Add(car.transform);
                speeds.Add(dir * (9f + (float)rng.NextDouble() * 5f));
            }
        }
        var loop = traffic.gameObject.AddComponent<TrafficLoop>();
        loop.cars = cars.ToArray();
        loop.speeds = speeds.ToArray();
        loop.halfLength = 125f;
    }

    // ================================================================ palm trees

    private static void Palms(Transform p, Mats M)
    {
        var protos = new[] { PalmProto("Vegas_Palm_A", M, 1, 7f), PalmProto("Vegas_Palm_B", M, 2, 8.5f) };
        var spots = new List<Vector3>();
        foreach (float x in new[] { -15.5f, -12f, -4.5f, 4.5f, 12f })   // edge of the sidewalk (the totem is on the right)
            spots.Add(new Vector3(x, 0f, PlazaEndZ + 1.2f));
        foreach (float z in new[] { -12.5f, -16f, -19.5f })              // sides of the forecourt
        {
            spots.Add(new Vector3(-13.3f, 0f, z));
            spots.Add(new Vector3(13.3f, 0f, z));
        }
        for (float x = -88f; x <= 88f; x += 11f) spots.Add(new Vector3(x, 0f, RoadZ));    // central median
        var rng = new System.Random(11);
        for (int i = 0; i < spots.Count; i++)
        {
            var palm = Instance(p, "Palm", protos[i % 2], spots[i], (float)rng.NextDouble() * 360f);
            palm.transform.localScale = Vector3.one * (0.9f + (float)rng.NextDouble() * 0.25f);
            // light at the foot (like on the Strip): small recessed lamp
            if (Mathf.Abs(spots[i].z - RoadZ) > 0.1f)
            {
                var spot = D.Box(p, "Spot_Floor", spots[i] + new Vector3(0.45f, 0.02f, 0f), new Vector3(0.22f, 0.04f, 0.22f), M.lamp, false);
                spot.transform.SetParent(palm.transform, true);
            }
        }
    }

    private static Proto_ PalmProto(string name, Mats M, int seed, float height)
    {
        return Proto(name, b =>
        {
            var rng = new System.Random(seed);
            int segs = 8;
            float segLen = height / segs;
            Vector3 pos = Vector3.zero, dir = Vector3.up;
            Quaternion lean = Quaternion.Euler(2.6f, 0f, 0f);
            for (int i = 0; i < segs; i++)
            {
                float r = Mathf.Lerp(0.42f, 0.26f, i / (float)segs);
                Vector3 mid = pos + dir * segLen / 2f;
                Part(b, PrimitiveType.Cylinder, mid, new Vector3(r, segLen / 2f, r), Quaternion.FromToRotation(Vector3.up, dir), M.trunk);
                Part(b, PrimitiveType.Cylinder, pos + dir * segLen, new Vector3(r * 1.15f, 0.05f, r * 1.15f), Quaternion.FromToRotation(Vector3.up, dir), M.trunk);
                pos += dir * segLen;
                dir = lean * dir;
            }
            // crown of fronds: 11 drooping fronds, in 5 pieces each
            int fronds = 11;
            for (int f = 0; f < fronds; f++)
            {
                float az = f * 360f / fronds + (float)rng.NextDouble() * 12f;
                float pitch = 40f - (f % 3) * 12f;     // some higher
                Vector3 p0 = pos;
                float[] widths = { 0.35f, 0.62f, 0.66f, 0.5f, 0.26f };
                for (int k = 0; k < widths.Length; k++)
                {
                    float L = 0.62f;
                    var rot = Quaternion.Euler(0f, az, 0f) * Quaternion.Euler(-pitch, 0f, 0f);
                    Vector3 fwd = rot * Vector3.forward;
                    Part(b, PrimitiveType.Cube, p0 + fwd * L / 2f, new Vector3(widths[k], 0.025f, L), rot * Quaternion.Euler(0f, 0f, (k % 2 == 0 ? 8f : -8f)), M.leaf);
                    p0 += fwd * L * 0.95f;
                    pitch -= 22f;
                }
            }
            for (int i = 0; i < 4; i++)
                Part(b, PrimitiveType.Sphere, pos + Quaternion.Euler(0f, i * 90f + 45f, 0f) * new Vector3(0f, -0.25f, 0.25f), Vector3.one * 0.2f, Quaternion.identity, M.trunk);
        });
    }

    // ================================================================ tour d'hotel

    private static void Hotel(Transform h, Mats M)
    {
        EnsureTextMats(M, h);
        var tmp = new GameObject("tmp_hotel").transform;
        Building(tmp, new Vector3(0f, 0f, 26f), new Vector3(34f, 54f, 11f), 0f, M.hotelWindows, new Vector2(0.1f, 0.3f));
        Building(tmp, new Vector3(-24f, 0f, 19f), new Vector3(20f, 42f, 10f), 28f, M.hotelWindows, new Vector2(0.55f, 0.1f));
        Building(tmp, new Vector3(24f, 0f, 19f), new Vector3(20f, 42f, 10f), -28f, M.hotelWindows, new Vector2(0.35f, 0.6f));
        Combined(h, "Tours", tmp, "Vegas_Hotel");
        // glowing crown and name of the hotel
        D.Box(h, "Neon_Crown", new Vector3(0f, 54.6f, 20.4f), new Vector3(34.2f, 0.3f, 0.3f), M.neonGold, false);
        D.Box(h, "Neon_Crown2", new Vector3(0f, 52.8f, 20.4f), new Vector3(34.2f, 0.15f, 0.15f), M.neonPink, false);
        Sign(h, "Hotel_Name", "ROYAL", new Vector3(0f, 50f, 20.35f), Quaternion.identity, 55f, M.textGold, new Vector2(30f, 6f));
        foreach (var x in new[] { -16.5f, 16.5f })
            D.Box(h, "Aviation_Light", new Vector3(x, 55f, 26f), Vector3.one * 0.5f, M.neonRed, false);
    }

    // ================================================================ city on the horizon

    private static void Skyline(Transform s, Mats M)
    {
        var rng = new System.Random(5);
        var tmp = new GameObject("tmp_city").transform;
        var neonTmp = new GameObject("tmp_neons").transform;
        var neons = new[] { M.neonPink, M.neonBlue, M.neonGold, M.neonRed };
        int n = 0;
        for (int i = 0; i < 400 && n < 75; i++)
        {
            // ring from 55 to 160 m around the casino, not in line with the hotel tower
            float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
            float dist = 55f + (float)rng.NextDouble() * 105f;
            Vector3 p = new Vector3(Mathf.Sin(ang) * dist, 0f, Mathf.Cos(ang) * dist * 0.9f - 10f);
            if (p.z > 5f && Mathf.Abs(p.x) < 45f) continue;            // behind the hotel
            if (p.z < -20f && p.z > -46f) continue;                    // on the avenue
            float w = 10f + (float)rng.NextDouble() * 18f, d = 10f + (float)rng.NextDouble() * 14f;
            float hgt = 18f + (float)(rng.NextDouble() * rng.NextDouble()) * 110f;
            float yaw = (float)rng.NextDouble() * 360f;
            Building(tmp, p, new Vector3(w, hgt, d), yaw, M.windows, new Vector2((float)rng.NextDouble(), (float)rng.NextDouble()));
            if (rng.NextDouble() < 0.45)
            {
                var band = D.Box(neonTmp, "Neon", p + Vector3.up * (hgt - 1.2f), new Vector3(w + 0.3f, 0.5f, d + 0.3f), neons[rng.Next(neons.Length)], false);
                band.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            }
            n++;
        }
        Combined(s, "Buildings", tmp, "Vegas_City");
        Combined(s, "Roof_Neons", neonTmp, "Vegas_City_Neons");
    }

    // building box whose UVs follow the meters: the windows keep the same size on every building
    private static void Building(Transform parent, Vector3 basePos, Vector3 size, float yaw, Material m, Vector2 uvOffset)
    {
        var go = new GameObject("Building");
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(basePos, Quaternion.Euler(0f, yaw, 0f));
        go.AddComponent<MeshFilter>().sharedMesh = BoxUV(size, new Vector2(16f * 2.4f, 16f * 3.2f), uvOffset);
        go.AddComponent<MeshRenderer>().sharedMaterial = m;
    }

    private static Mesh BoxUV(Vector3 s, Vector2 tile, Vector2 off)
    {
        float hx = s.x / 2f, hz = s.z / 2f, h = s.y;
        var v = new List<Vector3>();
        var uv = new List<Vector2>();
        var t = new List<int>();
        void Face(Vector3 bl, Vector3 tl, Vector3 tr, Vector3 br, float width, bool roof)
        {
            int k = v.Count;
            v.AddRange(new[] { bl, tl, tr, br });
            if (roof) uv.AddRange(new[] { Vector2.one * 0.001f, Vector2.one * 0.001f, Vector2.one * 0.001f, Vector2.one * 0.001f });
            else
            {
                float u1 = width / tile.x, v1 = h / tile.y;
                uv.AddRange(new[] { off, off + new Vector2(0f, v1), off + new Vector2(u1, v1), off + new Vector2(u1, 0f) });
            }
            t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
        }
        Face(new Vector3(-hx, 0, -hz), new Vector3(-hx, h, -hz), new Vector3(hx, h, -hz), new Vector3(hx, 0, -hz), s.x, false);   // -Z
        Face(new Vector3(hx, 0, hz), new Vector3(hx, h, hz), new Vector3(-hx, h, hz), new Vector3(-hx, 0, hz), s.x, false);       // +Z
        Face(new Vector3(hx, 0, -hz), new Vector3(hx, h, -hz), new Vector3(hx, h, hz), new Vector3(hx, 0, hz), s.z, false);       // +X
        Face(new Vector3(-hx, 0, hz), new Vector3(-hx, h, hz), new Vector3(-hx, h, -hz), new Vector3(-hx, 0, -hz), s.z, false);   // -X
        Face(new Vector3(-hx, h, -hz), new Vector3(-hx, h, hz), new Vector3(hx, h, hz), new Vector3(hx, h, -hz), s.x, true);      // roof
        var m = new Mesh();
        m.SetVertices(v);
        m.SetUVs(0, uv);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    // ================================================================ access to the forecourt

    private static void Access(Transform root)
    {
        var limits = new GameObject("Outside_Limits").transform;
        limits.SetParent(root, false);
        // the casino door opens onto the forecourt
        var barrier = GameObject.Find("Door_Barrier");
        if (barrier != null) { Undo.RecordObject(barrier, "Open"); barrier.SetActive(false); }
        Wall(limits, "West_Limit", new Vector3(-FacadeHalfW, 1.5f, (FacadeZ + PlazaEndZ) / 2f), new Vector3(0.3f, 3f, FacadeZ - PlazaEndZ));
        Wall(limits, "East_Limit", new Vector3(FacadeHalfW, 1.5f, (FacadeZ + PlazaEndZ) / 2f), new Vector3(0.3f, 3f, FacadeZ - PlazaEndZ));
        Wall(limits, "Sidewalk_Limit", new Vector3(0f, 1.5f, PlazaEndZ + 0.2f), new Vector3(2f * FacadeHalfW, 3f, 0.3f));

        // teleportation possible on the forecourt (copy of an existing area)
        var template = Object.FindObjectsByType<TeleportInteractable>(FindObjectsInactive.Exclude).FirstOrDefault();
        var floor = GameObject.Find("Paving");
        var col = floor != null ? floor.GetComponent<Collider>() : null;
        if (template != null && col != null)
        {
            var copy = Object.Instantiate(template.gameObject, limits);
            copy.name = "Teleport_Forecourt";
            var surf = copy.GetComponent<ColliderSurface>();
            if (surf == null) surf = copy.AddComponent<ColliderSurface>();
            surf.InjectAllColliderSurface(col);
            copy.GetComponent<TeleportInteractable>().InjectSurface(surf);
        }
        else Debug.LogWarning("[Casino] No teleport area to copy: the forecourt can only be reached on foot.");

        // arriving outside, facing the casino
        var rig = Object.FindAnyObjectByType<OVRCameraRig>()?.gameObject;   // "Camera Rig" Building Block or old rig
        if (rig != null)
        {
            Undo.RecordObject(rig.transform, "Spawn");
            rig.transform.SetPositionAndRotation(new Vector3(0f, 0f, -21.5f), Quaternion.identity);
        }
    }

    private static void Wall(Transform parent, string name, Vector3 pos, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.AddComponent<BoxCollider>().size = size;
    }

    // ================================================================ lights and bulbs

    private static void UpLight(Transform parent, string name, Vector3 pos, Vector3 target, Color c, float range, float angle, float intensity)
    {
        var l = new GameObject(name).AddComponent<Light>();
        l.transform.SetParent(parent, false);
        l.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(target - pos));
        l.type = LightType.Spot; l.range = range; l.spotAngle = angle; l.intensity = intensity; l.color = c; l.shadows = LightShadows.None;
        D.Box(parent, name + "_Case", pos - Vector3.up * 0.08f, new Vector3(0.3f, 0.16f, 0.3f), D.Mat("Dark_Metal", new Color(0.08f, 0.08f, 0.09f), 0.8f, 0.5f), false);
    }

    private static Renderer Bulb(Transform parent, Vector3 pos, float size, Material m)
    {
        var go = new GameObject("Bulb");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.localScale = Vector3.one * size;
        go.AddComponent<MeshFilter>().sharedMesh = bulbMesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = ShadowCastingMode.Off;
        return r;
    }

    private static void BulbLine(Transform parent, Vector3 a, Vector3 b, float spacing, float size, Material m, List<Renderer> list)
    {
        int n = Mathf.Max(1, Mathf.RoundToInt(Vector3.Distance(a, b) / spacing));
        for (int i = 0; i <= n; i++) list.Add(Bulb(parent, Vector3.Lerp(a, b, i / (float)n), size, m));
    }

    private static void Chaser(GameObject host, List<Renderer> bulbs, Mats M, int pattern, float speed, bool twinkle)
    {
        var c = host.AddComponent<NeonChaser>();
        c.bulbs = bulbs.ToArray();
        c.onMaterial = M.bulbOn;
        c.offMaterial = M.bulbOff;
        c.pattern = pattern;
        c.speed = speed;
        c.twinkle = twinkle;
    }

    // ================================================================ merged models (VR performance)

    private class Proto_ { public Mesh mesh; public Material[] mats; }

    private static void Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Quaternion rot, Material m)
    {
        var go = GameObject.CreatePrimitive(type);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = m;
    }

    // builds a model with primitives then merges it into a single mesh (one sub-mesh per material)
    private static Proto_ Proto(string name, System.Action<Transform> build)
    {
        var tmp = new GameObject("tmp_" + name).transform;
        build(tmp);
        var p = Merge(tmp, name);
        Object.DestroyImmediate(tmp.gameObject);
        return p;
    }

    private static Proto_ Merge(Transform tmp, string name)
    {
        var groups = new Dictionary<Material, List<CombineInstance>>();
        foreach (var mf in tmp.GetComponentsInChildren<MeshFilter>())
        {
            var mat = mf.GetComponent<MeshRenderer>().sharedMaterial;
            if (!groups.TryGetValue(mat, out var list)) groups[mat] = list = new List<CombineInstance>();
            list.Add(new CombineInstance { mesh = mf.sharedMesh, transform = tmp.worldToLocalMatrix * mf.transform.localToWorldMatrix });
        }
        var subs = new List<CombineInstance>();
        foreach (var kv in groups)
        {
            var part = new Mesh { indexFormat = IndexFormat.UInt32 };
            part.CombineMeshes(kv.Value.ToArray(), true, true);
            subs.Add(new CombineInstance { mesh = part, transform = Matrix4x4.identity });
        }
        var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
        mesh.CombineMeshes(subs.ToArray(), false, false);
        mesh.RecalculateBounds();
        string path = MeshDir + "/" + name + ".asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        return new Proto_ { mesh = mesh, mats = groups.Keys.ToArray() };
    }

    // merges a whole temporary group (already placed in world coordinates) into a single object
    private static GameObject Combined(Transform parent, string name, Transform tmp, string meshName)
    {
        tmp.position = Vector3.zero;
        var p = Merge(tmp, meshName);
        Object.DestroyImmediate(tmp.gameObject);
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = Vector3.zero;
        go.AddComponent<MeshFilter>().sharedMesh = p.mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = p.mats;
        return go;
    }

    private static GameObject Instance(Transform parent, string name, Proto_ p, Vector3 pos, float yaw)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        go.AddComponent<MeshFilter>().sharedMesh = p.mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = p.mats;
        return go;
    }

    private static GameObject MeshObj(Transform parent, string name, Mesh mesh, Material m)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = m;
        return go;
    }

    // surface of revolution (profile from the outside to the inside)
    private static Mesh Lathe(string name, Vector2[] profile, int seg = 48)
    {
        var v = new List<Vector3>();
        var tris = new List<int>();
        for (int k = 0; k + 1 < profile.Length; k++)
        {
            int start = v.Count;
            for (int j = 0; j <= seg; j++)
            {
                float a = 2f * Mathf.PI * j / seg;
                var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                v.Add(dir * profile[k].x + Vector3.up * profile[k].y);
                v.Add(dir * profile[k + 1].x + Vector3.up * profile[k + 1].y);
            }
            for (int j = 0; j < seg; j++)
            {
                int a0 = start + 2 * j, a1 = a0 + 1, b0 = a0 + 2, b1 = a0 + 3;
                tris.AddRange(new[] { a0, b0, b1, a0, b1, a1 });
            }
        }
        var m = new Mesh { name = name };
        m.SetVertices(v);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        string path = MeshDir + "/" + name + ".asset";
        // Update the existing asset in place: deleting and re-creating it (as before) broke every object already
        // using it, e.g. the west fountain lost its pool and LED ring when the east one was built.
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
        {
            existing.Clear();
            existing.SetVertices(v);
            existing.SetTriangles(tris, 0);
            existing.RecalculateNormals();
            existing.RecalculateBounds();
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(m);
            return existing;
        }
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // small low-resolution sphere for the bulbs (hundreds of them: few triangles needed)
    private static Mesh BulbMesh()
    {
        const string path = MeshDir + "/Vegas_Bulb.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null) return existing;
        var v = new List<Vector3>();
        var t = new List<int>();
        const int lat = 5, lon = 8;
        for (int i = 0; i <= lat; i++)
            for (int j = 0; j <= lon; j++)
            {
                float th = Mathf.PI * i / lat, ph = 2f * Mathf.PI * j / lon;
                v.Add(0.5f * new Vector3(Mathf.Sin(th) * Mathf.Sin(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Cos(ph)));
            }
        for (int i = 0; i < lat; i++)
            for (int j = 0; j < lon; j++)
            {
                int a = i * (lon + 1) + j, b = a + lon + 1;
                t.AddRange(new[] { a, a + 1, b + 1, a, b + 1, b });
            }
        var m = new Mesh { name = "Vegas_Bulb" };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // ================================================================ generated textures

    private static Texture2D SaveTexture(Texture2D tex, string name, TextureWrapMode wrap, bool mips)
    {
        string path = TexDir + "/" + name + ".png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.wrapMode = wrap;
        imp.mipmapEnabled = mips;
        imp.maxTextureSize = 2048;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // 16 x 16 windows, about half of them lit (varied warm tints), the rest dark
    private static Texture2D WindowTexture()
    {
        const int N = 16, C = 32, S = N * C;
        var px = new Color32[S * S];
        var rng = new System.Random(21);
        var wall = new Color32(5, 5, 7, 255);
        for (int i = 0; i < px.Length; i++) px[i] = wall;
        Color[] lit = { new Color(1f, 0.85f, 0.6f), new Color(1f, 0.75f, 0.45f), new Color(0.95f, 0.92f, 0.8f), new Color(0.7f, 0.8f, 1f) };
        for (int cy = 0; cy < N; cy++)
            for (int cx = 0; cx < N; cx++)
            {
                bool on = rng.NextDouble() < 0.5;
                Color c = on ? lit[rng.Next(lit.Length)] * (0.6f + 0.4f * (float)rng.NextDouble()) : new Color(0.05f, 0.06f, 0.09f);
                var c32 = (Color32)c;
                for (int y = 7; y < 26; y++)
                    for (int x = 5; x < 27; x++)
                        px[(cy * C + y) * S + cx * C + x] = c32;
            }
        var tex = new Texture2D(S, S, TextureFormat.RGB24, true);
        tex.SetPixels32(px);
        return SaveTexture(tex, "Vegas_Windows", TextureWrapMode.Repeat, true);
    }

    // light and dark marble tiles in a checkerboard, thin joints
    private static Texture2D PavingTexture()
    {
        const int S = 256;
        var px = new Color32[S * S];
        var rng = new System.Random(4);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                bool dark = ((x / 128) + (y / 128)) % 2 == 1;
                float n = (float)rng.NextDouble() * 0.04f;
                float veins = Mathf.Abs(Mathf.Sin((x * 0.05f + y * 0.11f) + Mathf.Sin(y * 0.07f) * 2f)) < 0.04f ? -0.08f : 0f;
                Color c = dark ? new Color(0.20f, 0.17f, 0.16f) : new Color(0.62f, 0.57f, 0.50f);
                c += new Color(n + veins, n + veins, n + veins);
                if (x % 128 < 2 || y % 128 < 2) c = new Color(0.12f, 0.1f, 0.08f);
                px[y * S + x] = (Color32)c;
            }
        var tex = new Texture2D(S, S, TextureFormat.RGB24, true);
        tex.SetPixels32(px);
        return SaveTexture(tex, "Forecourt_Paving", TextureWrapMode.Repeat, true);
    }
}
