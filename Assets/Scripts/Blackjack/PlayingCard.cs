using System.Collections.Generic;
using UnityEngine;

// Carte a jouer 3D (52 cartes) taillee dans l'atlas du pack ithappy (Textures/Cards.png).
// La carte est a plat : face visible vers +Y local, haut de la carte vers +Z local.
// id 0..51 : rang = id % 13 (0 = As, 1 = 2 ... 9 = 10, 10 = J, 11 = Q, 12 = K), couleur = id / 13 (pique, coeur, trefle, carreau).
public class PlayingCard : MonoBehaviour
{
    public const float Width = 0.063f;    // taille reelle d'une carte (m)
    public const float Height = 0.088f;
    private const float Half = 0.00025f;  // demi-epaisseur

    // Grille de l'atlas (mesuree sur les UV des cartes du pack) : 9 colonnes x 6 lignes.
    private const float CellU = 0.1111f, U0 = 0.0001f;
    private const float CellV = 0.15873f, V0 = 0.0239f;

    private static readonly Dictionary<int, Mesh> Meshes = new Dictionary<int, Mesh>();

    public int Id { get; private set; }
    public int Rank => Id % 13;

    // Points au blackjack (As = 11, ajuste a 1 par le calcul du total).
    public int Points => Rank == 0 ? 11 : Mathf.Min(Rank + 1, 10);

    public static PlayingCard Create(int id, Material atlas, Transform parent)
    {
        var go = new GameObject("Carte_" + Name(id));
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = GetMesh(id);
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = atlas;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        var card = go.AddComponent<PlayingCard>();
        card.Id = id;
        return card;
    }

    public static string Name(int id)
    {
        string[] ranks = { "A", "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K" };
        string[] suits = { "Pique", "Coeur", "Trefle", "Carreau" };
        return ranks[id % 13] + "_" + suits[id / 13];
    }

    // ------------------------------------------------------------ atlas

    // Cellule de l'atlas (colonne, ligne depuis le haut de l'image).
    private static Rect Cell(int col, int rowFromTop)
    {
        int k = 5 - rowFromTop;
        return new Rect(U0 + col * CellU, V0 + k * CellV, CellU, CellV);
    }

    // Les 2 de coeur, trefle et carreau n'existent qu'en demi-carte dans l'atlas :
    // une carte "2" est symetrique, on la reconstruit avec la meme moitie tournee de 180 degres.
    private enum HalfMode { Full, TopHalf, BottomHalf }

    private static void Face(int id, out Rect cell, out HalfMode mode)
    {
        int rank = id % 13, suit = id / 13;
        mode = HalfMode.Full;
        if (rank >= 2 && rank <= 9) { cell = Cell(rank - 1, suit); return; }           // 3..10 : une ligne par couleur
        if (rank == 1)                                                                    // 2
        {
            bool spadeOrHeart = suit == 0 || suit == 1;
            cell = Cell(0, spadeOrHeart ? 0 : 1);
            mode = (suit == 0 || suit == 2) ? HalfMode.TopHalf : HalfMode.BottomHalf;
            return;
        }
        int col = rank == 0 ? 3 : rank - 10;                                              // J Q K A
        if (suit == 2 || suit == 3) col += 5;                                             // trefle / carreau a droite du joker
        cell = Cell(col, (suit == 0 || suit == 2) ? 4 : 5);
    }

    private static Mesh GetMesh(int id)
    {
        if (Meshes.TryGetValue(id, out var m)) return m;
        Face(id, out Rect face, out HalfMode mode);
        Rect back = Cell(0, 2);

        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
        float w = Width / 2f, h = Height / 2f;

        // Face : deux moities (haut / bas) pour pouvoir reconstruire les 2.
        Rect topUv = new Rect(face.x, face.y + face.height / 2f, face.width, face.height / 2f);
        Rect botUv = new Rect(face.x, face.y, face.width, face.height / 2f);
        Rect topSrc = topUv, botSrc = botUv; bool topRot = false, botRot = false;
        if (mode == HalfMode.TopHalf) { botSrc = topUv; botRot = true; }
        if (mode == HalfMode.BottomHalf) { topSrc = botUv; topRot = true; }
        QuadUp(v, n, uv, tri, -w, w, 0f, h, Half, topSrc, topRot);
        QuadUp(v, n, uv, tri, -w, w, -h, 0f, Half, botSrc, botRot);

        // Dos (vu par-dessous).
        int b = v.Count;
        v.Add(new Vector3(-w, -Half, -h)); v.Add(new Vector3(-w, -Half, h)); v.Add(new Vector3(w, -Half, h)); v.Add(new Vector3(w, -Half, -h));
        for (int i = 0; i < 4; i++) n.Add(Vector3.down);
        uv.Add(new Vector2(back.xMax, back.yMin)); uv.Add(new Vector2(back.xMax, back.yMax)); uv.Add(new Vector2(back.xMin, back.yMax)); uv.Add(new Vector2(back.xMin, back.yMin));
        tri.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });

        m = new Mesh { name = "Carte_" + Name(id) };
        m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
        m.RecalculateBounds();
        Meshes[id] = m;
        return m;
    }

    // Quad horizontal vu du dessus ; rot180 = l'image de la moitie est tournee d'un demi-tour.
    private static void QuadUp(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> tri,
                               float x0, float x1, float z0, float z1, float y, Rect r, bool rot180)
    {
        int b = v.Count;
        v.Add(new Vector3(x0, y, z0)); v.Add(new Vector3(x0, y, z1)); v.Add(new Vector3(x1, y, z1)); v.Add(new Vector3(x1, y, z0));
        for (int i = 0; i < 4; i++) n.Add(Vector3.up);
        if (!rot180) { uv.Add(new Vector2(r.xMin, r.yMin)); uv.Add(new Vector2(r.xMin, r.yMax)); uv.Add(new Vector2(r.xMax, r.yMax)); uv.Add(new Vector2(r.xMax, r.yMin)); }
        else { uv.Add(new Vector2(r.xMax, r.yMax)); uv.Add(new Vector2(r.xMax, r.yMin)); uv.Add(new Vector2(r.xMin, r.yMin)); uv.Add(new Vector2(r.xMin, r.yMax)); }
        tri.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
    }
}
