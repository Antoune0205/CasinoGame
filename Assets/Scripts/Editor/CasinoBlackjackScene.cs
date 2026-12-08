using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Menu "Casino/7" : installe dans MainScene, a la place de l'ancienne table de blackjack,
// une vraie table en demi-lune avec un croupier qui distribue (BlackjackTableGame).
// PLAY assoit le joueur a cette table, LEAVE le releve juste devant : tout se passe au meme endroit du casino.
// Relancable : la table est reconstruite, l'ancienne reste simplement desactivee.
public static class CasinoBlackjackScene
{
    private const string MainPath = "Assets/Scenes/MainScene.unity";
    private const string OldScenePath = "Assets/Scenes/BlackjackTable.unity";   // ancienne scene separee (supprimee)
    private const string RootName = "Table_Blackjack_Croupier";
    private const string MeshDir = "Assets/Casino/Meshes";
    private const string AnimDir = "Assets/Casino/Animations";
    private const string Pack = "Assets/ithappy/Casino_Free/";
    private const string DealerPrefab = Pack + "Prefabs/Ready_Characters/31_Cashier.prefab";
    private const string IdleClip = Pack + "Animations/Adult/Adult_Security_Idle_1.anim";
    private const string CardsMat = Pack + "Materials/Cards.mat";
    private const string Chime = Pack + "Sound/Callum Donaldson - Casino Tones - Win Bonus Chimes.wav";

    private const float R = 0.85f;   // rayon de la table en demi-lune (m)

    [MenuItem("Casino/7 - Installer la table de blackjack avec croupier", false, 7)]
    public static void Install()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.OpenScene(MainPath, OpenSceneMode.Single);

        var crit = GameObject.Find("Casino_Criteres");
        Transform oldTable = crit != null ? crit.transform.Find("Table_Blackjack") : null;
        if (oldTable == null) { EditorUtility.DisplayDialog("Casino", "Table_Blackjack introuvable dans Casino_Criteres.", "OK"); return; }

        var previous = GameObject.Find(RootName);
        if (previous != null) Object.DestroyImmediate(previous);

        // -- la nouvelle table est construite a l'origine puis posee a la place de l'ancienne
        Vector3 at = oldTable.position;
        Quaternion rot = Quaternion.Euler(0f, oldTable.eulerAngles.y, 0f);
        var game = BuildTable(out Transform root, out float H);
        root.SetPositionAndRotation(at, rot);

        HideOldTable(crit.transform, oldTable);
        MoveCriteriaProps(crit.transform, root, H);

        // -- l'ancienne scene separee n'est plus utilisee
        var list = EditorBuildSettings.scenes.Where(s => s.path != OldScenePath).ToList();
        if (!list.Any(s => s.path == MainPath)) list.Insert(0, new EditorBuildSettingsScene(MainPath, true));
        EditorBuildSettings.scenes = list.ToArray();
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(OldScenePath) != null) AssetDatabase.DeleteAsset(OldScenePath);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = root.gameObject;
        Debug.Log("[Casino] Table de blackjack avec croupier installee dans MainScene (" + at + ").");
        EditorUtility.DisplayDialog("Casino",
            "C'est pret !\n\nLa table avec le croupier remplace l'ancienne table de blackjack.\n" +
            "Lance Play, va a la table et appuie sur PLAY : tu t'assois et le tutoriel commence.", "OK");
    }

    // Desactive (sans supprimer) l'ancienne table et son decor qui genent la nouvelle.
    private static void HideOldTable(Transform crit, Transform oldTable)
    {
        var hide = new List<GameObject> { oldTable.gameObject };
        var oldGame = crit.Find("Jeu_Blackjack");
        if (oldGame != null) hide.Add(oldGame.gameObject);
        var zone = GameObject.Find("Zone_Blackjack");
        if (zone != null)
            foreach (Transform c in zone.transform)
                if (c.name == "Bordure_Table" || c.name == "Tabouret" || c.name.StartsWith("Card_")) hide.Add(c.gameObject);
        foreach (var go in hide)
        {
            Undo.RecordObject(go, "Hide");
            go.SetActive(false);
        }
        Debug.Log("[Casino] Desactives : " + string.Join(", ", hide.Select(g => g.name)));
    }

    // Les jetons attrapables et le bouton JETON (criteres du projet) passent sur la nouvelle table.
    private static void MoveCriteriaProps(Transform crit, Transform root, float H)
    {
        var chips = crit.Find("Jetons");
        if (chips != null)
        {
            int i = 0;
            foreach (Transform c in chips)
            {
                Undo.RecordObject(c, "Move");
                c.position = root.TransformPoint(new Vector3(0.36f + 0.055f * i, H + 0.02f, -0.4f));
                i++;
            }
        }
        var btn = crit.Find("Bouton_Distribuer");
        if (btn != null)
        {
            Undo.RecordObject(btn, "Move");
            btn.position = root.TransformPoint(new Vector3(0.6f, H + 0.06f, -0.3f));   // meme orientation qu'avant
        }
        var spawn = crit.Find("PointApparition_Jeton");
        if (spawn != null) { Undo.RecordObject(spawn, "Move"); spawn.position = root.TransformPoint(new Vector3(0.5f, H + 0.15f, -0.3f)); }
    }

    // ================================================================ table, croupier, boutons
    // Construite a l'origine (repere local de la table) : bord droit cote croupier en z = 0, joueur cote -Z.

    private static BlackjackTableGame BuildTable(out Transform root, out float H)
    {
        root = new GameObject(RootName).transform;

        // -- croupier d'abord : la hauteur de table s'adapte a sa taille
        var dealerGo = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(DealerPrefab));
        dealerGo.name = "Croupier";
        dealerGo.transform.SetPositionAndRotation(new Vector3(0f, 0f, 0.3f), Quaternion.Euler(0f, 180f, 0f));
        var anim = dealerGo.GetComponentInChildren<Animator>();
        var hips = anim != null ? anim.GetBoneTransform(HumanBodyBones.Hips) : null;
        H = hips != null ? Mathf.Clamp(hips.position.y * 0.93f, 0.72f, 0.95f) : 0.9f;
        CasinoDealerFace.Apply(dealerGo, anim);   // tete avec la photo (Assets/Casino/Textures/Croupier_Photo.png)

        var felt = CasinoDecor.Mat("Feutre_Vert", new Color(0.02f, 0.28f, 0.14f), 0f, 0.05f);
        var leather = CasinoDecor.Mat("Cuir_Noir", new Color(0.03f, 0.025f, 0.025f), 0f, 0.6f);
        var wood = CasinoDecor.Mat("Bois_Fonce", new Color(0.22f, 0.11f, 0.05f), 0f, 0.55f);
        var gold = CasinoDecor.Mat("Or_Brillant", new Color(0.85f, 0.65f, 0.25f), 1f, 0.7f);
        var black = CasinoDecor.Mat("Noir_Brillant", new Color(0.03f, 0.03f, 0.03f), 0.2f, 0.85f);
        var white = CasinoDecor.Mat("Blanc", Color.white, 0f, 0.3f);
        var red = CasinoDecor.Mat("Cuir_Rouge", new Color(0.5f, 0.05f, 0.05f), 0f, 0.5f);

        // -- meubles
        MeshObj(root, "Feutre", FeltMesh(H), felt, true);
        MeshObj(root, "Caisson", BodyMesh(H), wood, true);
        MeshObj(root, "Boudin_Cuir", RailMesh(H), leather, true);
        CasinoDecor.Prim(root, PrimitiveType.Cylinder, "Pied", new Vector3(0f, (H - 0.13f) / 2f, -0.3f), new Vector3(0.22f, (H - 0.13f) / 2f, 0.22f), black);
        CasinoDecor.Prim(root, PrimitiveType.Cylinder, "Socle", new Vector3(0f, 0.015f, -0.3f), new Vector3(0.7f, 0.015f, 0.7f), black);
        MeshObj(root, "Cercle_Mise", RingMesh("BJ_Cercle_Mise", 0.055f, 0.062f), gold, false).transform.position = new Vector3(0f, H + 0.0006f, -0.58f);
        MeshObj(root, "Ligne_Deco", ArcLineMesh("BJ_Ligne", 0.50f, 0.507f), gold, false).transform.position = new Vector3(0f, H + 0.0006f, 0f);
        FeltText(root, "BLACKJACK PAYS 3 TO 2", new Vector3(0f, H + 0.001f, -0.36f), 0.32f);
        FeltText(root, "Dealer must draw to 16 and stand on all 17s", new Vector3(0f, H + 0.001f, -0.40f), 0.16f);

        // -- sabot (a gauche du croupier = a droite du joueur), defausse, plateau a jetons
        Vector3 handoff = new Vector3(0.08f, H + 0.006f, -0.2f);
        Vector3 shoePos = new Vector3(0.42f, H, -0.1f);
        Vector3 shoeDir = handoff - shoePos; shoeDir.y = 0f; shoeDir.Normalize();
        var shoe = new GameObject("Sabot").transform;
        shoe.SetParent(root, false);
        shoe.SetPositionAndRotation(shoePos, Quaternion.LookRotation(shoeDir));
        Child(shoe, PrimitiveType.Cube, "Corps", new Vector3(0f, 0.04f, 0f), new Vector3(0.11f, 0.08f, 0.2f), black);
        Child(shoe, PrimitiveType.Cube, "Cartes", new Vector3(0f, 0.065f, -0.01f), new Vector3(0.066f, 0.04f, 0.17f), white);
        Child(shoe, PrimitiveType.Cube, "Face_Rouge", new Vector3(0f, 0.03f, 0.1f), new Vector3(0.1f, 0.05f, 0.01f), red);

        var tray = new GameObject("Defausse").transform;
        tray.SetParent(root, false);
        tray.position = new Vector3(-0.42f, H, -0.1f);
        Child(tray, PrimitiveType.Cube, "Bac", new Vector3(0f, 0.03f, 0f), new Vector3(0.1f, 0.06f, 0.13f), black);

        CasinoDecor.Box(root, "Plateau_Jetons", new Vector3(0f, H + 0.012f, -0.07f), new Vector3(0.48f, 0.024f, 0.12f), black);
        var chipMats = new[]
        {
            AssetDatabase.LoadAssetAtPath<Material>("Assets/Casino/Materials/Jeton_Rouge.mat"),
            AssetDatabase.LoadAssetAtPath<Material>("Assets/Casino/Materials/Jeton_Bleu.mat"),
            AssetDatabase.LoadAssetAtPath<Material>("Assets/Casino/Materials/Jeton_Vert.mat"),
            AssetDatabase.LoadAssetAtPath<Material>("Assets/Casino/Materials/Jeton_Noir.mat"),
        };
        for (int i = 0; i < 8; i++)
        {
            var stack = CasinoDecor.Prim(root, PrimitiveType.Cylinder, "Pile_" + i,
                new Vector3(-0.19f + i * 0.054f, H + 0.049f, -0.07f), new Vector3(0.039f, 0.025f, 0.039f), chipMats[i % 4] ?? black);
            Object.DestroyImmediate(stack.GetComponent<Collider>());
        }

        // -- tabourets : celui du joueur au centre, deux places libres
        var stools = CasinoDecor.Group(root, "Tabourets");
        foreach (float a in new[] { 0f, -48f, 48f })
        {
            float rad = a * Mathf.Deg2Rad, d = R + 0.3f;
            CasinoDecor.Stool(stools, new Vector3(Mathf.Sin(rad) * d, 0f, -Mathf.Cos(rad) * d), black, red, 0.62f);
        }

        // -- panneau d'information (messages + tutoriel), pose sur la table a gauche du joueur
        Vector3 eyes = new Vector3(0f, H + 0.47f, -R - 0.22f);
        var panel = new GameObject("Panneau_Info").transform;
        panel.SetParent(root, false);
        Vector3 panelPos = new Vector3(-0.40f, H + 0.13f, -0.5f);
        panel.SetPositionAndRotation(panelPos, Quaternion.LookRotation(panelPos - eyes));
        Child(panel, PrimitiveType.Cube, "Fond", new Vector3(0f, 0f, 0.008f), new Vector3(0.38f, 0.23f, 0.01f), black);
        Child(panel, PrimitiveType.Cube, "Liseret", new Vector3(0f, 0f, 0.014f), new Vector3(0.392f, 0.242f, 0.004f), gold);
        var pole = CasinoDecor.Prim(root, PrimitiveType.Cylinder, "Pied_Panneau", new Vector3(panelPos.x, H + 0.03f, panelPos.z + 0.02f), new Vector3(0.015f, 0.03f, 0.015f), gold);
        Object.DestroyImmediate(pole.GetComponent<Collider>());
        var info = MakeScreen(panel, "Texte", Vector3.zero, new Vector2(0.35f, 0.21f), 0.3f);

        // -- croupier
        dealerGo.transform.SetParent(root, true);
        BlackjackDealer dealer = null;
        if (anim != null)
        {
            dealer = anim.gameObject.AddComponent<BlackjackDealer>();
            anim.runtimeAnimatorController = DealerController();
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            dealer.rightRest = Marker(root, "Main_Droite_Repos", new Vector3(-0.17f, H + 0.035f, -0.1f), Quaternion.identity);
            dealer.leftRest = Marker(root, "Main_Gauche_Repos", new Vector3(0.22f, H + 0.035f, -0.1f), Quaternion.identity);
        }

        // -- le jeu
        var gameGo = new GameObject("Jeu_Blackjack_Croupier");
        gameGo.transform.SetParent(root, false);
        var game = gameGo.AddComponent<BlackjackTableGame>();
        var g = gameGo.transform;
        game.dealer = dealer;
        game.cardMaterial = AssetDatabase.LoadAssetAtPath<Material>(CardsMat);
        game.shoeExit = Marker(g, "Sortie_Sabot", shoePos + shoeDir * 0.12f + Vector3.up * 0.006f, Quaternion.LookRotation(shoeDir));
        game.handoff = Marker(g, "Passage_Main", handoff, Quaternion.identity);
        game.playerSpot = Marker(g, "Cartes_Joueur", new Vector3(-0.03f, H + 0.0012f, -0.46f), Quaternion.identity);
        game.dealerSpot = Marker(g, "Cartes_Croupier", new Vector3(-0.03f, H + 0.0012f, -0.24f), Quaternion.identity);
        game.discard = Marker(g, "Defausse_Haut", new Vector3(-0.42f, H + 0.065f, -0.1f), Quaternion.identity);
        game.betCircle = Marker(g, "Mise", new Vector3(0f, H + 0.001f, -0.58f), Quaternion.identity);
        game.playerChips = Marker(g, "Jetons_Joueur", new Vector3(0.22f, H + 0.001f, -0.62f), Quaternion.identity);
        game.chipTray = Marker(g, "Jetons_Croupier", new Vector3(0.12f, H + 0.026f, -0.07f), Quaternion.identity);
        game.chipMaterials = chipMats;
        game.seatEyes = Marker(g, "Yeux_Assis", eyes, Quaternion.Euler(20f, 0f, 0f));
        game.standSpot = Marker(g, "Debout_Devant_Table", new Vector3(0f, 0f, -R - 0.5f), Quaternion.identity);
        game.screen = info;
        game.winClip = AssetDatabase.LoadAssetAtPath<AudioClip>(Chime);
        game.highlightMaterial = CasinoDecor.Emissive("Surbrillance_Jaune", new Color(1f, 0.8f, 0.1f), 3f);
        game.playerTotal = Badge(g, "Badge_Joueur", new Vector3(-0.17f, H + 0.07f, -0.47f), black);
        game.dealerTotal = Badge(g, "Badge_Croupier", new Vector3(-0.17f, H + 0.07f, -0.25f), black);

        // la source audio se deplace vers chaque bruit : sur son propre objet, pas sur le jeu
        var sfx = new GameObject("Sons").AddComponent<AudioSource>();
        sfx.transform.SetParent(root, false);
        sfx.playOnAwake = false;
        sfx.spatialBlend = 0.8f;
        sfx.minDistance = 0.6f;
        sfx.maxDistance = 6f;
        game.sfx = sfx;

        // -- 6 boutons poke dont le role change (PLAY, BET, +25, DEAL, HIT ...), centres par le jeu
        var row = new GameObject("Boutons").transform;
        row.SetParent(root, false);
        row.localPosition = new Vector3(0f, H + 0.03f, -0.71f);
        UnityEngine.Events.UnityAction[] calls = { game.Slot0, game.Slot1, game.Slot2, game.Slot3, game.Slot4, game.Slot5 };
        game.slots = new GameObject[calls.Length];
        for (int i = 0; i < calls.Length; i++)
        {
            game.slots[i] = SlotButton(row, "Bouton_" + i, row.TransformPoint(new Vector3((i - 2.5f) * game.slotSpacing, 0f, 0f)), calls[i], game.slotSpacing * 0.85f);
        }

        return game;
    }

    // Bouton poke a la bonne taille : le prefab de Meta fait ~3 m de large, on le ramene a "width"
    // (comme le menu "Taille des boutons"), avec la zone de rayon pour l'actionner de loin.
    internal static GameObject SlotButton(Transform row, string name, Vector3 pos, UnityEngine.Events.UnityAction call, float width)
    {
        var b = CasinoGames.PokeButton(row, name, pos, Quaternion.Euler(45f, 0f, 0f), "-", call);
        if (b == null) return null;
        var panel = b.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "ButtonPanel");
        var rends = panel != null ? new[] { panel } : b.GetComponentsInChildren<Renderer>(true);
        if (rends.Length > 0)
        {
            Bounds bb = rends[0].bounds;
            foreach (var r in rends) bb.Encapsulate(r.bounds);
            float w = Mathf.Max(bb.size.x, bb.size.z);
            if (w > 0.001f) b.transform.localScale *= width / w;
        }
        CasinoFix3.AddRay(b, call);
        return b;
    }

    // petit panneau sombre avec un gros chiffre, tourne vers le joueur par le jeu
    internal static TextMeshPro Badge(Transform parent, string name, Vector3 pos, Material back)
    {
        var badge = new GameObject(name).transform;
        badge.SetParent(parent, false);
        badge.position = pos;
        Child(badge, PrimitiveType.Cube, "Fond", new Vector3(0f, 0f, 0.004f), new Vector3(0.16f, 0.07f, 0.004f), back);
        var tmp = CasinoGames.MakeText(badge, "Total", "", pos, Quaternion.identity, 0.6f, new Color(1f, 0.85f, 0.3f), new Vector2(0.155f, 0.065f));
        tmp.enableAutoSizing = true;
        tmp.fontSizeMax = 0.6f;
        tmp.fontSizeMin = 0.25f;
        foreach (var c in badge.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        return tmp;
    }

    internal static RuntimeAnimatorController DealerController()
    {
        if (!AssetDatabase.IsValidFolder(AnimDir)) AssetDatabase.CreateFolder("Assets/Casino", "Animations");
        string path = AnimDir + "/Croupier.controller";
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if (ctrl == null)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(IdleClip);
            ctrl = clip != null ? AnimatorController.CreateAnimatorControllerAtPathWithClip(path, clip) : AnimatorController.CreateAnimatorControllerAtPath(path);
        }
        var layers = ctrl.layers;
        layers[0].iKPass = true;   // indispensable pour que OnAnimatorIK soit appele
        ctrl.layers = layers;
        EditorUtility.SetDirty(ctrl);
        return ctrl;
    }

    // ================================================================ petits outils

    internal static Transform Marker(Transform parent, string name, Vector3 pos, Quaternion rot)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.SetPositionAndRotation(pos, rot);
        return t;
    }

    internal static GameObject Child(Transform parent, PrimitiveType type, string name, Vector3 localPos, Vector3 scale, Material m)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = m;
        return go;
    }

    internal static TextMeshPro MakeScreen(Transform parent, string name, Vector3 localPos, Vector2 rect, float size)
    {
        var tmp = CasinoGames.MakeText(parent, name, "BLACKJACK", parent.TransformPoint(localPos), parent.rotation, size, Color.white, rect);
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontStyle = FontStyles.Normal;
        tmp.richText = true;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMax = size;
        tmp.fontSizeMin = size * 0.25f;
        return tmp;
    }

    // texte imprime sur le feutre
    internal static void FeltText(Transform parent, string text, Vector3 pos, float size)
    {
        var tmp = CasinoGames.MakeText(parent, "Feutre_Texte", text, pos, Quaternion.Euler(90f, 0f, 0f), size, new Color(0.95f, 0.78f, 0.35f), new Vector2(0.9f, 0.05f));
        tmp.fontStyle = FontStyles.Bold;
    }

    internal static GameObject MeshObj(Transform parent, string name, Mesh mesh, Material m, bool collider)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = m;
        if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
        return go;
    }

    internal static Mesh SaveMesh(Mesh m)
    {
        if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder("Assets/Casino", "Meshes");
        string path = MeshDir + "/" + m.name + ".asset";
        AssetDatabase.DeleteAsset(path);
        m.RecalculateBounds();
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // ================================================================ maillages de la table en demi-lune
    // Repere : bord droit (cote croupier) le long de X en z = 0, arrondi cote joueur (z < 0).

    private const int Seg = 64;

    private static Vector3 Arc(float t, float radius, float y)   // t = 0..1 de gauche (-X) a droite (+X) en passant par le joueur
    {
        float a = Mathf.PI + t * Mathf.PI;
        return new Vector3(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius);
    }

    private static Mesh FeltMesh(float H)
    {
        var v = new List<Vector3> { new Vector3(0f, H, 0f) };
        var uv = new List<Vector2> { new Vector2(0.5f, 1f) };
        var tri = new List<int>();
        for (int i = 0; i <= Seg; i++)
        {
            var p = Arc((float)i / Seg, R, H);
            v.Add(p);
            uv.Add(new Vector2(p.x / (2f * R) + 0.5f, p.z / R + 1f));
            if (i > 0) tri.AddRange(new[] { 0, i + 1, i });
        }
        var m = new Mesh { name = "BJ_Feutre" };
        m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateNormals();
        return SaveMesh(m);
    }

    private static Mesh BodyMesh(float H)
    {
        float top = H - 0.002f, bot = H - 0.13f;
        var v = new List<Vector3>(); var tri = new List<int>();
        // tour (vers l'exterieur)
        for (int i = 0; i <= Seg; i++)
        {
            float t = (float)i / Seg;
            v.Add(Arc(t, R, bot)); v.Add(Arc(t, R, top));
            if (i > 0)
            {
                int a = (i - 1) * 2, b = i * 2;   // a=bas i-1, a+1=haut i-1, b=bas i, b+1=haut i
                tri.AddRange(new[] { a, b + 1, b, a, a + 1, b + 1 });
            }
        }
        // dessous (vers le bas)
        int c = v.Count; v.Add(new Vector3(0f, bot, 0f));
        for (int i = 0; i <= Seg; i++) { v.Add(Arc((float)i / Seg, R, bot)); if (i > 0) tri.AddRange(new[] { c, c + i, c + i + 1 }); }
        // dos plat (vers le croupier, +Z)
        int d = v.Count;
        v.Add(new Vector3(-R, bot, 0f)); v.Add(new Vector3(R, bot, 0f)); v.Add(new Vector3(R, top, 0f)); v.Add(new Vector3(-R, top, 0f));
        tri.AddRange(new[] { d + 1, d + 2, d + 3, d + 1, d + 3, d });
        var m = new Mesh { name = "BJ_Caisson" };
        m.SetVertices(v); m.SetTriangles(tri, 0); m.RecalculateNormals();
        return SaveMesh(m);
    }

    // boudin de cuir : tube qui suit l'arrondi
    private static Mesh RailMesh(float H)
    {
        const int ring = 16; const float tube = 0.045f;
        float yc = H + 0.012f;
        var v = new List<Vector3>(); var n = new List<Vector3>(); var tri = new List<int>();
        for (int i = 0; i <= Seg; i++)
        {
            float t = (float)i / Seg;
            Vector3 c = Arc(t, R, yc);
            Vector3 radial = new Vector3(c.x, 0f, c.z).normalized;
            for (int j = 0; j <= ring; j++)
            {
                float phi = (float)j / ring * Mathf.PI * 2f;
                Vector3 dir = Mathf.Cos(phi) * radial + Mathf.Sin(phi) * Vector3.up;
                v.Add(c + dir * tube); n.Add(dir);
                if (i > 0 && j > 0)
                {
                    int a = (i - 1) * (ring + 1) + (j - 1), b = i * (ring + 1) + (j - 1);
                    int a1 = a + 1, b1 = b + 1;
                    tri.AddRange(new[] { a, b1, b, a, a1, b1 });
                }
            }
        }
        var m = new Mesh { name = "BJ_Boudin" };
        m.SetVertices(v); m.SetNormals(n); m.SetTriangles(tri, 0);
        return SaveMesh(m);
    }

    private static Mesh RingMesh(string name, float r1, float r2)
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
        return SaveMesh(m);
    }

    // fine ligne doree en arc (decor du feutre)
    private static Mesh ArcLineMesh(string name, float r1, float r2)
    {
        var v = new List<Vector3>(); var tri = new List<int>();
        for (int i = 0; i <= Seg; i++)
        {
            float t = 0.12f + 0.76f * i / Seg;
            v.Add(Arc(t, r1, 0f)); v.Add(Arc(t, r2, 0f));
            if (i > 0)
            {
                int i0 = (i - 1) * 2, o0 = i0 + 1, i1 = i * 2, o1 = i1 + 1;
                tri.AddRange(new[] { i0, o1, o0, i0, i1, o1 });
            }
        }
        var m = new Mesh { name = name };
        m.SetVertices(v); m.SetTriangles(tri, 0); m.RecalculateNormals();
        return SaveMesh(m);
    }
}
