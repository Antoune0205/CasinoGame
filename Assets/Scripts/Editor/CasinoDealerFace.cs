using System.IO;
using UnityEditor;
using UnityEngine;

// Replaces a dealer's head (blackjack, roulette) with a "photo" head:
// the photo (see Blackjack / Roulette below) is cropped to the face (the background is
// replaced by the hair color), then mapped from the front onto an ellipsoid; the back of the skull is plain.
// Called by the menus Casino/7 (blackjack) and Casino/10 (roulette).
public static class CasinoDealerFace
{
    // A photo: source file, head frame in pixels (origin at the top left, hair -> chin),
    // hair color (back of the skull and background), and a name for the generated files.
    internal struct Photo
    {
        public string path, name;
        public RectInt head;
        public Color hair;
        public Photo(string path, string name, RectInt head, Color hair) { this.path = path; this.name = name; this.head = head; this.hair = hair; }
    }

    // blackjack dealer
    internal static readonly Photo Blackjack = new Photo("Assets/Casino/Textures/Dealer_Photo.png", "Dealer",
        new RectInt(205, 10, 485, 730), new Color(0.09f, 0.07f, 0.06f));
    // roulette dealer
    internal static readonly Photo Roulette = new Photo("Assets/Casino/Textures/Roulette_Dealer_Photo.png", "Roulette_Dealer",
        new RectInt(170, 20, 560, 780), new Color(0.30f, 0.22f, 0.13f));

    internal static void Apply(GameObject dealer, Animator anim) => Apply(dealer, anim, Blackjack);

    internal static void Apply(GameObject dealer, Animator anim, Photo photo)
    {
        string PhotoPath = photo.path;
        var head = anim != null ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
        if (head == null || !File.Exists(PhotoPath)) { Debug.LogWarning("Photo head: Head bone or photo not found."); return; }

        // Head height measured on the original hairstyle, before hiding it.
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

        var go = new GameObject("Head_Photo");
        go.transform.SetParent(t, false);
        go.transform.SetPositionAndRotation(center, t.rotation);
        go.AddComponent<MeshFilter>().sharedMesh = HeadMesh(rx, ry, rz, photo.name);
        go.AddComponent<MeshRenderer>().sharedMaterials = new[] { FaceMaterial(photo), CasinoDecor.Mat(photo.name + "_Hair", photo.hair, 0f, 0.25f) };

        var ph = go.AddComponent<PhotoHead>();
        ph.headBone = head;
        ph.localOffset = Quaternion.Inverse(head.rotation) * (center - head.position);
        ph.localRotation = Quaternion.Inverse(head.rotation) * t.rotation;
        head.localScale = Vector3.one * 0.001f;   // original head hidden in edit mode too
    }

    private static Material FaceMaterial(Photo photo)
    {
        string PhotoPath = photo.path, FacePath = "Assets/Casino/Textures/" + photo.name + "_Face.png";
        RectInt HeadRect = photo.head;
        Color HairColor = photo.hair;
        // crop + background -> hair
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
                if (c.a < 0.5f || lo > 0.82f) c = HairColor;                       // transparent or white background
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

        var m = CasinoDecor.Mat(photo.name + "_Face", Color.white, 0f, 0.15f);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        m.mainTexture = tex;
        EditorUtility.SetDirty(m);
        return m;
    }

    // Non-indexed ellipsoid: sub-mesh 0 = front face (photo in front projection), 1 = back of the skull.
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
            float lat = Mathf.PI * j / Lat - Mathf.PI / 2f;          // -90 (chin) .. +90 (top)
            float lon = 2f * Mathf.PI * i / Lon;                      // 0 = front (+Z)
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
                // seen from the front, the character's right side (+X) is on the left of the photo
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

        var m = new Mesh { name = name + "_Head_Photo" };
        m.SetVertices(verts);
        m.SetNormals(norms);
        m.SetUVs(0, uvs);
        m.subMeshCount = 2;
        m.SetTriangles(front, 0);
        m.SetTriangles(back, 1);
        m.RecalculateBounds();

        string path = "Assets/Casino/Meshes/" + name + "_Head_Photo.asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }
}
