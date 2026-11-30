using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Draws the <see cref="BasicShield"/>. While the shield is up: a glossy bubble with a cyan-blue-purple
/// rim, a white shine and a slow colour drift. When it takes a hit: it glows bright white and cracks at the
/// same time for about a second, then it breaks into a few pieces of the bubble and small pixel sparks
/// (<see cref="ShieldShatter"/>). Everything (textures, shard meshes) is generated here and drawn with
/// Sprites/Default, which is in the web build, so there are no art files.
/// The object is a billboard in bubble space: rim radius = 1, x right, y up on screen.
/// </summary>
public class ShieldBubbleFX : MonoBehaviour
{
    public static readonly Color Cyan = new Color(0.043f, 0.898f, 1f);   // UITheme ElectricCyan
    public static readonly Color Blue = new Color(0.30f, 0.52f, 1f);
    public static readonly Color Purple = new Color(0.72f, 0.38f, 1f);

    const float TexRim = 0.78f;      // rim radius inside the bubble textures (the rest is outer glow)
    const float RingTexRadius = 0.9f;
    const float PopTime = 0.38f;
    public const float FlashTime = 0.45f;
    public const int BaseOrder = 20;

    static Sprite bubbleSprite, shineSprite, glowSprite, ringSprite, pixelSprite;
    static Material material, additive;

    Transform body;
    SpriteRenderer bubble, bubbleLight, shine, whiteGlow, impactGlow, ring;
    MeshRenderer cracksThin, cracksRing;
    MaterialPropertyBlock block;

    enum State { Up, Flashing, Hidden }
    State state = State.Hidden;
    float t, popT = 99f;
    Vector2 impact;
    List<Vector2[]> shards;
    List<List<Vector2[]>> shardEdges;
    List<Vector2[]> crackCuts, crackBranches;
    float shownCuts = -1f, shownBranches = -1f;

    public static ShieldBubbleFX Create()
    {
        EnsureArt();
        var go = new GameObject("ShieldBubble");
        var fx = go.AddComponent<ShieldBubbleFX>();
        fx.Build();
        go.SetActive(false);
        return fx;
    }

    /// <summary>Shows the bubble; with <paramref name="pop"/> it pops in.</summary>
    public void Show(bool pop)
    {
        state = State.Up;
        popT = pop ? 0f : 99f;
        gameObject.SetActive(true);
        SetFlashParts(false);
        bubble.enabled = bubbleLight.enabled = shine.enabled = true;
        body.localScale = Vector3.one;
        AnimateUp();
    }

    public void Hide()
    {
        state = State.Hidden;
        gameObject.SetActive(false);
    }

    /// <summary>White flash, then shatter. <paramref name="impactOnRim"/> is where the hit lands.</summary>
    public void Break(Vector2 impactOnRim)
    {
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        state = State.Flashing;
        t = 0f;
        impact = impactOnRim.sqrMagnitude > 0.0001f ? impactOnRim.normalized : new Vector2(0.7071f, 0.7071f);
        bubble.enabled = shine.enabled = true;
        ring.enabled = false;
        BuildCracks();
        impactGlow.transform.localPosition = (Vector3)(impact * 0.8f);
        SetFlashParts(true);
        AnimateFlash();
    }

    void Update()
    {
        float dt = FxDelta();
        t += dt;
        popT += dt;
        if (state == State.Up) AnimateUp();
        else if (state == State.Flashing)
        {
            if (t >= FlashTime) Shatter();
            else AnimateFlash();
        }
    }

    /// <summary>Game time, but never slower than half speed, and stopped while the game is paused.</summary>
    public static float FxDelta() => Time.timeScale <= 0f ? 0f : Mathf.Max(Time.deltaTime, Time.unscaledDeltaTime * 0.5f);

    // ---------------------------------------------------------------- while up

    void AnimateUp()
    {
        float now = Time.unscaledTime;
        float breathe = 1f + 0.018f * Mathf.Sin(now * 3.1f);
        float pop = 1f;
        float fadeIn = 1f;
        if (popT < PopTime)
        {
            float p = popT / PopTime;
            pop = Mathf.LerpUnclamped(0.55f, 1f, EaseOutBack(p));
            fadeIn = Mathf.Clamp01(p * 3f);
            ring.enabled = true;
            ring.transform.localScale = Vector3.one * (1f / RingTexRadius) * Mathf.Lerp(0.9f, 1.5f, EaseOut(p));
            ring.color = new Color(0.45f, 0.9f, 1f, (1f - p) * 0.9f);
        }
        else ring.enabled = false;

        body.localScale = Vector3.one * breathe * pop;
        bubble.transform.localRotation = Quaternion.Euler(0f, 0f, now * 14f); // the colours drift round the rim
        bubbleLight.transform.localRotation = bubble.transform.localRotation;
        bubble.color = new Color(1f, 1f, 1f, fadeIn * (0.93f + 0.07f * Mathf.Sin(now * 2.3f)));
        bubbleLight.color = new Color(1f, 1f, 1f, fadeIn * (0.4f + 0.12f * Mathf.Sin(now * 2.3f + 0.6f)));
        shine.color = new Color(1f, 1f, 1f, fadeIn * (0.88f + 0.12f * Mathf.Sin(now * 1.7f + 1f)));
    }

    // ---------------------------------------------------------------- hit flash

    void AnimateFlash()
    {
        float wobble = 1f + 0.07f * Mathf.Exp(-t * 7f) * Mathf.Cos(t * 30f);
        body.localScale = Vector3.one * wobble;

        float flicker = 0.92f + 0.08f * Mathf.Sin(t * 55f);
        float glowA = t < 0.04f ? t / 0.04f : Mathf.Lerp(1f, 0.6f, (t - 0.04f) / (FlashTime - 0.04f));
        whiteGlow.color = new Color(1f, 1f, 1f, glowA * 0.7f * flicker);
        bubble.color = shine.color = Color.white;
        bubbleLight.color = new Color(1f, 1f, 1f, 0.5f + 0.5f * glowA);

        // A soft bright glow where it was hit, and the cracks spread at the same time.
        float grow = EaseOut(Mathf.Clamp01(t / 0.06f));
        impactGlow.transform.localScale = Vector3.one * (0.4f + 0.25f * grow);
        impactGlow.color = new Color(0.95f, 0.93f, 1f, 0.9f * grow * (1f - Smooth(0.2f, FlashTime, t)));
        // The cracks run out from the hit across the bubble, then split off to the sides.
        GrowCracks(cracksThin, crackCuts, EaseOut(Mathf.Clamp01(t / 0.27f)), ref shownCuts, 0.024f, 0.09f);
        GrowCracks(cracksRing, crackBranches, EaseOut(Mathf.Clamp01((t - 0.15f) / 0.2f)), ref shownBranches, 0.015f, 0.06f);
        Tint(cracksThin, Color.white);
        Tint(cracksRing, Color.white);
    }

    void Shatter()
    {
        ShieldShatter.Spawn(transform, shards, shardEdges, impact, bubble.transform.localEulerAngles.z);
        Hide();
    }

    void SetFlashParts(bool on)
    {
        whiteGlow.enabled = impactGlow.enabled = on;
        cracksThin.enabled = cracksRing.enabled = on;
        if (on) ring.enabled = false;
    }

    // ---------------------------------------------------------------- building

    void Build()
    {
        body = new GameObject("Body").transform;
        body.SetParent(transform, false);
        bubble = MakeSprite("Bubble", bubbleSprite, 0, 1f / TexRim, false);
        bubbleLight = MakeSprite("BubbleLight", bubbleSprite, 1, 1f / TexRim, true); // makes the rim glow
        shine = MakeSprite("Shine", shineSprite, 2, 1f / TexRim, true);
        whiteGlow = MakeSprite("WhiteGlow", glowSprite, 3, 1.22f, true);
        ring = MakeSprite("PopRing", ringSprite, 4, 1f / RingTexRadius, true);
        cracksThin = MakeMesh("Cracks", 5);
        cracksRing = MakeMesh("CracksAcross", 5);
        impactGlow = MakeSprite("ImpactGlow", glowSprite, 7, 1f, true);
        SetFlashParts(false);
        ring.enabled = false;
    }

    SpriteRenderer MakeSprite(string name, Sprite sprite, int order, float scale, bool glow)
    {
        var go = new GameObject(name);
        go.transform.SetParent(body, false);
        go.transform.localScale = Vector3.one * scale;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sharedMaterial = glow ? additive : material;
        sr.sortingOrder = BaseOrder + order;
        sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        sr.receiveShadows = false;
        return sr;
    }

    MeshRenderer MakeMesh(string name, int order)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(body, false);
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = additive;
        mr.sortingOrder = BaseOrder + order;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return mr;
    }

    void Tint(Renderer r, Color c)
    {
        if (block == null) block = new MaterialPropertyBlock();
        r.GetPropertyBlock(block);
        block.SetColor("_Color", c);
        r.SetPropertyBlock(block);
    }

    /// <summary>
    /// Plans the break: 5 to 7 jagged cracks run from the hit across the bubble to the rim, with a few
    /// short side branches. The cracks are also the cut lines, so each piece is a section of the bubble
    /// between two cracks and the rim.
    /// </summary>
    void BuildCracks()
    {
        shards = new List<Vector2[]>();
        shardEdges = new List<List<Vector2[]>>();
        var cuts = new List<Vector2[]>();
        var branches = new List<Vector2[]>();
        Vector2 p = impact * 0.8f;
        float hitAngle = Mathf.Atan2(impact.y, impact.x);
        int count = Random.Range(5, 8);
        float step = Mathf.PI * 2f / count;
        float offset = Random.Range(0.3f, 0.7f);
        var ends = new float[count];
        for (int i = 0; i < count; i++)
        {
            ends[i] = hitAngle + (i + offset) * step + Random.Range(-0.18f, 0.18f) * step;
            cuts.Add(JaggedLine(p, new Vector2(Mathf.Cos(ends[i]), Mathf.Sin(ends[i])), 0.06f));
        }

        for (int i = 0; i < count; i++)
        {
            Vector2[] a = cuts[i], b = cuts[(i + 1) % count];
            float a0 = ends[i], a1 = ends[(i + 1) % count];
            while (a1 <= a0) a1 += Mathf.PI * 2f;
            var poly = new List<Vector2>(a); // p .. rim
            int arc = Mathf.Max(2, Mathf.CeilToInt((a1 - a0) / 0.1f));
            for (int k = 1; k < arc; k++)
            {
                float ang = Mathf.Lerp(a0, a1, k / (float)arc);
                poly.Add(new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)));
            }
            for (int k = b.Length - 1; k >= 1; k--) poly.Add(b[k]); // rim .. next to p
            shards.Add(poly.ToArray());
            shardEdges.Add(new List<Vector2[]> { a, b });
        }

        // Side branches off the main cracks, like the glass splitting further.
        foreach (Vector2[] cut in cuts)
        {
            int n = Random.Range(1, 3);
            for (int k = 0; k < n; k++)
            {
                int at = Random.Range(1, cut.Length - 1);
                Vector2 dir = (cut[at + 1] - cut[at]).normalized;
                float turn = Random.Range(30f, 60f) * (Random.value < 0.5f ? -1f : 1f);
                Vector2 bd = Quaternion.Euler(0f, 0f, turn) * dir;
                Vector2 end = cut[at] + bd * Random.Range(0.14f, 0.3f);
                if (end.sqrMagnitude > 0.95f * 0.95f) end = end.normalized * 0.95f;
                branches.Add(JaggedSegment(cut[at], end, 3, 0.03f));
            }
        }

        crackCuts = cuts;
        crackBranches = branches;
        shownCuts = shownBranches = -1f;
        GrowCracks(cracksThin, crackCuts, 0f, ref shownCuts, 0.024f, 0.09f);
        GrowCracks(cracksRing, crackBranches, 0f, ref shownBranches, 0.015f, 0.06f);
    }

    /// <summary>A crack from p to the rim in direction (end on the rim), zig-zagging a little.</summary>
    static Vector2[] JaggedLine(Vector2 p, Vector2 rimPoint, float jag)
    {
        float len = (rimPoint - p).magnitude;
        int segs = Mathf.Max(3, Mathf.CeilToInt(len / 0.14f));
        return JaggedSegment(p, rimPoint, segs, jag);
    }

    static Vector2[] JaggedSegment(Vector2 a, Vector2 b, int segs, float jag)
    {
        var pts = new Vector2[segs + 1];
        Vector2 side = new Vector2(-(b - a).y, (b - a).x).normalized;
        for (int k = 0; k <= segs; k++)
        {
            float f = k / (float)segs;
            pts[k] = Vector2.Lerp(a, b, f);
            if (k > 0 && k < segs) pts[k] += side * Random.Range(-jag, jag);
        }
        return pts;
    }

    /// <summary>Shows each crack line up to <paramref name="amount"/> (0 to 1) of its length.</summary>
    void GrowCracks(MeshRenderer target, List<Vector2[]> lines, float amount, ref float shown, float width, float glowWidth)
    {
        if (lines == null || Mathf.Abs(amount - shown) < 0.01f) return;
        shown = amount;
        var cut = new List<Vector2[]>(lines.Count);
        foreach (Vector2[] line in lines)
        {
            float total = 0f;
            for (int i = 0; i + 1 < line.Length; i++) total += (line[i + 1] - line[i]).magnitude;
            float left = total * amount;
            var pts = new List<Vector2> { line[0] };
            for (int i = 0; i + 1 < line.Length && left > 0f; i++)
            {
                float seg = (line[i + 1] - line[i]).magnitude;
                pts.Add(seg <= left ? line[i + 1] : Vector2.Lerp(line[i], line[i + 1], left / seg));
                left -= seg;
            }
            if (pts.Count > 1) cut.Add(pts.ToArray());
        }
        SetMesh(target, LineMesh(cut, width, glowWidth));
    }

    void SetMesh(MeshRenderer target, Mesh mesh)
    {
        MeshFilter mf = target.GetComponent<MeshFilter>();
        if (mf.sharedMesh != null) Destroy(mf.sharedMesh);
        mf.sharedMesh = mesh;
    }

    /// <summary>Bright thin crack lines with a soft glow under them, offset by <paramref name="shift"/>.</summary>
    public static Mesh LineMesh(List<Vector2[]> lines, float width, float glowWidth, Vector2 shift = default)
    {
        var verts = new List<Vector3>();
        var cols = new List<Color>();
        var tris = new List<int>();
        var glow = new Color(0.55f, 0.75f, 1f, 0.4f);
        var core = new Color(0.95f, 0.97f, 1f, 1f);
        foreach (Vector2[] line in lines)
            for (int i = 0; i + 1 < line.Length; i++) AddSegment(verts, cols, tris, line[i] - shift, line[i + 1] - shift, glowWidth, glow);
        foreach (Vector2[] line in lines)
            for (int i = 0; i + 1 < line.Length; i++) AddSegment(verts, cols, tris, line[i] - shift, line[i + 1] - shift, width, core);
        var mesh = new Mesh { name = "ShieldCracks" };
        mesh.SetVertices(verts);
        mesh.SetColors(cols);
        mesh.SetTriangles(tris, 0);
        return mesh;
    }

    static void AddSegment(List<Vector3> verts, List<Color> cols, List<int> tris, Vector2 a, Vector2 b, float width, Color c)
    {
        Vector2 dir = b - a;
        if (dir.sqrMagnitude < 1e-6f) return;
        Vector2 n = new Vector2(-dir.y, dir.x).normalized * width * 0.5f;
        Vector2 ext = dir.normalized * width * 0.5f; // overlap the joints
        Color edge = new Color(c.r, c.g, c.b, 0f);
        int i = verts.Count;
        // centre line bright, edges fade out
        verts.Add(a - ext); verts.Add(b + ext);
        verts.Add(a - ext + n); verts.Add(b + ext + n);
        verts.Add(a - ext - n); verts.Add(b + ext - n);
        cols.Add(c); cols.Add(c); cols.Add(edge); cols.Add(edge); cols.Add(edge); cols.Add(edge);
        tris.AddRange(new[] { i, i + 2, i + 3, i, i + 3, i + 1, i, i + 1, i + 5, i, i + 5, i + 4 });
    }

    // ---------------------------------------------------------------- shared art

    /// <summary>The rim colour at a direction: cyan top-left, blue, purple bottom-right.</summary>
    public static Color RimColor(Vector2 dir)
    {
        float g = 0.5f - 0.5f * Vector2.Dot(dir, new Vector2(-0.7071f, 0.7071f));
        return g < 0.5f ? Color.Lerp(Cyan, Blue, g * 2f) : Color.Lerp(Blue, Purple, (g - 0.5f) * 2f);
    }

    public static Material SharedMaterial { get { EnsureArt(); return material; } }
    public static Material AdditiveMaterial { get { EnsureArt(); return additive; } }
    public static Texture2D BubbleTexture { get { EnsureArt(); return bubbleSprite.texture; } }
    public static Texture2D ShineTexture { get { EnsureArt(); return shineSprite.texture; } }
    public static float BubbleTexRim => TexRim;
    public static Sprite GlowSprite { get { EnsureArt(); return glowSprite; } }
    public static Sprite RingSprite { get { EnsureArt(); return ringSprite; } }
    public static Sprite PixelSprite { get { EnsureArt(); return pixelSprite; } }
    public static float RingSpriteRadius => RingTexRadius;

    static void EnsureArt()
    {
        if (material != null) return;
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        material = new Material(shader) { name = "ShieldFX" };
        // Light (flash, glows, sparks) adds onto the scene; the material in Resources keeps its shader in the build.
        additive = Resources.Load<Material>("ShieldAdditive");
        if (additive == null) additive = material;

        bubbleSprite = MakeSprite(512, BubblePixel, "ShieldBubble");
        shineSprite = MakeSprite(256, ShinePixel, "ShieldShine");
        glowSprite = MakeSprite(128, GlowPixel, "ShieldGlow");
        ringSprite = MakeSprite(256, RingPixel, "ShieldRing");

        var px = new Texture2D(4, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "ShieldPixel" };
        var white = new Color32[16];
        for (int i = 0; i < 16; i++) white[i] = new Color32(255, 255, 255, 255);
        px.SetPixels32(white);
        px.Apply(false, true);
        pixelSprite = Sprite.Create(px, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f, 0, SpriteMeshType.FullRect);
    }

    delegate Color PixelFn(float u, float v);

    /// <summary>A square texture drawn by <paramref name="fn"/> over -1..1, as a sprite 2 units wide.</summary>
    static Sprite MakeSprite(int size, PixelFn fn, string name)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Trilinear,
            name = name,
        };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = (y + 0.5f) / size * 2f - 1f;
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                pixels[y * size + x] = fn(u, v);
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply(true, true);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size / 2f, 0, SpriteMeshType.FullRect);
    }

    // Colours stay set where alpha is 0, so filtering never pulls in a dark fringe.

    static Color BubblePixel(float u, float v)
    {
        float len = Mathf.Sqrt(u * u + v * v);
        float r = len / TexRim;
        Vector2 dir = len > 1e-4f ? new Vector2(u, v) / len : Vector2.up;
        Color c = RimColor(dir);

        float fill = r <= 1f ? 0.04f + 0.26f * Mathf.Pow(r, 4f) + 0.22f * Smooth(0.82f, 1f, r) : 0f;
        float inner = Gauss(r - 0.925f, 0.012f) * 0.25f;
        float rim = Gauss(r - 1f, 0.013f);
        float glow = Mathf.Exp(-Mathf.Abs(r - 1f) / (r > 1f ? 0.07f : 0.035f)) * 0.6f;
        float a = 1f - (1f - fill) * (1f - inner) * (1f - rim) * (1f - glow);
        a *= 1f - Smooth(0.93f, 1f, len); // nothing reaches the square's edge

        Color col = Color.Lerp(c, Color.white, Mathf.Clamp01(rim * 0.7f + inner * 0.4f));
        col.a = a;
        return col;
    }

    static Color ShinePixel(float u, float v)
    {
        float x = u / TexRim, y = v / TexRim;
        float r = Mathf.Sqrt(x * x + y * y);
        float ang = Mathf.Atan2(y, x) * Mathf.Rad2Deg;

        // a crescent of light along the upper-left inside of the rim
        float crescent = Gauss(r - 0.855f, 0.04f) * Gauss(AngleDelta(ang, 138f), 30f) * 0.85f;
        // a soft oval reflection below it
        float ex = x + 0.40f, ey = y - 0.44f;
        float rx = (ex + ey) * 0.7071f, ry = (ey - ex) * 0.7071f;
        float oval = Mathf.Exp(-(rx * rx / (0.10f * 0.10f) + ry * ry / (0.045f * 0.045f))) * 0.5f;
        // a small bright dot
        float dx = x + 0.66f, dy = y - 0.2f;
        float dot = Mathf.Exp(-(dx * dx + dy * dy) / (0.032f * 0.032f)) * 0.9f;
        // faint reflected light on the lower right
        float back = Gauss(r - 0.9f, 0.03f) * Gauss(AngleDelta(ang, -45f), 28f) * 0.3f;

        float a = 1f - (1f - crescent) * (1f - oval) * (1f - dot) * (1f - back);
        return new Color(1f, 1f, 1f, a);
    }

    static Color GlowPixel(float u, float v)
    {
        float r2 = u * u + v * v;
        float a = Mathf.Clamp01((Mathf.Exp(-4f * r2) - Mathf.Exp(-4f)) / (1f - Mathf.Exp(-4f)));
        return new Color(1f, 1f, 1f, a);
    }

    static Color RingPixel(float u, float v)
    {
        float len = Mathf.Sqrt(u * u + v * v);
        float a = Gauss(len - RingTexRadius, 0.022f) + 0.35f * Gauss(len - RingTexRadius, 0.07f);
        return new Color(1f, 1f, 1f, Mathf.Clamp01(a));
    }

    // ---------------------------------------------------------------- maths

    static float Gauss(float x, float s) => Mathf.Exp(-(x * x) / (s * s));
    static float AngleDelta(float a, float b) => Mathf.DeltaAngle(a, b);
    public static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));
    public static float EaseOut(float p) => 1f - (1f - p) * (1f - p);

    static float EaseOutBack(float p)
    {
        const float c1 = 1.9f, c3 = c1 + 1f;
        float q = p - 1f;
        return 1f + c3 * q * q * q + c1 * q * q;
    }
}
