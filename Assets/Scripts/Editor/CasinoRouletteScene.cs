using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using UnityEditor.Events;
using B = CasinoBlackjackScene;

// Menu "Casino/10" : installe dans MainScene, a la place de l'ancienne table de roulette, une vraie table
// avec croupier, roue a cuvette, bille, tapis de mises et boutons a roles changeants (RouletteTableGame).
// Meme principe que la table de blackjack : PLAY assoit le joueur, LEAVE le releve devant la table.
// Relancable : la table est reconstruite, l'ancienne reste simplement desactivee.
public static class CasinoRouletteScene
{
    private const string MainPath = "Assets/Scenes/MainScene.unity";
    private const string RootName = "Table_Roulette_Croupier";
    private const string Pack = "Assets/ithappy/Casino_Free/";
    private const string DealerPrefab = Pack + "Prefabs/Ready_Characters/31_Cashier.prefab";
    private const string Chime = Pack + "Sound/Callum Donaldson - Casino Tones - Win Bonus Chimes.wav";
    private const string RollClip = "Assets/Casino/Audio/Roulette_Spin.wav";

    private const float HalfX = 1.25f, HalfZ = 0.48f;            // plateau 2.5 m x 0.96 m
    private static readonly Vector3 WheelAt = new Vector3(-0.8f, 0f, 0.02f);
    private const float SeatX = 0.25f;

    [MenuItem("Casino/10 - Installer la table de roulette avec croupier", false, 10)]
    public static void Install()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.OpenScene(MainPath, OpenSceneMode.Single);

        var zone = GameObject.Find("Zone_Roulette");
        Transform plateau = zone != null ? zone.transform.Find("Plateau_Roulette") : null;
        if (plateau == null) { EditorUtility.DisplayDialog("Casino", "Zone_Roulette / Plateau_Roulette introuvable dans MainScene.", "OK"); return; }

        var previous = GameObject.Find(RootName);
        if (previous != null) previous.name = RootName + "_Ancienne";

        Vector3 at = new Vector3(plateau.position.x, 0f, plateau.position.z);
        Quaternion rot = Quaternion.Euler(0f, plateau.eulerAngles.y, 0f);
        RouletteTableGame game;
        Transform root = null;
        float H;
        try
        {
            game = BuildTable(out root, out H);
        }
        catch (System.Exception e)
        {
            // echec : on enleve la table a moitie construite et on garde l'ancienne, rien n'est sauvegarde
            var partial = GameObject.Find(RootName);
            if (partial != null) Object.DestroyImmediate(partial);
            if (previous != null) previous.name = RootName;
            Debug.LogException(e);
            EditorUtility.DisplayDialog("Casino", "L'installation de la roulette a echoue (voir la Console). La scene n'a pas ete modifiee.", "OK");
            return;
        }
        if (previous != null) Object.DestroyImmediate(previous);
        root.SetPositionAndRotation(at, rot);

        // grand panneau suspendu existant : il affiche le dernier numero
        var res = zone.transform.Find("Resultat_Roulette");
        if (res != null && res.GetComponent<TextMeshPro>() != null)
        {
            game.board = res.GetComponent<TextMeshPro>();
            game.board.richText = true;
            game.board.text = "Place your bets";
        }

        HideOldTable(zone.transform);
        MoveGrabbableChips(zone.transform, root, H);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = root.gameObject;
        Debug.Log("[Casino] Table de roulette avec croupier installee dans MainScene (" + at + ").");
        EditorUtility.DisplayDialog("Casino",
            "C'est pret !\n\nLa table de roulette avec la croupiere remplace l'ancienne.\n" +
            "Lance Play, va a la table et appuie sur PLAY : tu t'assois et le tutoriel commence.", "OK");
    }

    private static void HideOldTable(Transform zone)
    {
        string[] names = { "Pied_Roulette_G", "Pied_Roulette_D", "Plateau_Roulette", "Tapis_Roulette", "Grille_Mises", "Cuvette",
                           "Roue", "Pivot_Bille", "Pupitre_Roulette", "Bouton_Lancer", "Texte_Spin" };
        var hide = new List<GameObject>();
        foreach (Transform c in zone)
            if (names.Contains(c.name) || c.name.StartsWith("Tabouret")) hide.Add(c.gameObject);
        foreach (var go in hide) { Undo.RecordObject(go, "Hide"); go.SetActive(false); }
        var old = zone.GetComponent<RouletteWheel>();
        if (old != null) { Undo.RecordObject(old, "Disable"); old.enabled = false; }
        Debug.Log("[Casino] Desactives : " + string.Join(", ", hide.Select(g => g.name)));
    }

    // les jetons attrapables de l'ancienne table vont au bout de la nouvelle, a droite du joueur
    private static void MoveGrabbableChips(Transform zone, Transform root, float H)
    {
        int i = 0;
        foreach (Transform c in zone)
        {
            if (!c.name.StartsWith("Jeton_Roulette")) continue;
            Undo.RecordObject(c, "Move");
            c.position = root.TransformPoint(new Vector3(1.04f + (i % 2) * 0.07f, H + 0.02f, -0.22f - (i / 2) * 0.07f));
            i++;
        }
    }

    // ================================================================ construction (a l'origine, joueur cote -Z)

    private static RouletteTableGame BuildTable(out Transform root, out float H)
    {
        root = new GameObject(RootName).transform;

        // -- croupier d'abord : la hauteur de table s'adapte a sa taille
        var dealerGo = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(DealerPrefab));
        dealerGo.name = "Croupier_Roulette";
        dealerGo.transform.SetPositionAndRotation(new Vector3(-0.42f, 0f, 0.66f), Quaternion.Euler(0f, 180f, 0f));
        var anim = dealerGo.GetComponentInChildren<Animator>();
        var hips = anim != null ? anim.GetBoneTransform(HumanBodyBones.Hips) : null;
        H = hips != null ? Mathf.Clamp(hips.position.y * 0.93f, 0.72f, 0.95f) : 0.85f;
        CasinoDealerFace.Apply(dealerGo, anim, CasinoDealerFace.Roulette);   // tete avec la photo (Croupier_Roulette_Photo.png)

        var felt = CasinoDecor.Mat("Feutre_Vert", new Color(0.02f, 0.28f, 0.14f), 0f, 0.05f);
        var leather = CasinoDecor.Mat("Cuir_Noir", new Color(0.03f, 0.025f, 0.025f), 0f, 0.6f);
        var wood = CasinoDecor.Mat("Bois_Fonce", new Color(0.22f, 0.11f, 0.05f), 0f, 0.55f);
        var woodLight = CasinoDecor.Mat("Bois_Roue", new Color(0.42f, 0.22f, 0.09f), 0f, 0.7f);
        var gold = CasinoDecor.Mat("Or_Brillant", new Color(0.85f, 0.65f, 0.25f), 1f, 0.7f);
        var black = CasinoDecor.Mat("Noir_Brillant", new Color(0.03f, 0.03f, 0.03f), 0.2f, 0.85f);
        var white = CasinoDecor.Mat("Blanc", Color.white, 0f, 0.3f);
        var redSeat = CasinoDecor.Mat("Cuir_Rouge", new Color(0.5f, 0.05f, 0.05f), 0f, 0.5f);
        var red = CasinoDecor.Mat("Rouge_Roulette", new Color(0.7f, 0.04f, 0.04f), 0f, 0.4f);
        var green = CasinoDecor.Mat("Vert_Zero", new Color(0.05f, 0.55f, 0.2f), 0f, 0.4f);
        var cellGreen = CasinoDecor.Mat("Vert_Case", new Color(0.03f, 0.33f, 0.16f), 0f, 0.1f);
        var ballMat = CasinoDecor.Mat("Bille_Ivoire", new Color(0.97f, 0.96f, 0.92f), 0f, 0.9f);

        // -- meuble
        CasinoDecor.Box(root, "Plateau", new Vector3(0f, H - 0.03f, 0f), new Vector3(2 * HalfX, 0.05f, 2 * HalfZ), wood);
        CasinoDecor.Box(root, "Tapis", new Vector3(0f, H - 0.0025f, 0f), new Vector3(2 * HalfX - 0.1f, 0.005f, 2 * HalfZ - 0.1f), felt, false);
        CasinoDecor.Box(root, "Caisson", new Vector3(0f, H - 0.13f, 0f), new Vector3(2 * HalfX - 0.1f, 0.16f, 2 * HalfZ - 0.1f), wood, false);
        CasinoDecor.Box(root, "Boudin_Avant", new Vector3(0f, H + 0.012f, -HalfZ + 0.025f), new Vector3(2 * HalfX, 0.035f, 0.05f), leather);
        CasinoDecor.Box(root, "Boudin_Arriere", new Vector3(0f, H + 0.012f, HalfZ - 0.025f), new Vector3(2 * HalfX, 0.035f, 0.05f), leather);
        CasinoDecor.Box(root, "Boudin_Gauche", new Vector3(-HalfX + 0.025f, H + 0.012f, 0f), new Vector3(0.05f, 0.035f, 2 * HalfZ), leather);
        CasinoDecor.Box(root, "Boudin_Droit", new Vector3(HalfX - 0.025f, H + 0.012f, 0f), new Vector3(0.05f, 0.035f, 2 * HalfZ), leather);
        float legH = H - 0.21f;
        foreach (var (x, z) in new[] { (-1.05f, -0.33f), (1.05f, -0.33f), (-1.05f, 0.33f), (1.05f, 0.33f) })
            CasinoDecor.Box(root, "Pied", new Vector3(x, legH / 2f, z), new Vector3(0.08f, legH, 0.08f), black);

        // -- roue
        var center = B.Marker(root, "Centre_Roue", new Vector3(WheelAt.x, H, WheelAt.z), Quaternion.identity);
        B.MeshObj(center, "Cuvette", Lathe("Roulette_Cuvette", new[]
        {
            new Vector2(0.40f, 0f), new Vector2(0.40f, 0.105f), new Vector2(0.375f, 0.113f), new Vector2(0.35f, 0.10f),
            new Vector2(0.345f, 0.088f), new Vector2(0.268f, 0.063f),
        }), woodLight, true);
        var under = B.Child(center, PrimitiveType.Cylinder, "Fond", new Vector3(0f, 0.02f, 0f), new Vector3(0.56f, 0.02f, 0.56f), black);
        Object.DestroyImmediate(under.GetComponent<Collider>());

        var rotor = new GameObject("Rotor").transform;
        rotor.SetParent(center, false);
        var pockets = B.MeshObj(rotor, "Cases", PocketMesh(), red, false);
        pockets.GetComponent<MeshRenderer>().sharedMaterials = new[] { red, black, green };
        B.MeshObj(rotor, "Cone", Lathe("Roulette_Cone", new[] { new Vector2(0.17f, 0.048f), new Vector2(0.07f, 0.085f), new Vector2(0.03f, 0.09f), new Vector2(0f, 0.09f) }), woodLight, false);
        B.MeshObj(rotor, "Bord_Rotor", Lathe("Roulette_Bord", new[] { new Vector2(0.27f, 0.045f), new Vector2(0.27f, 0.064f), new Vector2(0.26f, 0.064f), new Vector2(0.26f, 0.05f) }), gold, false);
        float step = 360f / 37f;
        for (int i = 0; i < 37; i++)
        {
            // separateurs entre les cases
            float a = (i + 0.5f) * step;
            var fret = B.Child(rotor, PrimitiveType.Cube, "Separateur", Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0.056f, 0.196f), new Vector3(0.003f, 0.012f, 0.052f), gold);
            fret.transform.localRotation = Quaternion.Euler(0f, a, 0f);
            Object.DestroyImmediate(fret.GetComponent<Collider>());
            // numeros
            int n = RouletteWheel.Order[i];
            float b = i * step;
            Vector3 p = center.TransformPoint(Quaternion.Euler(0f, b, 0f) * new Vector3(0f, 0.0585f, 0.242f));
            var t = CasinoGames.MakeText(rotor, "N_" + n, n.ToString(), p, Quaternion.Euler(90f, b, 0f), 0.22f, Color.white, new Vector2(0.036f, 0.022f));
            t.textWrappingMode = TextWrappingModes.NoWrap;
        }
        var turretBase = B.Child(rotor, PrimitiveType.Cylinder, "Tourelle_Pied", new Vector3(0f, 0.115f, 0f), new Vector3(0.022f, 0.025f, 0.022f), gold);
        Object.DestroyImmediate(turretBase.GetComponent<Collider>());
        foreach (var s in new[] { new Vector3(0.11f, 0.008f, 0.008f), new Vector3(0.008f, 0.008f, 0.11f) })
        {
            var arm = B.Child(rotor, PrimitiveType.Cube, "Tourelle_Bras", new Vector3(0f, 0.14f, 0f), s, gold);
            Object.DestroyImmediate(arm.GetComponent<Collider>());
        }
        foreach (var d in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
        {
            var knob = B.Child(rotor, PrimitiveType.Sphere, "Tourelle_Boule", new Vector3(0f, 0.14f, 0f) + d * 0.055f, Vector3.one * 0.014f, gold);
            Object.DestroyImmediate(knob.GetComponent<Collider>());
        }
        var turret = B.Marker(rotor, "Tourelle", center.TransformPoint(new Vector3(0f, 0.15f, 0f)), Quaternion.identity);

        var ball = B.Child(center, PrimitiveType.Sphere, "Bille", new Vector3(0f, 0.06f, 0.198f), Vector3.one * 0.018f, ballMat);
        Object.DestroyImmediate(ball.GetComponent<Collider>());

        var roll = new GameObject("Son_Bille").AddComponent<AudioSource>();
        roll.transform.SetParent(center, false);
        roll.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(RollClip);
        roll.loop = true;
        roll.playOnAwake = false;
        roll.spatialBlend = 0.8f;
        roll.minDistance = 0.6f;
        roll.maxDistance = 6f;

        // -- tapis de mises : 0, 36 numeros (3 rangees x 12 colonnes), douzaines, chances simples
        var layout = new GameObject("Tapis_Mises").transform;
        layout.SetParent(root, false);
        float y = H + 0.0015f;
        var plateA = B.Child(layout, PrimitiveType.Cube, "Liseret_Numeros", new Vector3(0.3f, H + 0.0005f, 0.2f), new Vector3(1.306f, 0.001f, 0.306f), gold);
        var plateB = B.Child(layout, PrimitiveType.Cube, "Liseret_Chances", new Vector3(0.35f, H + 0.0005f, -0.0475f), new Vector3(1.206f, 0.001f, 0.195f), gold);
        foreach (var go in new[] { plateA, plateB }) Object.DestroyImmediate(go.GetComponent<Collider>());

        Cell(layout, "0", new Vector3(-0.3f, y, 0.2f), new Vector2(0.094f, 0.294f), green, "0", 0.5f);
        for (int c = 0; c < 12; c++)
            for (int r = 0; r < 3; r++)
            {
                int n = 3 * c + r + 1;
                Cell(layout, n.ToString(), new Vector3(-0.2f + 0.1f * c, y, 0.1f + 0.1f * r), new Vector2(0.094f, 0.094f), RouletteWheel.IsRed(n) ? red : black, n.ToString(), 0.42f);
            }
        string[] dz = { "1st 12", "2nd 12", "3rd 12" };
        for (int k = 0; k < 3; k++)
            Cell(layout, "D" + (k + 1), new Vector3(-0.05f + 0.4f * k, y, 0f), new Vector2(0.394f, 0.088f), cellGreen, dz[k], 0.4f);
        string[] ids = { "LOW", "EVEN", "RED", "BLACK", "ODD", "HIGH" };
        string[] labels = { "1-18", "EVEN", "RED", "BLACK", "ODD", "19-36" };
        for (int k = 0; k < 6; k++)
            Cell(layout, ids[k], new Vector3(-0.15f + 0.2f * k, y, -0.095f), new Vector2(0.194f, 0.088f),
                 ids[k] == "RED" ? red : (ids[k] == "BLACK" ? black : cellGreen), labels[k], 0.36f);

        // -- dolly (marqueur du numero gagnant), plateau de jetons du croupier
        var dolly = new GameObject("Dolly").transform;
        dolly.SetParent(root, false);
        dolly.position = new Vector3(-0.25f, H, 0.41f);
        var dBase = B.Child(dolly, PrimitiveType.Cylinder, "Pied", new Vector3(0f, 0.012f, 0f), new Vector3(0.024f, 0.012f, 0.024f), gold);
        var dTop = B.Child(dolly, PrimitiveType.Sphere, "Tete", new Vector3(0f, 0.031f, 0f), Vector3.one * 0.02f, white);
        Object.DestroyImmediate(dBase.GetComponent<Collider>());
        Object.DestroyImmediate(dTop.GetComponent<Collider>());

        CasinoDecor.Box(root, "Plateau_Jetons", new Vector3(0.3f, H + 0.012f, 0.405f), new Vector3(0.5f, 0.024f, 0.08f), black);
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
                new Vector3(0.11f + i * 0.054f, H + 0.049f, 0.405f), new Vector3(0.036f, 0.025f, 0.036f), chipMats[i % 4] ?? black);
            Object.DestroyImmediate(stack.GetComponent<Collider>());
        }

        // -- tabourets : le joueur au centre de la table, deux places libres
        var stools = CasinoDecor.Group(root, "Tabourets");
        foreach (float x in new[] { SeatX, -0.5f, 0.95f })
            CasinoDecor.Stool(stools, new Vector3(x, 0f, -HalfZ - 0.37f), black, redSeat, 0.62f);

        // -- panneau d'information, derriere la table a gauche du croupier (ne cache ni la roue ni le tapis)
        Vector3 eyes = new Vector3(SeatX, H + 0.47f, -HalfZ - 0.3f);
        var panel = new GameObject("Panneau_Info").transform;
        panel.SetParent(root, false);
        Vector3 panelPos = new Vector3(0.62f, H + 0.45f, HalfZ + 0.14f);
        panel.SetPositionAndRotation(panelPos, Quaternion.LookRotation(panelPos - eyes));
        B.Child(panel, PrimitiveType.Cube, "Fond", new Vector3(0f, 0f, 0.008f), new Vector3(0.6f, 0.34f, 0.01f), black);
        B.Child(panel, PrimitiveType.Cube, "Liseret", new Vector3(0f, 0f, 0.014f), new Vector3(0.614f, 0.354f, 0.004f), gold);
        float poleH = panelPos.y - 0.17f;
        var pole = CasinoDecor.Prim(root, PrimitiveType.Cylinder, "Pied_Panneau", new Vector3(panelPos.x, poleH / 2f, panelPos.z + 0.03f), new Vector3(0.03f, poleH / 2f, 0.03f), gold);
        Object.DestroyImmediate(pole.GetComponent<Collider>());
        var info = B.MakeScreen(panel, "Texte", Vector3.zero, new Vector2(0.56f, 0.31f), 0.42f);
        info.text = "ROULETTE";

        // -- croupier
        dealerGo.transform.SetParent(root, true);
        BlackjackDealer dealer = null;
        if (anim != null)
        {
            dealer = anim.gameObject.AddComponent<BlackjackDealer>();
            anim.runtimeAnimatorController = B.DealerController();
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            dealer.rightRest = B.Marker(root, "Main_Droite_Repos", new Vector3(-0.56f, H + 0.035f, 0.38f), Quaternion.identity);
            dealer.leftRest = B.Marker(root, "Main_Gauche_Repos", new Vector3(-0.24f, H + 0.035f, 0.38f), Quaternion.identity);
        }

        // -- le jeu
        var gameGo = new GameObject("Jeu_Roulette_Croupier");
        gameGo.transform.SetParent(root, false);
        var game = gameGo.AddComponent<RouletteTableGame>();
        var g = gameGo.transform;
        game.dealer = dealer;
        game.center = center;
        game.rotor = rotor;
        game.ball = ball.transform;
        game.turret = turret;
        game.layout = layout;
        game.dolly = dolly;
        game.playerChips = B.Marker(g, "Jetons_Joueur", new Vector3(0.86f, H + 0.001f, -0.3f), Quaternion.identity);
        game.chipTray = B.Marker(g, "Jetons_Croupier", new Vector3(0.3f, H + 0.026f, 0.405f), Quaternion.identity);
        game.chipMaterials = chipMats;
        Vector3 look = new Vector3(0f, H, 0.1f);
        game.seatEyes = B.Marker(g, "Yeux_Assis", eyes, Quaternion.LookRotation(look - eyes));
        game.standSpot = B.Marker(g, "Debout_Devant_Table", new Vector3(SeatX, 0f, -HalfZ - 0.7f), Quaternion.identity);
        game.screen = info;
        game.winClip = AssetDatabase.LoadAssetAtPath<AudioClip>(Chime);
        game.highlightMaterial = CasinoDecor.Emissive("Surbrillance_Jaune", new Color(1f, 0.8f, 0.1f), 3f);
        game.redMaterial = red;
        game.blackMaterial = black;
        game.greenMaterial = green;
        game.resultBadge = B.Badge(g, "Badge_Resultat", center.position + new Vector3(0f, 0.34f, 0f), black);
        game.resultBadgeBack = game.resultBadge.transform.parent.Find("Fond").GetComponent<Renderer>();
        game.rollSource = roll;

        // -- vues plongeantes : au-dessus du tapis pour miser, au-dessus de la roue pour suivre la bille
        Vector3 layoutCam = new Vector3(0.3f, H + 0.62f, -0.5f);
        game.viewLayout = B.Marker(g, "Vue_Tapis", layoutCam, Quaternion.LookRotation(new Vector3(0.3f, H, 0.12f) - layoutCam));
        Vector3 wheelCam = center.position + new Vector3(0f, 0.6f, -0.5f);
        game.viewWheel = B.Marker(g, "Vue_Roue", wheelCam, Quaternion.LookRotation(center.position - wheelCam));

        // bandeau de texte lisible depuis la vue du tapis (cache quand on est a sa place)
        Vector3 zoomPos = new Vector3(0.3f, H + 0.24f, HalfZ - 0.02f);
        var zoom = CasinoGames.MakeText(g, "Texte_Vue", "", zoomPos, Quaternion.LookRotation(zoomPos - layoutCam), 0.32f, Color.white, new Vector2(0.92f, 0.2f));
        zoom.richText = true;
        zoom.fontStyle = FontStyles.Normal;
        zoom.enableAutoSizing = true;
        zoom.fontSizeMax = 0.32f;
        zoom.fontSizeMin = 0.1f;
        var zoomBack = B.Child(zoom.transform, PrimitiveType.Cube, "Fond", new Vector3(0f, 0f, 0.006f), new Vector3(0.96f, 0.23f, 0.004f), black);
        Object.DestroyImmediate(zoomBack.GetComponent<Collider>());
        game.zoomText = zoom;

        AddCellRays(layout, game);

        var sfx = new GameObject("Sons").AddComponent<AudioSource>();
        sfx.transform.SetParent(root, false);
        sfx.playOnAwake = false;
        sfx.spatialBlend = 0.8f;
        sfx.minDistance = 0.6f;
        sfx.maxDistance = 6f;
        game.sfx = sfx;

        // -- 6 boutons poke dont le role change, centres devant le joueur
        var row = new GameObject("Boutons").transform;
        row.SetParent(root, false);
        row.localPosition = new Vector3(SeatX, H + 0.03f, -0.33f);
        UnityEngine.Events.UnityAction[] calls = { game.Slot0, game.Slot1, game.Slot2, game.Slot3, game.Slot4, game.Slot5 };
        game.slots = new GameObject[calls.Length];
        for (int i = 0; i < calls.Length; i++)
        {
            game.slots[i] = B.SlotButton(row, "Bouton_" + i, row.TransformPoint(new Vector3((i - 2.5f) * game.slotSpacing, 0f, 0f)), calls[i], game.slotSpacing * 0.85f);
        }
        return game;
    }

    // Chaque case recoit un collider + un rayon (VR) qui appelle PickSpot("<id>") ; le clic souris du mode desktop
    // passe par le meme InteractableUnityEventWrapper.
    private static void AddCellRays(Transform layout, RouletteTableGame game)
    {
        foreach (Transform c in layout)
        {
            if (!c.name.StartsWith("Spot_")) continue;
            var box = c.gameObject.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(1f, 6f, 1f);   // la case fait 2 mm d'epaisseur : zone de clic de ~1 cm
            var surf = c.gameObject.AddComponent<ColliderSurface>();
            surf.InjectAllColliderSurface(box);
            var ray = c.gameObject.AddComponent<RayInteractable>();
            ray.InjectAllRayInteractable(surf);
            var w = Undo.AddComponent<InteractableUnityEventWrapper>(c.gameObject);   // (Undo.AddComponent initialise ses UnityEvents)
            w.InjectAllInteractableUnityEventWrapper(ray);
            UnityEventTools.AddStringPersistentListener(w.WhenSelect, game.PickSpot, c.name.Substring(5));
            EditorUtility.SetDirty(w);
        }
    }

    // une case du tapis ("Spot_<id>") avec son texte imprime
    private static void Cell(Transform layout, string id, Vector3 pos, Vector2 size, Material m, string label, float fontSize)
    {
        var cell = B.Child(layout, PrimitiveType.Cube, "Spot_" + id, pos, new Vector3(size.x, 0.002f, size.y), m);
        Object.DestroyImmediate(cell.GetComponent<Collider>());
        var t = CasinoGames.MakeText(layout, "Texte_" + id, label, pos + Vector3.up * 0.0015f, Quaternion.Euler(90f, 0f, 0f), fontSize, Color.white, new Vector2(size.x, size.y));
        t.textWrappingMode = TextWrappingModes.NoWrap;
    }

    // ================================================================ maillages

    // Surface de revolution d'un profil (rayon, hauteur). Le profil va de l'exterieur vers l'interieur :
    // les faces regardent du cote gauche du sens de parcours (dehors pour une paroi qui monte, haut pour un plateau).
    private static Mesh Lathe(string name, Vector2[] profile, int seg = 72)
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
        return B.SaveMesh(m);
    }

    // Les 37 cases colorees du rotor (sous-mesh 0 rouge, 1 noir, 2 vert), case i centree sur l'angle i * 360/37.
    private static Mesh PocketMesh()
    {
        const float r0 = 0.17f, r1 = 0.262f, y0 = 0.048f, y1 = 0.056f, step = 360f / 37f;
        const int sub = 3;
        var v = new List<Vector3>();
        var lists = new[] { new List<int>(), new List<int>(), new List<int>() };
        for (int i = 0; i < 37; i++)
        {
            int n = RouletteWheel.Order[i];
            var tris = lists[n == 0 ? 2 : (RouletteWheel.IsRed(n) ? 0 : 1)];
            for (int s = 0; s < sub; s++)
            {
                float a = ((i - 0.5f) * step + s * step / sub) * Mathf.Deg2Rad;
                float b = ((i - 0.5f) * step + (s + 1) * step / sub) * Mathf.Deg2Rad;
                var da = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                var db = new Vector3(Mathf.Sin(b), 0f, Mathf.Cos(b));
                int k = v.Count;
                v.Add(da * r0 + Vector3.up * y0);   // k   : dedans, angle a
                v.Add(da * r1 + Vector3.up * y1);   // k+1 : dehors, angle a
                v.Add(db * r1 + Vector3.up * y1);   // k+2 : dehors, angle b
                v.Add(db * r0 + Vector3.up * y0);   // k+3 : dedans, angle b
                tris.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            }
        }
        var m = new Mesh { name = "Roulette_Cases" };
        m.SetVertices(v);
        m.subMeshCount = 3;
        for (int i = 0; i < 3; i++) m.SetTriangles(lists[i], i);
        m.RecalculateNormals();
        return B.SaveMesh(m);
    }
}
