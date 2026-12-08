using System.IO;
using UnityEditor;
using UnityEngine;

// Remplace la tete d'un croupier (blackjack, roulette) par une tete "photo" :
// la photo (voir Blackjack / Roulette ci-dessous) est recadree sur le visage (le fond est
// remplace par la couleur des cheveux), puis plaquee de face sur un ellipsoide ; l'arriere du crane est uni.
// Appele par les menus Casino/7 (blackjack) et Casino/10 (roulette).
public static class CasinoDealerFace
{
    // Une photo : fichier source, cadre de la tete en pixels (origine en haut a gauche, cheveux -> menton),
    // couleur des cheveux (arriere du crane et fond), et un nom pour les fichiers generes.
    internal struct Photo
    {
        public string path, name;
        public RectInt head;
        public Color hair;
        public Photo(string path, string name, RectInt head, Color hair) { this.path = path; this.name = name; this.head = head; this.hair = hair; }
    }

    // croupier du blackjack
    internal static readonly Photo Blackjack = new Photo("Assets/Casino/Textures/Croupier_Photo.png", "Croupier",
        new RectInt(205, 10, 485, 730), new Color(0.09f, 0.07f, 0.06f));
    // croupier de la roulette
    internal static readonly Photo Roulette = new Photo("Assets/Casino/Textures/Croupier_Roulette_Photo.png", "Croupier_Roulette",
        new RectInt(170, 20, 560, 780), new Color(0.30f, 0.22f, 0.13f));

    internal static void Apply(GameObject dealer, Animator anim) => Apply(dealer, anim, Blackjack);

    internal static void Apply(GameObject dealer, Animator anim, Photo photo)
    {
        string PhotoPath = photo.path;
        var head = anim != null ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
        if (head == null || !File.Exists(PhotoPath)) { Debug.LogWarning("Tete photo : os Head ou photo introuvable."); return; }

        // Hauteur de tete mesuree sur la coiffure d'origine, avant de la cacher.
        float top = -1f;
        foreach (var r in dealer.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            string n = r.gameObject.name;
            if (n.Contains("Hair")) top = Mathf.Max(top, r.bounds.max.y);
            if (n.Contains("Hair") || n.Contains("Face")) r.gameObject.SetActive(false);
        }
        float h = top - head.position.y;
        if (h < 0.12f || h > 0.4f) h = 0.24f;

        float ry = h * 0.56f, rx = ry * 0.76f, rz = ry * 0.88f;
        Transform t = dealer.transform;
        Vector3 center = head.position + t.up * (h * 0.42f) + t.forward * (rz * 0.12f);

        var go = new GameObject("Tete_Photo");
        go.transform.SetParent(t, false);
        go.transform.SetPositionAndRotation(center, t.rotation);
        go.AddComponent<MeshFilter>().sharedMesh = HeadMesh(rx, ry, rz, photo.name);
        go.AddComponent<MeshRenderer>().sharedMaterials = new[] { FaceMaterial(photo), CasinoDecor.Mat("Cheveux_" + photo.name, photo.hair, 0f, 0.25f) };

        var ph = go.AddComponent<PhotoHead>();
        ph.headBone = head;
        ph.localOffset = Quaternion.Inverse(head.rotation) * (center - head.position);
        ph.localRotation = Quaternion.Inverse(head.rotation) * t.rotation;
        head.localScale = Vector3.one * 0.001f;   // tete d'origine cachee aussi en mode edition
    }

    private static Material FaceMaterial(Photo photo)
    {
        string PhotoPath = photo.path, FacePath = "Assets/Casino/Textures/" + photo.name + "_Visage.png";
        RectInt HeadRect = photo.head;
        Color HairColor = photo.hair;
        // recadrage + fond -> cheveux
        var src = new Texture2D(2, 2);
        src.LoadImage(File.ReadAllBytes(PhotoPath));
        int w = HeadRect.width, hgt = HeadRect.height;
        var dst = new Texture2D(w, hgt, TextureFormat.RGB24, false);
        for (int y = 0; y < hgt; y++)
            for (int x = 0; x < w; x++)
            {
                int sx = Mathf.Clamp(HeadRect.x + x, 0, src.width - 1);
                int sy = Mathf.Clamp(src.height - 1 - (HeadRect.y + (hgt - 1 - y)), 0, src.height - 1);
                Color c = src.GetPixel(sx, sy);
                float lo = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
                if (c.a < 0.5f || lo > 0.82f) c = HairColor;                       // fond transparent ou blanc
                else if (c.a < 1f) c = Color.Lerp(HairColor, c, c.a);
                c.a = 1f;
                dst.SetPixel(x, y, c);
            }
        Object.DestroyImmediate(src);
        File.WriteAllBytes(FacePath, dst.EncodeToPNG());
        Object.DestroyImmediate(dst);
        AssetDatabase.ImportAsset(FacePath);
        var imp = (TextureImporter)AssetImporter.GetAtPath(FacePath);
        imp.wrapMode = TextureWrapMode.Clamp;
        imp.mipmapEnabled = true;
        imp.SaveAndReimport();
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(FacePath);

        var m = CasinoDecor.Mat("Visage_" + photo.name, Color.white, 0f, 0.15f);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        m.mainTexture = tex;
        EditorUtility.SetDirty(m);
        return m;
    }

    // Ellipsoide non indexe : sous-mesh 0 = face avant (photo en projection frontale), 1 = arriere du crane.
    private static Mesh HeadMesh(float rx, float ry, float rz, string name)
    {
        const int Lon = 40, Lat = 28;
        var verts = new System.Collections.Generic.List<Vector3>();
        var norms = new System.Collections.Generic.List<Vector3>();
        var uvs = new System.Collections.Generic.List<Vector2>();
        var front = new System.Collections.Generic.List<int>();
        var back = new System.Collections.Generic.List<int>();

        Vector3 Dir(int i, int j)
        {
            float lat = Mathf.PI * j / Lat - Mathf.PI / 2f;          // -90 (menton) .. +90 (sommet)
            float lon = 2f * Mathf.PI * i / Lon;                      // 0 = devant (+Z)
            return new Vector3(Mathf.Cos(lat) * Mathf.Sin(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Cos(lon));
        }
        void Tri(Vector3 a, Vector3 b, Vector3 c)
        {
            bool isFront = (a.z + b.z + c.z) / 3f > -0.05f;
            var list = isFront ? front : back;
            foreach (var d in new[] { a, b, c })
            {
                list.Add(verts.Count);
                verts.Add(new Vector3(d.x * rx, d.y * ry, d.z * rz));
                norms.Add(new Vector3(d.x / rx, d.y / ry, d.z / rz).normalized);
                // vu de face, le cote droit du personnage (+X) est a gauche de la photo
                uvs.Add(isFront ? new Vector2(0.5f - 0.5f * d.x, 0.5f + 0.5f * d.y) : new Vector2(0.5f, 0.98f));
            }
        }
        for (int j = 0; j < Lat; j++)
            for (int i = 0; i < Lon; i++)
            {
                Vector3 a = Dir(i, j), b = Dir(i + 1, j), c = Dir(i + 1, j + 1), d = Dir(i, j + 1);
                if (j > 0) Tri(a, b, c);
                if (j < Lat - 1) Tri(a, c, d);
            }

        var m = new Mesh { name = name + "_Tete_Photo" };
        m.SetVertices(verts);
        m.SetNormals(norms);
        m.SetUVs(0, uvs);
        m.subMeshCount = 2;
        m.SetTriangles(front, 0);
        m.SetTriangles(back, 1);
        m.RecalculateBounds();

        string path = "Assets/Casino/Meshes/" + name + "_Tete_Photo.asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }
}
