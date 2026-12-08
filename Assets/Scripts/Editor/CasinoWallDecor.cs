using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Menu "Casino/13": hangs the health posters and decorative prints on free wall spots.
// Finds wall colliders, keeps spots that face the inside of the casino with nothing in front,
// spreads health posters first, then art prints. Safe to run again (rebuilds "WallDecor").
public static class CasinoWallDecor
{
    private const string Dir = "Assets/Casino/Posters/";
    private const float CenterHeight = 1.55f;

    [MenuItem("Casino/13 - Wall decor + health posters", false, 13)]
    public static void Run()
    {
        AssetDatabase.Refresh();
        var old = GameObject.Find("WallDecor");
        if (old != null) Undo.DestroyObjectImmediate(old);
        Physics.SyncTransforms();

        var images = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Casino/Posters" })
            .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p.Contains("/Art_") ? 1 : 0).ThenBy(p => p).ToList();
        var spots = FindSpots();
        var root = new GameObject("WallDecor");
        Undo.RegisterCreatedObjectUndo(root, "Wall decor");

        var frameMat = CasinoDecor.Mat("Poster_Frame_Gold", new Color(0.85f, 0.65f, 0.2f), 0.9f, 0.7f);
        var lampMat = CasinoDecor.Emissive("Poster_Lamp", new Color(1f, 0.85f, 0.55f), 2.5f);
        var used = new List<(Vector3 pos, Vector3 n)>();
        int placed = 0;
        foreach (var path in images)
        {
            // spot farthest from the posters already placed -> spread over all rooms
            var best = spots.Where(s => used.All(u => (u.pos - s.pos).sqrMagnitude > 2.2f * 2.2f))
                            .OrderByDescending(s => used.Count == 0 ? -s.pos.z : used.Min(u => (u.pos - s.pos).sqrMagnitude))
                            .FirstOrDefault();
            if (best.n == Vector3.zero) break;
            used.Add(best);
            Hang(root.transform, path, best.pos, best.n, frameMat, lampMat);
            placed++;
        }
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        Debug.Log("[Casino] " + placed + "/" + images.Count + " posters hung (" + spots.Count + " free wall spots found). Scene saved.");
    }

    private static List<(Vector3 pos, Vector3 n)> FindSpots()
    {
        var spots = new List<(Vector3, Vector3)>();
        var signs = Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None).Select(t => t.transform.position).ToList();
        // props without colliders (plants, lamps, neon signs...) must not hide a poster either
        var props = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)
            .Where(r => r.enabled && !(r is ParticleSystemRenderer) && r.GetComponent<TMPro.TMP_Text>() == null)
            .Select(r => r.bounds).Where(bb => Mathf.Max(bb.size.x, bb.size.z) < 3.5f && bb.size.y < 3.5f).ToList();
        foreach (var box in Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None))
        {
            string n = box.name.ToLower();
            if (box.isTrigger || !(n.StartsWith("wall") || n.Contains("wall"))) continue;
            Bounds b = box.bounds;
            if (b.size.y < 2.2f) continue;
            bool alongX = b.size.x > b.size.z;
            float len = alongX ? b.size.x : b.size.z;
            if (len < 1.4f) continue;
            float y = b.min.y + CenterHeight;
            for (float t = 0.7f; t <= len - 0.7f; t += 0.5f)
            {
                foreach (int side in new[] { -1, 1 })
                {
                    Vector3 normal = alongX ? new Vector3(0, 0, side) : new Vector3(side, 0, 0);
                    Vector3 p = alongX ? new Vector3(b.min.x + t, y, side > 0 ? b.max.z : b.min.z)
                                       : new Vector3(side > 0 ? b.max.x : b.min.x, y, b.min.z + t);
                    // inside the casino: looking away from the wall we must hit another wall
                    if (!Physics.Raycast(p + normal * 0.05f, normal, 15f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    // nothing in front (machines, furniture, doors' frames...)
                    var hits = Physics.OverlapBox(p + normal * 0.45f, new Vector3(0.5f, 0.75f, 0.4f), Quaternion.LookRotation(normal), ~0, QueryTriggerInteraction.Ignore);
                    if (hits.Any(h => h != box)) continue;
                    var zone = new Bounds(p + normal * 0.3f, new Vector3(normal.x != 0 ? 0.5f : 0.9f, 1.4f, normal.z != 0 ? 0.5f : 0.9f));
                    if (props.Any(bb => bb.Intersects(zone))) continue;
                    // the wall must really be there behind the whole poster (no door opening)
                    Vector3 lat = Vector3.Cross(Vector3.up, normal);
                    if (!new[] { lat * 0.4f, -lat * 0.4f }.All(o => Physics.Raycast(p + o + normal * 0.1f, -normal, 0.2f, ~0, QueryTriggerInteraction.Ignore))) continue;
                    // not on top of an existing sign
                    if (signs.Any(s => (s - p).sqrMagnitude < 1.0f)) continue;
                    spots.Add((p, normal));
                }
            }
        }
        return spots;
    }

    private static void Hang(Transform root, string texPath, Vector3 wallPoint, Vector3 normal, Material frameMat, Material lampMat)
    {
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        string name = System.IO.Path.GetFileNameWithoutExtension(texPath);
        float w = 0.62f, h = w * tex.height / tex.width;

        var go = new GameObject(name);
        go.transform.SetParent(root, false);
        go.transform.SetPositionAndRotation(wallPoint + normal * 0.03f, Quaternion.LookRotation(-normal));

        Part(go.transform, PrimitiveType.Cube, "Frame", new Vector3(0, 0, 0.012f), new Vector3(w + 0.06f, h + 0.06f, 0.03f), frameMat);
        Part(go.transform, PrimitiveType.Quad, "Picture", new Vector3(0, 0, -0.005f), new Vector3(w, h, 1f), PictureMat(name, tex));
        Part(go.transform, PrimitiveType.Cube, "Lamp", new Vector3(0, h / 2f + 0.07f, -0.05f), new Vector3(0.35f, 0.025f, 0.05f), lampMat);
        Part(go.transform, PrimitiveType.Cube, "Lamp_Arm", new Vector3(0, h / 2f + 0.07f, -0.01f), new Vector3(0.02f, 0.02f, 0.06f), frameMat);
    }

    private static Material PictureMat(string name, Texture2D tex)
    {
        string path = Dir + "Poster_" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", new Color(0.9f, 0.9f, 0.9f));   // a bit dimmed so it doesn't glow in the dark room
        EditorUtility.SetDirty(m);
        return m;
    }

    private static void Part(Transform p, PrimitiveType type, string name, Vector3 local, Vector3 scale, Material m)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(p, false);
        go.transform.localPosition = local;
        go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = m;
        Object.DestroyImmediate(go.GetComponent<Collider>());
    }
}
