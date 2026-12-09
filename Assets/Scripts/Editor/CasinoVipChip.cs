using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Menu "Casino/Add VIP Chip": puts the self-made VIP chip (Blender model) in the open scene.
//  - Model:  Assets/Casino/Models/Chip_VIP.fbx (source: Models/Chip_VIP.blend)
//  - Prefab: Assets/Casino/Prefabs/Chip_VIP.prefab (grabbable: Rigidbody + Grabbable + hand grab)
//  - Placed on a small display stand 1.2 m in front of the player start (OVRCameraRig).
// Run it again after re-exporting the model from Blender: it rebuilds everything.
public static class CasinoVipChip
{
    private const string ModelPath = "Assets/Casino/Models/Chip_VIP.fbx";
    private const string GameMeshPath = "Assets/Casino/Models/Chip_VIP_Game.asset";
    private const string PrefabPath = "Assets/Casino/Prefabs/Chip_VIP.prefab";
    private const string MaterialFolder = "Assets/Casino/Materials";
    private const string ChipName = "Chip_VIP";
    private const string StandName = "VIP_Display";

    [MenuItem("Casino/Add VIP Chip", false, 50)]
    public static void AddVipChip()
    {
        var source = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Mesh>().FirstOrDefault();
        if (source == null)
        {
            EditorUtility.DisplayDialog("VIP Chip", "No mesh found in " + ModelPath + ".\nExport the chip from Blender first (File > Export > FBX, with the star selected).", "OK");
            return;
        }

        var mesh = BuildGameMesh(source);
        var gold = MakeMaterial("Chip_VIP_Gold", new Color(1f, 0.77f, 0.3f), 1f, 0.8f);
        var text = MakeMaterial("Chip_VIP_Text", new Color(0.05f, 0.04f, 0.03f), 0f, 0.4f);
        var stand = MakeMaterial("Chip_VIP_Stand", new Color(0.08f, 0.08f, 0.09f), 0.2f, 0.6f);
        var prefab = BuildPrefab(mesh, gold, text);
        PlaceInScene(prefab, stand);
    }

    // Copy of the FBX mesh, laid flat (thin side up), centred, with 2 submeshes: 0 = star, 1 = letters.
    private static Mesh BuildGameMesh(Mesh src)
    {
        Vector3[] v = src.vertices;
        Vector3[] n = src.normals;
        Bounds b = src.bounds;

        // Rotate so the thinnest axis (the chip's thickness) becomes Y.
        Vector3 s = b.size;
        Quaternion q = Quaternion.identity;
        if (s.z <= s.x && s.z <= s.y) q = Quaternion.Euler(-90f, 0f, 0f);       // Z -> Y
        else if (s.x <= s.y && s.x <= s.z) q = Quaternion.Euler(0f, 0f, 90f);   // X -> Y
        // The letters of the model read with their top towards -Z: turn it half a turn so the top of the text
        // is +Z (an object held in front of the player, or lying in front of them, then reads the right way up).
        q = Quaternion.Euler(0f, 180f, 0f) * q;
        for (int i = 0; i < v.Length; i++)
        {
            v[i] = q * (v[i] - b.center);
            if (n.Length == v.Length) n[i] = q * n[i];
        }

        // Triangles of the star vs. the letters.
        int[] tris = src.triangles;
        List<int> star, letters;
        if (src.subMeshCount >= 2)
        {
            // Model exported with materials: slot 0 = Gold (star), the others = Text.
            star = new List<int>(src.GetTriangles(0));
            letters = new List<int>();
            for (int m = 1; m < src.subMeshCount; m++) letters.AddRange(src.GetTriangles(m));
        }
        else SplitByIsland(v, tris, out star, out letters);

        var mesh = new Mesh { name = "Chip_VIP_Game" };
        if (v.Length > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.vertices = v;
        if (n.Length == v.Length) mesh.normals = n;
        if (src.uv != null && src.uv.Length == v.Length) mesh.uv = src.uv;
        mesh.subMeshCount = 2;
        mesh.SetTriangles(star, 0);
        mesh.SetTriangles(letters, 1);
        if (n.Length != v.Length) mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();

        AssetDatabase.DeleteAsset(GameMeshPath);
        AssetDatabase.CreateAsset(mesh, GameMeshPath);
        return mesh;
    }

    // The letters are separate pieces stuck onto the star: the biggest connected piece is the star.
    private static void SplitByIsland(Vector3[] v, int[] tris, out List<int> star, out List<int> letters)
    {
        int[] parent = Enumerable.Range(0, v.Length).ToArray();
        int Find(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
        void Union(int a, int c) { a = Find(a); c = Find(c); if (a != c) parent[a] = c; }

        // Vertices at the same position (split by the FBX for normals) belong together.
        var byPos = new Dictionary<Vector3Int, int>();
        for (int i = 0; i < v.Length; i++)
        {
            var key = Vector3Int.RoundToInt(v[i] * 1e5f);   // 0.01 mm grid
            if (byPos.TryGetValue(key, out int other)) Union(i, other); else byPos[key] = i;
        }
        for (int t = 0; t < tris.Length; t += 3) { Union(tris[t], tris[t + 1]); Union(tris[t], tris[t + 2]); }

        // Biggest piece (horizontal area) = star.
        var bounds = new Dictionary<int, Bounds>();
        for (int i = 0; i < v.Length; i++)
        {
            int r = Find(i);
            if (bounds.TryGetValue(r, out var bb)) { bb.Encapsulate(v[i]); bounds[r] = bb; }
            else bounds[r] = new Bounds(v[i], Vector3.zero);
        }
        int starRoot = bounds.OrderByDescending(kv => kv.Value.size.x * kv.Value.size.z).First().Key;

        star = new List<int>();
        letters = new List<int>();
        for (int t = 0; t < tris.Length; t += 3)
        {
            var list = Find(tris[t]) == starRoot ? star : letters;
            list.Add(tris[t]); list.Add(tris[t + 1]); list.Add(tris[t + 2]);
        }
    }

    private static Material MakeMaterial(string name, Color color, float metallic, float smoothness)
    {
        string path = MaterialFolder + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_BaseColor", color);
        mat.SetColor("_Color", color);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Glossiness", smoothness);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static GameObject BuildPrefab(Mesh mesh, Material gold, Material text)
    {
        var go = new GameObject(ChipName);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = new[] { gold, text };
        var col = go.AddComponent<MeshCollider>();
        col.sharedMesh = mesh;
        col.convex = true;   // required for a moving (Rigidbody) object

        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.03f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        CasinoSetup.MakeGrabbable(go, rb);   // Grabbable + Interaction SDK hand grab (same as the other chips)

        var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
        Object.DestroyImmediate(go);
        AssetDatabase.SaveAssets();
        return prefab;
    }

    private static void PlaceInScene(GameObject prefab, Material standMat)
    {
        // Remove a previous VIP chip / stand (running the menu again rebuilds them).
        foreach (var old in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                     .Where(t => t != null && t.parent == null && (t.name == ChipName || t.name == StandName))
                     .Select(t => t.gameObject).ToList())
            Undo.DestroyObjectImmediate(old);

        // 1.2 m in front of the player start, on the floor.
        var rig = Object.FindAnyObjectByType<OVRCameraRig>()?.gameObject;   // Building Block "Camera Rig" ou ancien rig
        Vector3 start = rig != null ? rig.transform.position : Vector3.zero;
        Vector3 fwd = rig != null ? Vector3.ProjectOnPlane(rig.transform.forward, Vector3.up).normalized : Vector3.forward;
        if (fwd == Vector3.zero) fwd = Vector3.forward;
        Vector3 spot = start + fwd * 1.2f;
        float floorY = start.y;
        Physics.SyncTransforms();
        if (Physics.Raycast(spot + Vector3.up * 1.5f, Vector3.down, out RaycastHit hit, 5f)) floorY = hit.point.y;

        // Display stand: 1 m high, 30 cm wide, flat top.
        var stand = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stand.name = StandName;
        Object.DestroyImmediate(stand.GetComponent<Collider>());
        stand.AddComponent<MeshCollider>().sharedMesh = stand.GetComponent<MeshFilter>().sharedMesh;   // flat top (the default capsule collider is rounded)
        stand.transform.position = new Vector3(spot.x, floorY + 0.5f, spot.z);
        stand.transform.localScale = new Vector3(0.3f, 0.5f, 0.3f);
        stand.GetComponent<MeshRenderer>().sharedMaterial = standMat;
        Undo.RegisterCreatedObjectUndo(stand, "Add VIP Chip");

        // The chip, lying on the stand, facing the player.
        var chip = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        float half = prefab.GetComponent<MeshFilter>().sharedMesh.bounds.extents.y;
        chip.transform.position = new Vector3(spot.x, floorY + 1f + half + 0.002f, spot.z);
        chip.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);   // top of the letters away from the player
        Undo.RegisterCreatedObjectUndo(chip, "Add VIP Chip");

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Selection.activeGameObject = chip;
        SceneView.lastActiveSceneView?.FrameSelected();
        Debug.Log("[Casino] VIP chip added in front of the player start. Move it if needed, then save the scene (Ctrl+S).");
    }
}
