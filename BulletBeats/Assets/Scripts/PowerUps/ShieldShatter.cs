using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The broken <see cref="BasicShield"/> bubble: 5 to 7 pieces cut out of the bubble itself (same colours,
/// rim and shine, with bright cracked edges) that drift out from the hit, turn a little and fade, plus a
/// few small pixel sparks. It stays where the shield broke (it doesn't follow the ship) and removes
/// itself when done. Made by <see cref="ShieldBubbleFX"/>.
/// </summary>
public class ShieldShatter : MonoBehaviour
{
    class Piece
    {
        public Transform tr;
        public Renderer[] views;
        public float[] alphas;
        public SpriteRenderer spark;
        public Color color;
        public Vector2 vel;
        public float spin, life, age, drag, gravity, phase, grow;
    }

    readonly List<Piece> pieces = new List<Piece>();
    readonly List<Mesh> meshes = new List<Mesh>();
    MaterialPropertyBlock block;

    void Awake() => block = new MaterialPropertyBlock();
    SpriteRenderer burst;
    float age, end;

    public static void Spawn(Transform bubble, List<Vector2[]> shards, List<List<Vector2[]>> edges, Vector2 impact, float colourTurn)
    {
        var go = new GameObject("ShieldShatter");
        go.transform.SetPositionAndRotation(bubble.position, bubble.rotation);
        go.transform.localScale = bubble.lossyScale;
        go.AddComponent<ShieldShatter>().Build(shards, edges, impact, colourTurn);
    }

    void Build(List<Vector2[]> shards, List<List<Vector2[]>> edges, Vector2 impact, float colourTurn)
    {
        Material mat = ShieldBubbleFX.SharedMaterial;
        Material glow = ShieldBubbleFX.AdditiveMaterial;
        int order = ShieldBubbleFX.BaseOrder;
        Vector2 hit = impact * 0.8f;

        burst = MakeSprite(transform, "Burst", ShieldBubbleFX.GlowSprite, glow, order + 3, 1.2f);

        if (shards != null)
            for (int s = 0; s < shards.Count; s++)
            {
                Vector2[] poly = shards[s];
                Vector2 c = AreaCentre(poly);
                var root = new GameObject("Piece").transform;
                root.SetParent(transform, false);
                root.localPosition = c;

                Mesh body = PieceMesh(poly, c, colourTurn);
                meshes.Add(body);
                var views = new List<Renderer>();
                var alphas = new List<float>();
                // the bubble glass, its glow, its shine, then the bright broken edges
                views.Add(MeshPart(root, "Glass", body, mat, order + 0, ShieldBubbleFX.BubbleTexture)); alphas.Add(1f);
                views.Add(MeshPart(root, "Light", body, glow, order + 1, ShieldBubbleFX.BubbleTexture)); alphas.Add(0.45f);
                Mesh shineMesh = PieceMesh(poly, c, 0f); // the shine doesn't turn with the colours
                meshes.Add(shineMesh);
                views.Add(MeshPart(root, "Shine", shineMesh, glow, order + 1, ShieldBubbleFX.ShineTexture)); alphas.Add(0.9f);
                if (edges != null && s < edges.Count)
                {
                    Mesh edgeMesh = ShieldBubbleFX.LineMesh(edges[s], 0.02f, 0.07f, c);
                    meshes.Add(edgeMesh);
                    views.Add(MeshPart(root, "Edges", edgeMesh, glow, order + 2, null)); alphas.Add(1f);
                }

                Vector2 away = c - hit;
                away = away.sqrMagnitude > 1e-4f ? away.normalized : Random.insideUnitCircle.normalized;
                pieces.Add(new Piece
                {
                    tr = root,
                    views = views.ToArray(),
                    alphas = alphas.ToArray(),
                    vel = away * Random.Range(0.9f, 1.4f),
                    spin = Random.Range(12f, 40f) * (Random.value < 0.5f ? -1f : 1f),
                    life = Random.Range(0.5f, 0.6f),
                    drag = 1.2f,
                    gravity = 0.8f,
                    grow = Random.Range(0.04f, 0.1f),
                });
            }

        Color[] sparkColors = { ShieldBubbleFX.Cyan, ShieldBubbleFX.Purple, Color.white };
        int sparks = Random.Range(8, 12);
        for (int i = 0; i < sparks; i++)
        {
            float a = Random.value * Mathf.PI * 2f;
            var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            float size = Random.Range(0.03f, 0.06f);
            SpriteRenderer sr = MakeSprite(transform, "Spark", ShieldBubbleFX.PixelSprite, glow, order + 4, size);
            sr.transform.localPosition = d * Random.Range(0.8f, 1f);
            Color col = sparkColors[Random.Range(0, sparkColors.Length)];
            sr.color = col;
            pieces.Add(new Piece
            {
                tr = sr.transform,
                spark = sr,
                color = col,
                vel = d * Random.Range(1.4f, 2.6f),
                life = Random.Range(0.3f, 0.55f),
                drag = 3f,
                gravity = 1f,
                phase = Random.value * 10f,
            });
        }

        foreach (Piece p in pieces) end = Mathf.Max(end, p.life);
        end += 0.05f;
        UpdatePieces(0f);
    }

    void Update()
    {
        float dt = ShieldBubbleFX.FxDelta();
        age += dt;
        if (age >= end)
        {
            Destroy(gameObject);
            return;
        }
        UpdatePieces(dt);
    }

    void UpdatePieces(float dt)
    {
        float pop = Mathf.Clamp01(age / 0.12f);
        burst.enabled = pop < 1f;
        burst.color = new Color(1f, 1f, 1f, 0.6f * (1f - pop) * (1f - pop));

        foreach (Piece p in pieces)
        {
            p.age += dt;
            float k = Mathf.Clamp01(p.age / p.life);
            p.vel *= Mathf.Exp(-p.drag * dt);
            p.vel += Vector2.down * p.gravity * dt;
            p.tr.localPosition += (Vector3)(p.vel * dt);
            float fade = 1f - ShieldBubbleFX.Smooth(0.3f, 1f, k);
            bool visible = p.age < p.life;
            if (p.spark != null)
            {
                p.spark.enabled = visible;
                Color c = p.color;
                c.a = fade * (0.6f + 0.4f * Mathf.Sin(p.age * 38f + p.phase));
                p.spark.color = c;
                continue;
            }
            p.tr.localRotation = Quaternion.Euler(0f, 0f, p.spin * p.age);
            p.tr.localScale = Vector3.one * (1f + p.grow * k);
            // the broken edges flare bright, then settle
            float edgeHot = 1f + 0.6f * (1f - Mathf.Clamp01(p.age / 0.2f));
            for (int i = 0; i < p.views.Length; i++)
            {
                Renderer r = p.views[i];
                r.enabled = visible;
                r.GetPropertyBlock(block);
                float a = p.alphas[i] * fade * (i == p.views.Length - 1 ? edgeHot : 1f);
                block.SetColor("_Color", new Color(1f, 1f, 1f, a));
                r.SetPropertyBlock(block);
            }
        }
    }

    void OnDestroy()
    {
        foreach (Mesh m in meshes) if (m != null) Destroy(m);
    }

    static SpriteRenderer MakeSprite(Transform parent, string name, Sprite sprite, Material mat, int order, float scale)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localScale = Vector3.one * scale;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sharedMaterial = mat;
        sr.sortingOrder = order;
        return sr;
    }

    Renderer MeshPart(Transform parent, string name, Mesh mesh, Material mat, int order, Texture tex)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.sortingOrder = order;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        block.Clear();
        if (tex != null) block.SetTexture("_MainTex", tex);
        mr.SetPropertyBlock(block);
        return mr;
    }

    /// <summary>
    /// The piece as a mesh around its centre, with UVs that sample the bubble texture where the piece
    /// was, so it looks like a broken-off part of the same bubble.
    /// </summary>
    static Mesh PieceMesh(Vector2[] poly, Vector2 centre, float colourTurn)
    {
        float rim = ShieldBubbleFX.BubbleTexRim;
        Quaternion undo = Quaternion.Euler(0f, 0f, -colourTurn);
        var verts = new Vector3[poly.Length];
        var uvs = new Vector2[poly.Length];
        var cols = new Color[poly.Length];
        for (int i = 0; i < poly.Length; i++)
        {
            verts[i] = poly[i] - centre;
            Vector2 inTex = undo * poly[i];
            uvs[i] = inTex * rim * 0.5f + new Vector2(0.5f, 0.5f);
            cols[i] = Color.white;
        }
        var mesh = new Mesh { name = "ShieldPiece" };
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.colors = cols;
        mesh.triangles = Triangulate(poly);
        mesh.RecalculateBounds();
        return mesh;
    }

    static Vector2 AreaCentre(Vector2[] poly)
    {
        float area = 0f;
        Vector2 c = Vector2.zero;
        for (int i = 0; i < poly.Length; i++)
        {
            Vector2 a = poly[i], b = poly[(i + 1) % poly.Length];
            float cross = a.x * b.y - b.x * a.y;
            area += cross;
            c += (a + b) * cross;
        }
        if (Mathf.Abs(area) < 1e-5f)
        {
            Vector2 sum = Vector2.zero;
            foreach (Vector2 v in poly) sum += v;
            return sum / poly.Length;
        }
        return c / (3f * area);
    }

    /// <summary>Ear-clipping triangulation for a simple polygon (pieces can be a little concave).</summary>
    static int[] Triangulate(Vector2[] poly)
    {
        int n = poly.Length;
        var idx = new List<int>(n);
        float area = 0f;
        for (int i = 0; i < n; i++)
        {
            Vector2 a = poly[i], b = poly[(i + 1) % n];
            area += a.x * b.y - b.x * a.y;
        }
        if (area > 0f) for (int i = 0; i < n; i++) idx.Add(i);
        else for (int i = n - 1; i >= 0; i--) idx.Add(i);

        var tris = new List<int>((n - 2) * 3);
        int guard = n * n;
        while (idx.Count > 3 && guard-- > 0)
        {
            bool clipped = false;
            for (int i = 0; i < idx.Count; i++)
            {
                int i0 = idx[(i + idx.Count - 1) % idx.Count], i1 = idx[i], i2 = idx[(i + 1) % idx.Count];
                Vector2 a = poly[i0], b = poly[i1], c = poly[i2];
                if ((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x) <= 1e-7f) continue; // reflex
                bool inside = false;
                foreach (int j in idx)
                {
                    if (j == i0 || j == i1 || j == i2) continue;
                    if (InTriangle(poly[j], a, b, c)) { inside = true; break; }
                }
                if (inside) continue;
                tris.Add(i0); tris.Add(i1); tris.Add(i2);
                idx.RemoveAt(i);
                clipped = true;
                break;
            }
            if (!clipped) break;
        }
        if (idx.Count == 3) { tris.Add(idx[0]); tris.Add(idx[1]); tris.Add(idx[2]); }
        else // fall back to a fan for whatever is left
            for (int i = 1; i + 1 < idx.Count; i++) { tris.Add(idx[0]); tris.Add(idx[i]); tris.Add(idx[i + 1]); }
        return tris.ToArray();
    }

    static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
        float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
        float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
        bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
        return !(neg && pos);
    }
}
