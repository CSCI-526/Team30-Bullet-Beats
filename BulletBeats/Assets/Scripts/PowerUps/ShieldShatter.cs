using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The broken <see cref="BasicShield"/> bubble: glass shards that burst out from the hit, tumble, fall
/// and fade, a few small pixel sparks, and a quick white pop with a shockwave ring. It stays where the
/// shield broke (it doesn't follow the ship) and removes itself when done. Made by <see cref="ShieldBubbleFX"/>.
/// </summary>
public class ShieldShatter : MonoBehaviour
{
    class Piece
    {
        public Transform tr;
        public Renderer view;
        public SpriteRenderer sprite; // sparks
        public Color color;
        public Vector2 vel;
        public float spin, life, age, size, drag, gravity, phase;
    }

    const float BurstTime = 0.32f;
    readonly List<Piece> pieces = new List<Piece>();
    readonly List<Mesh> meshes = new List<Mesh>();
    readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
    SpriteRenderer burst, shock;
    float age, end;

    public static void Spawn(Transform bubble, List<Vector2[]> shards, Vector2 impact, float colourTurn)
    {
        var go = new GameObject("ShieldShatter");
        go.transform.SetPositionAndRotation(bubble.position, bubble.rotation);
        go.transform.localScale = bubble.lossyScale;
        go.AddComponent<ShieldShatter>().Build(shards, impact, colourTurn);
    }

    void Build(List<Vector2[]> shards, Vector2 impact, float colourTurn)
    {
        Material mat = ShieldBubbleFX.SharedMaterial;
        Material glow = ShieldBubbleFX.AdditiveMaterial;
        int order = ShieldBubbleFX.BaseOrder;
        Vector2 crackOrigin = impact * 0.42f;
        Quaternion turn = Quaternion.Euler(0f, 0f, colourTurn);

        burst = MakeSprite("Burst", ShieldBubbleFX.GlowSprite, glow, order + 2, 1.3f);
        shock = MakeSprite("Shock", ShieldBubbleFX.RingSprite, glow, order + 3, 1f / ShieldBubbleFX.RingSpriteRadius);

        if (shards != null)
            foreach (Vector2[] poly in shards)
            {
                Vector2 c = Centroid(poly);
                // the colour the bubble had at that spot (its gradient drifts round)
                Vector2 dirInTex = Quaternion.Inverse(turn) * (c.sqrMagnitude > 1e-4f ? c.normalized : Vector2.up);
                Color col = ShieldBubbleFX.RimColor(dirInTex);
                var go = new GameObject("Shard", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(transform, false);
                go.transform.localPosition = c;
                Mesh mesh = ShardMesh(poly, c, col);
                meshes.Add(mesh);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.sortingOrder = order + 1;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;

                Vector2 away = c - crackOrigin;
                away = away.sqrMagnitude > 1e-4f ? away.normalized : Random.insideUnitCircle.normalized;
                pieces.Add(new Piece
                {
                    tr = go.transform,
                    view = mr,
                    color = Color.white,
                    vel = away * Random.Range(1.3f, 2.6f) + Vector2.up * Random.Range(0.2f, 0.7f),
                    spin = Random.Range(70f, 300f) * (Random.value < 0.5f ? -1f : 1f),
                    life = Random.Range(1.0f, 1.45f),
                    size = 1f,
                    drag = 2.2f,
                    gravity = 3.4f,
                });
            }

        Color[] sparkColors = { ShieldBubbleFX.Cyan, ShieldBubbleFX.Purple, Color.white, new Color(0.6f, 0.85f, 1f) };
        int sparks = Random.Range(16, 22);
        for (int i = 0; i < sparks; i++)
        {
            float a = Random.value * Mathf.PI * 2f;
            var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            float size = Random.Range(0.035f, 0.075f);
            SpriteRenderer sr = MakeSprite("Spark", ShieldBubbleFX.PixelSprite, glow, order + 4, size);
            sr.transform.localPosition = d * Random.Range(0.55f, 1f);
            Color col = sparkColors[Random.Range(0, sparkColors.Length)];
            sr.color = col;
            pieces.Add(new Piece
            {
                tr = sr.transform,
                sprite = sr,
                color = col,
                vel = d * Random.Range(2f, 4.5f),
                life = Random.Range(0.45f, 0.95f),
                size = size,
                drag = 3f,
                gravity = 1.6f,
                phase = Random.value * 10f,
            });
        }

        foreach (Piece p in pieces) end = Mathf.Max(end, p.life);
        end = Mathf.Max(end, BurstTime) + 0.05f;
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
        float b = Mathf.Clamp01(age / BurstTime);
        float pop = Mathf.Clamp01(age / 0.16f); // a short white pop, gone before the shards spread
        burst.enabled = pop < 1f;
        burst.color = new Color(1f, 1f, 1f, 0.8f * (1f - pop) * (1f - pop));
        burst.transform.localScale = Vector3.one * Mathf.Lerp(1.1f, 1.4f, ShieldBubbleFX.EaseOut(pop));
        shock.enabled = b < 1f;
        shock.color = new Color(0.45f, 0.9f, 1f, 0.9f * (1f - b));
        shock.transform.localScale = Vector3.one * (1f / ShieldBubbleFX.RingSpriteRadius) * Mathf.Lerp(1f, 1.75f, ShieldBubbleFX.EaseOut(b));

        foreach (Piece p in pieces)
        {
            p.age += dt;
            float k = Mathf.Clamp01(p.age / p.life);
            p.vel *= Mathf.Exp(-p.drag * dt);
            p.vel += Vector2.down * p.gravity * dt;
            p.tr.localPosition += (Vector3)(p.vel * dt);
            float fade = 1f - ShieldBubbleFX.Smooth(0.45f, 1f, k);
            if (p.sprite != null)
            {
                bool visible = p.age < p.life;
                p.sprite.enabled = visible;
                float blink = 0.6f + 0.4f * Mathf.Sin(p.age * 38f + p.phase);
                Color c = p.color;
                c.a = fade * blink;
                p.sprite.color = c;
            }
            else
            {
                p.tr.localRotation = Quaternion.Euler(0f, 0f, p.spin * p.age);
                p.tr.localScale = Vector3.one * Mathf.Lerp(1f, 0.7f, k);
                // a white-hot glint as they fly off, then their own colour
                float hot = 1f - Mathf.Clamp01(p.age / 0.15f);
                p.view.GetPropertyBlock(block);
                block.SetColor("_Color", new Color(1f, 1f, 1f, fade) + new Color(hot, hot, hot, 0f) * 0.3f);
                p.view.SetPropertyBlock(block);
                p.view.enabled = p.age < p.life;
            }
        }
    }

    void OnDestroy()
    {
        foreach (Mesh m in meshes) if (m != null) Destroy(m);
    }

    SpriteRenderer MakeSprite(string name, Sprite sprite, Material mat, int order, float scale)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.localScale = Vector3.one * scale;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sharedMaterial = mat;
        sr.sortingOrder = order;
        return sr;
    }

    static Vector2 Centroid(Vector2[] poly)
    {
        Vector2 sum = Vector2.zero;
        foreach (Vector2 v in poly) sum += v;
        return sum / poly.Length;
    }

    /// <summary>
    /// A glass shard around its centre: a see-through tinted middle and a bright bevelled edge.
    /// </summary>
    static Mesh ShardMesh(Vector2[] poly, Vector2 centre, Color col)
    {
        int n = poly.Length;
        var verts = new Vector3[1 + n * 2];
        var cols = new Color[verts.Length];
        var tris = new List<int>();
        verts[0] = Vector3.zero;
        cols[0] = Tone(col, 0.35f, 0.32f);
        for (int i = 0; i < n; i++)
        {
            Vector2 pt = poly[i] - centre;
            float d = pt.magnitude;
            Vector2 inset = d > 1e-4f ? pt - pt / d * Mathf.Min(0.04f, d * 0.4f) : pt;
            // the parts that were the bubble's rim are the brightest
            bool onRim = poly[i].sqrMagnitude > 0.97f * 0.97f;
            verts[1 + i] = pt;
            verts[1 + n + i] = inset;
            cols[1 + i] = onRim ? Tone(col, 0.35f, 1f) : Tone(col, 0.6f, 0.95f);
            cols[1 + n + i] = Tone(col, 0.05f, 0.6f);
        }
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            int o0 = 1 + i, o1 = 1 + j, i0 = 1 + n + i, i1 = 1 + n + j;
            tris.Add(0); tris.Add(i0); tris.Add(i1);          // tinted glass
            tris.Add(o0); tris.Add(o1); tris.Add(i1);          // bright edge
            tris.Add(o0); tris.Add(i1); tris.Add(i0);
        }
        var mesh = new Mesh { name = "ShieldShard" };
        mesh.vertices = verts;
        mesh.colors = cols;
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    static Color Tone(Color c, float towardWhite, float alpha)
    {
        Color t = Color.Lerp(c, Color.white, towardWhite);
        t.a = alpha;
        return t;
    }
}
