using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using D = CasinoDecor;

// Menu "Casino/14" : portrait du fondateur du casino, au fond de la salle des jeux (mur nord, face a l allee).
// Grand cadre dore moulure (3 niveaux + ornements d'angle), passe-partout sombre, plaque gravee,
// lampe de tableau en laiton avec un spot chaud : le portrait est mis en valeur des l'entree.
// Relancable : l'ancien "Portrait_Fondateur" est remplace.
public static class CasinoFounder
{
    private const string ImagePath = "Assets/Casino/Textures/Fondateur_Portrait.png";
    private const string RootName = "Portrait_Fondateur";

    // mur nord de la salle des jeux : face interieure a z = 12.9 ; le tableau regarde vers -Z (vers l allee)
    private static readonly Vector3 Center = new Vector3(0f, 1.62f, 12.895f);
    private const float CanvasW = 2.0f;

    [MenuItem("Casino/14 - Tableau du fondateur (fond de la salle des jeux)", false, 14)]
    public static void Build()
    {
        var tex = ImportImage();
        if (tex == null)
        {
            EditorUtility.DisplayDialog("Casino", "Image introuvable : " + ImagePath, "OK");
            return;
        }
        var old = GameObject.Find(RootName);
        if (old != null) Undo.DestroyObjectImmediate(old);

        var root = new GameObject(RootName).transform;
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Portrait");
        root.SetPositionAndRotation(Center, Quaternion.Euler(0f, 180f, 0f));   // local +Z = vers la salle (-Z monde)

        float w = CanvasW, h = CanvasW * tex.height / tex.width;
        var gold = D.Mat("Or_Brillant", new Color(1f, 0.78f, 0.3f), 1f, 0.85f);
        var goldDark = D.Mat("Or_Patine", new Color(0.55f, 0.38f, 0.12f), 1f, 0.6f);
        var liner = D.Mat("Velours_Bordeaux", new Color(0.18f, 0.02f, 0.04f), 0f, 0.2f);

        // toile : texture + legere emission pour qu'elle reste lisible meme dans la penombre du hall
        var canvasMat = D.Mat("Tableau_Fondateur", Color.white, 0f, 0.25f);
        canvasMat.SetColor("_BaseColor", Color.white);
        canvasMat.SetTexture("_BaseMap", tex);
        canvasMat.mainTexture = tex;
        canvasMat.EnableKeyword("_EMISSION");
        canvasMat.SetTexture("_EmissionMap", tex);
        canvasMat.SetColor("_EmissionColor", new Color(0.35f, 0.35f, 0.35f));
        canvasMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        EditorUtility.SetDirty(canvasMat);

        var canvas = GameObject.CreatePrimitive(PrimitiveType.Quad);
        canvas.name = "Toile";
        Object.DestroyImmediate(canvas.GetComponent<Collider>());
        canvas.transform.SetParent(root, false);
        canvas.transform.localPosition = new Vector3(0f, 0f, 0.035f);
        canvas.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);   // la face visible du quad regarde vers +Z local
        canvas.transform.localScale = new Vector3(w, h, 1f);
        canvas.GetComponent<MeshRenderer>().sharedMaterial = canvasMat;

        // fond, passe-partout velours, puis cadre dore en 3 moulures (de plus en plus larges et en retrait)
        Local(root, "Fond", new Vector3(0f, 0f, 0.01f), new Vector3(w + 0.9f, h + 0.9f, 0.02f), goldDark);
        Frame(root, "Passe_Partout", w, h, 0.06f, 0.012f, 0.04f, liner);
        Frame(root, "Baguette_Interieure", w + 0.12f, h + 0.12f, 0.035f, 0.05f, 0.055f, gold);
        Frame(root, "Moulure_Centrale", w + 0.19f, h + 0.19f, 0.13f, 0.035f, 0.075f, goldDark);
        Frame(root, "Moulure_Exterieure", w + 0.45f, h + 0.45f, 0.06f, 0.05f, 0.09f, gold);
        // ornements : rosaces aux angles, cartouche en haut
        foreach (var sx in new[] { -1f, 1f })
            foreach (var sy in new[] { -1f, 1f })
            {
                var c = new Vector3(sx * (w / 2f + 0.26f), sy * (h / 2f + 0.26f), 0.12f);
                Sphere(root, "Rosace", c, new Vector3(0.16f, 0.16f, 0.08f), gold);
                Sphere(root, "Rosace_Coeur", c + new Vector3(0f, 0f, 0.03f), Vector3.one * 0.06f, goldDark);
            }
        Local(root, "Cartouche", new Vector3(0f, h / 2f + 0.3f, 0.12f), new Vector3(0.5f, 0.14f, 0.05f), gold);
        Sphere(root, "Couronne", new Vector3(0f, h / 2f + 0.42f, 0.12f), new Vector3(0.18f, 0.12f, 0.06f), gold);

        // plaque gravee sur la moulure du bas
        var plate = Local(root, "Plaque", new Vector3(0f, -h / 2f - 0.25f, 0.135f), new Vector3(0.62f, 0.13f, 0.012f), D.Mat("Laiton_Plaque", new Color(0.85f, 0.65f, 0.3f), 1f, 0.9f));
        var t1 = CasinoGames.MakeText(root, "Plaque_Titre", "THE FOUNDER",
            plate.transform.position + root.forward * 0.008f + Vector3.up * 0.022f, root.rotation * Quaternion.Euler(0f, 180f, 0f), 0.55f, new Color(0.12f, 0.07f, 0.02f), new Vector2(0.6f, 0.07f));
        var t2 = CasinoGames.MakeText(root, "Plaque_Sous_Titre", "Casino Royal  -  Est. 2026",
            plate.transform.position + root.forward * 0.008f - Vector3.up * 0.03f, root.rotation * Quaternion.Euler(0f, 180f, 0f), 0.3f, new Color(0.12f, 0.07f, 0.02f), new Vector2(0.6f, 0.05f));
        t1.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
        t2.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
        t2.fontStyle = TMPro.FontStyles.Italic;

        // lampe de tableau en laiton au-dessus + spot chaud
        float ly = h / 2f + 0.62f;
        Local(root, "Lampe_Support", new Vector3(0f, ly, 0.12f), new Vector3(0.05f, 0.05f, 0.24f), gold);
        Local(root, "Lampe_Barre", new Vector3(0f, ly, 0.25f), new Vector3(0.9f, 0.07f, 0.08f), gold);
        Local(root, "Lampe_Lumiere", new Vector3(0f, ly - 0.04f, 0.25f), new Vector3(0.85f, 0.015f, 0.05f), D.Emissive("Lampe_Tableau", new Color(1f, 0.85f, 0.6f), 3f));
        var l = new GameObject("Spot_Tableau").AddComponent<Light>();
        l.transform.SetParent(root, false);
        l.transform.localPosition = new Vector3(0f, ly - 0.05f, 1.1f);
        l.transform.rotation = Quaternion.LookRotation(Center - l.transform.position);
        l.type = LightType.Spot; l.spotAngle = 75f; l.range = 5f; l.intensity = 4.5f;
        l.color = new Color(1f, 0.86f, 0.65f); l.shadows = LightShadows.None;

        // le tableau prend la place du texte "CASINO ROYAL" du mur du fond
        var sign = GameObject.Find("Enseigne_Fond");
        if (sign != null) { Undo.RecordObject(sign, "Portrait"); sign.SetActive(false); }

        EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        Selection.activeGameObject = root.gameObject;
        Debug.Log("[Casino] Portrait du fondateur installe au fond de la salle des jeux. Fais Ctrl+S.");
        EditorUtility.DisplayDialog("Casino", "Portrait du fondateur installe au fond de la salle des jeux (a la place du texte CASINO ROYAL).\nFais Ctrl+S.", "OK");
    }

    private static Texture2D ImportImage()
    {
        AssetDatabase.ImportAsset(ImagePath);
        var imp = AssetImporter.GetAtPath(ImagePath) as TextureImporter;
        if (imp == null) return null;
        if (imp.maxTextureSize != 2048 || imp.npotScale != TextureImporterNPOTScale.None || imp.wrapMode != TextureWrapMode.Clamp)
        {
            imp.textureType = TextureImporterType.Default;
            imp.maxTextureSize = 2048;
            imp.npotScale = TextureImporterNPOTScale.None;   // garde les proportions de la photo
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = true;
            imp.anisoLevel = 4;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(ImagePath);
    }

    // cadre rectangulaire autour d'une ouverture w x h : 4 barres de largeur "bar", epaisseur "depth", avancee "z"
    private static void Frame(Transform root, string name, float w, float h, float bar, float depth, float z, Material m)
    {
        Local(root, name + "_Haut", new Vector3(0f, (h + bar) / 2f, z), new Vector3(w + 2f * bar, bar, depth), m);
        Local(root, name + "_Bas", new Vector3(0f, -(h + bar) / 2f, z), new Vector3(w + 2f * bar, bar, depth), m);
        Local(root, name + "_G", new Vector3(-(w + bar) / 2f, 0f, z), new Vector3(bar, h, depth), m);
        Local(root, name + "_D", new Vector3((w + bar) / 2f, 0f, z), new Vector3(bar, h, depth), m);
    }

    private static GameObject Local(Transform root, string name, Vector3 local, Vector3 size, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(root, false);
        go.transform.localPosition = local;
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = m;
        return go;
    }

    private static void Sphere(Transform root, string name, Vector3 local, Vector3 size, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(root, false);
        go.transform.localPosition = local;
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = m;
    }
}
