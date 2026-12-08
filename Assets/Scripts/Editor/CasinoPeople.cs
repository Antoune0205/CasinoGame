using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using D = CasinoDecor;

// Menu "Casino/10" : personnages animes (plus de bras en croix), caisse rangee,
// vestiaire dans le hall, et quelques PNJ (clients, joueurs, vigile, promeneurs).
public static class CasinoPeople
{
    private const string P = "Assets/ithappy/Casino_Free/Prefabs/";
    private const string A = "Assets/ithappy/Casino_Free/Animations/";

    private static AnimationClip idle, look, walk, computer, secIdle, secCall, sitTalk;

    [MenuItem("Casino/10 - Animer les personnages, vestiaire et PNJ", false, 10)]
    public static void Run()
    {
        idle = Clip("Animation_Controllers/Idle.anim");
        look = Clip("Animation_Controllers/Idle_LookAround.anim");
        walk = Clip("Adult/Adult_Walk.anim");
        computer = Clip("Adult/Adult_ComputerWork.anim");
        secIdle = Clip("Adult/Adult_Security_Idle_1.anim");
        secCall = Clip("Adult/Adult_Security_Call.anim");
        sitTalk = Clip("Adult/Adult_Female_Sit_01_Talk.anim");

        // 1. barman (animations du bar)
        BarInteractifSetup.UpdateBarmanAnimations();

        // 2. personnages deja presents
        Animate(GameObject.Find("31_Cashier"), computer);
        Animate(GameObject.Find("77_Security"), secIdle, secCall);
        Animate(GameObject.Find("Hotesse_Accueil"), idle, look);
        Animate(GameObject.Find("209"), look, idle);

        // 3. caisse
        ArrangeCashDesk();

        // 4. vestiaire
        if (GameObject.Find("Vestiaire") == null) BuildCloakroom();

        // 5. PNJ
        if (GameObject.Find("Casino_PNJ") == null) SpawnNpcs();

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("[Casino] Personnages animes, caisse rangee, vestiaire et PNJ ajoutes. Fais Ctrl+S.");
    }

    // ------------------------------------------------------------------ animation
    private static AnimationClip Clip(string rel)
    {
        var c = AssetDatabase.LoadAssetAtPath<AnimationClip>(A + rel);
        if (c == null) Debug.LogWarning("[Casino] Animation introuvable : " + rel);
        return c;
    }

    private static NpcAnimator Animate(GameObject go, params AnimationClip[] clips)
    {
        if (go == null) return null;
        var npc = go.GetComponent<NpcAnimator>();
        if (npc == null) npc = Undo.AddComponent<NpcAnimator>(go);
        npc.idleClips = clips.Where(c => c != null).ToArray();
        npc.walkClip = walk;
        EditorUtility.SetDirty(npc);
        return npc;
    }

    private static GameObject Npc(Transform parent, string prefab, string name, Vector3 pos, float rotY, params AnimationClip[] clips)
    {
        var go = D.Place(P + "Ready_Characters/" + prefab + ".prefab", parent, pos, rotY);
        if (go == null) return null;
        go.name = name;
        Animate(go, clips);
        return go;
    }

    // ------------------------------------------------------------------ caisse
    private static void ArrangeCashDesk()
    {
        var desk = GameObject.Find("Desk");
        if (desk == null) return;
        Bounds b = WorldBounds(desk);
        float top = b.max.y;
        Vector3 c = new Vector3(b.center.x, 0f, b.center.z);

        // cote clients = vers le centre de la salle
        Vector3 toCenter = -c;
        Vector3 axis = Mathf.Abs(toCenter.x) > Mathf.Abs(toCenter.z)
            ? new Vector3(Mathf.Sign(toCenter.x), 0f, 0f)
            : new Vector3(0f, 0f, Mathf.Sign(toCenter.z));
        Vector3 side = new Vector3(axis.z, 0f, -axis.x);
        float half = Mathf.Abs(axis.x) > 0f ? b.extents.x : b.extents.z;
        float width = Mathf.Abs(axis.x) > 0f ? b.extents.z : b.extents.x;
        float facingCustomers = Quaternion.LookRotation(axis).eulerAngles.y;
        float facingStaff = Quaternion.LookRotation(-axis).eulerAngles.y;

        var cashier = GameObject.Find("31_Cashier");
        if (cashier != null)
        {
            Undo.RecordObject(cashier.transform, "Caisse");
            cashier.transform.position = c - axis * (half + 0.35f);
            cashier.transform.rotation = Quaternion.Euler(0f, facingCustomers, 0f);
        }
        Snap(GameObject.Find("Monitor_02"), c + axis * (half * 0.3f), top, facingStaff);
        var caisse = GameObject.Find("Caisse");
        if (caisse != null)
        {
            var cm = caisse.transform.Find("Cash_Machine_01");
            if (cm != null) Snap(cm.gameObject, c + side * (width * 0.55f), top, facingStaff);
        }
        var parent = caisse != null ? caisse.transform : desk.transform.parent;
        if (GameObject.Find("Clavier_Caisse") == null)
        {
            var kb = D.Place(P + "Assets/Keyboard_01.prefab", parent, c - axis * (half * 0.25f), facingStaff);
            if (kb != null) { kb.name = "Clavier_Caisse"; Snap(kb, kb.transform.position, top, facingStaff); }
            var mouse = D.Place(P + "Assets/Mouse_01.prefab", parent, c - axis * (half * 0.25f) - side * 0.3f, facingStaff);
            if (mouse != null) { mouse.name = "Souris_Caisse"; Snap(mouse, mouse.transform.position, top, facingStaff); }
        }
    }

    private static void Snap(GameObject go, Vector3 pos, float y, float rotY)
    {
        if (go == null) return;
        Undo.RecordObject(go.transform, "Snap");
        go.transform.rotation = Quaternion.Euler(0f, rotY, 0f);
        go.transform.position = new Vector3(pos.x, y, pos.z);
        Bounds b = WorldBounds(go);
        go.transform.position += new Vector3(0f, y - b.min.y, 0f);
    }

    private static Bounds WorldBounds(GameObject go)
    {
        var rends = go.GetComponentsInChildren<Renderer>().Where(r => r is MeshRenderer || r is SkinnedMeshRenderer).ToArray();
        if (rends.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = rends[0].bounds;
        foreach (var r in rends) b.Encapsulate(r.bounds);
        return b;
    }

    // ------------------------------------------------------------------ vestiaire (hall, mur ouest)
    private static void BuildCloakroom()
    {
        var hall = GameObject.Find("Hall_Entree");
        Transform parent = hall != null ? hall.transform : null;
        if (hall != null)
        {
            var couch = hall.transform.Find("Couch_05");
            if (couch != null) Undo.DestroyObjectImmediate(couch.gameObject);
        }
        var v = new GameObject("Vestiaire");
        Undo.RegisterCreatedObjectUndo(v, "Vestiaire");
        if (parent != null) v.transform.SetParent(parent, false);
        Transform t = v.transform;

        var wood = D.Mat("Bois_Fonce", new Color(0.22f, 0.11f, 0.05f), 0f, 0.55f);
        var gold = D.Mat("Or", new Color(0.95f, 0.72f, 0.25f), 1f, 0.8f);
        var black = D.Mat("Noir_Brillant", new Color(0.03f, 0.03f, 0.03f), 0.2f, 0.85f);

        // comptoir
        D.Box(t, "Comptoir_Vestiaire", new Vector3(-2.45f, 0.55f, -7.4f), new Vector3(0.6f, 1.1f, 2.0f), wood);
        D.Box(t, "Dessus_Vestiaire", new Vector3(-2.42f, 1.12f, -7.4f), new Vector3(0.72f, 0.05f, 2.1f), gold);
        var bell = D.Prim(t, PrimitiveType.Sphere, "Sonnette", new Vector3(-2.35f, 1.17f, -6.7f), new Vector3(0.08f, 0.05f, 0.08f), gold);
        Object.DestroyImmediate(bell.GetComponent<Collider>());
        for (int i = 0; i < 3; i++)
        {
            var ticket = D.Box(t, "Ticket_" + (i + 1), new Vector3(-2.3f, 1.148f, -7.9f + i * 0.09f), new Vector3(0.05f, 0.003f, 0.07f), D.Mat("Ticket", new Color(0.95f, 0.85f, 0.6f), 0f, 0.3f), false);
            ticket.transform.rotation = Quaternion.Euler(0f, Random.Range(-15f, 15f), 0f);
        }

        // portant a manteaux
        D.Box(t, "Montant_1", new Vector3(-3.15f, 0.95f, -8.35f), new Vector3(0.05f, 1.9f, 0.05f), black, false);
        D.Box(t, "Montant_2", new Vector3(-3.15f, 0.95f, -6.45f), new Vector3(0.05f, 1.9f, 0.05f), black, false);
        var rod = D.Prim(t, PrimitiveType.Cylinder, "Barre", new Vector3(-3.15f, 1.88f, -7.4f), new Vector3(0.03f, 0.96f, 0.03f), gold);
        rod.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        Object.DestroyImmediate(rod.GetComponent<Collider>());
        Color[] coatColors =
        {
            new Color(0.08f, 0.08f, 0.1f), new Color(0.1f, 0.13f, 0.3f), new Color(0.55f, 0.4f, 0.25f),
            new Color(0.35f, 0.35f, 0.37f), new Color(0.4f, 0.06f, 0.1f), new Color(0.15f, 0.25f, 0.18f)
        };
        int k = 0;
        for (float z = -8.15f; z <= -6.65f; z += 0.21f, k++)
        {
            var m = D.Mat("Manteau_" + (k % coatColors.Length), coatColors[k % coatColors.Length], 0f, 0.25f);
            D.Box(t, "Cintre_" + k, new Vector3(-3.15f, 1.83f, z), new Vector3(0.03f, 0.03f, 0.36f), black, false);
            var coat = D.Prim(t, PrimitiveType.Capsule, "Manteau_" + k, new Vector3(-3.15f, 1.47f, z), new Vector3(0.13f, 0.36f, 0.4f), m);
            coat.transform.rotation = Quaternion.Euler(0f, Random.Range(-12f, 12f), 0f);
            Object.DestroyImmediate(coat.GetComponent<Collider>());
        }

        // etagere a chapeaux
        D.Box(t, "Etagere_Chapeaux", new Vector3(-3.25f, 2.2f, -7.4f), new Vector3(0.32f, 0.03f, 1.9f), wood, false);
        for (int i = 0; i < 4; i++)
        {
            float z = -8.0f + i * 0.4f;
            var hm = D.Mat("Chapeau_" + (i % 2), i % 2 == 0 ? new Color(0.06f, 0.06f, 0.06f) : new Color(0.45f, 0.3f, 0.18f), 0f, 0.3f);
            var brim = D.Prim(t, PrimitiveType.Cylinder, "Bord_Chapeau_" + i, new Vector3(-3.25f, 2.225f, z), new Vector3(0.26f, 0.008f, 0.26f), hm);
            var crown = D.Prim(t, PrimitiveType.Cylinder, "Chapeau_" + i, new Vector3(-3.25f, 2.29f, z), new Vector3(0.16f, 0.06f, 0.16f), hm);
            Object.DestroyImmediate(brim.GetComponent<Collider>());
            Object.DestroyImmediate(crown.GetComponent<Collider>());
        }

        D.Text(t, "Texte_Vestiaire", "CLOAKROOM", new Vector3(-3.38f, 2.6f, -7.4f), -90f, 3f, new Color(1f, 0.8f, 0.3f));
        Npc(t, "31_Cashier", "Preposee_Vestiaire", new Vector3(-2.85f, 0f, -7.6f), 90f, idle, look);
    }

    // ------------------------------------------------------------------ PNJ
    private static void SpawnNpcs()
    {
        var root = new GameObject("Casino_PNJ");
        Undo.RegisterCreatedObjectUndo(root, "PNJ");
        Transform t = root.transform;

        // salle des machines
        Npc(t, "209", "Joueur_Machine_1", new Vector3(-2.35f, 0f, -1.1f), -90f, look, idle);
        Npc(t, "200", "Joueur_Machine_2", new Vector3(-4.85f, 0f, -0.05f), 90f, idle, secCall);
        Npc(t, "209", "Client_Bar", new Vector3(-5.25f, 0f, 1.15f), -90f, idle, look);
        Npc(t, "209", "Discussion_1", new Vector3(4.2f, 0f, 2.3f), 60f, secCall, idle);
        Npc(t, "200", "Discussion_2", new Vector3(4.95f, 0f, 2.7f), -120f, idle, look);
        var w1 = Npc(t, "200", "Promeneur_Salle", new Vector3(-1.6f, 0f, -3.6f), 0f, look, idle);
        if (w1 != null)
            w1.GetComponent<NpcAnimator>().waypoints = new[]
            {
                new Vector3(-1.6f, 0f, -3.6f), new Vector3(-1.6f, 0f, 3.8f), new Vector3(1.9f, 0f, 3.8f), new Vector3(1.9f, 0f, -3.6f)
            };

        // salle des jeux
        int seated = 0;
        var poker = GameObject.Find("Zone_Poker");
        if (poker != null)
        {
            foreach (Transform chair in poker.transform)
            {
                if (!chair.name.StartsWith("Chair_06") || seated >= 2) continue;
                Npc(t, seated == 0 ? "209" : "200", "Joueur_Poker_" + (seated + 1), chair.position, chair.eulerAngles.y, sitTalk);
                seated++;
            }
        }
        Npc(t, "77_Security", "Vigile_VIP", new Vector3(2.3f, 0f, 10.0f), 180f, secIdle, secCall);
        Npc(t, "200", "Spectateur_Roulette", new Vector3(2.7f, 0f, 7.2f), 15f, look, idle);
        Npc(t, "209", "Spectateur_Blackjack", new Vector3(-2.9f, 0f, 7.7f), -40f, idle, look);
        var w2 = Npc(t, "209", "Promeneur_Jeux", new Vector3(0f, 0f, 6.2f), 0f, look, idle);
        if (w2 != null)
            w2.GetComponent<NpcAnimator>().waypoints = new[]
            {
                new Vector3(0f, 0f, 6.2f), new Vector3(0f, 0f, 11.4f), new Vector3(-1.3f, 0f, 11.4f)
            };
        foreach (var npc in root.GetComponentsInChildren<NpcAnimator>()) EditorUtility.SetDirty(npc);
    }
}
