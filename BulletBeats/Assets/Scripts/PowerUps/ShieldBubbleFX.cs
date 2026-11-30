using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Draws the <see cref="BasicShield"/>. While the shield is up: a glossy bubble with a cyan-blue-purple
/// rim, a white shine and a slow colour drift. When it takes a hit: a bright white flash with spikes and
/// cracks for about a second, then it shatters into glass shards and small pixel sparks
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
    public const float FlashTime = 0.9f;
    public const int BaseOrder = 20;

    static Sprite bubbleSprite, shineSprite, glowSprite, starSprite, ringSprite, pixelSprite;
    static Material material, additive;

    Transform body;
    SpriteRenderer bubble, bubbleLight, shine, whiteGlow, impactStar, impactGlow, ring;
    MeshRenderer spikes, cracksThin, cracksRing;
    readonly MaterialPropertyBlock block = new MaterialPropertyBlock();

    enum State { Up, Flashing, Hidden }
    State state = State.Hidden;
    float t, popT = 99f, spikeSpin;
    Vector2 impact;
    List<Vector2[]> shards;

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
        BuildSpikes();
        impactStar.transform.localPosition = impactGlow.transform.localPosition = (Vector3)(impact * 0.98f);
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
        float glowA = t < 0.05f ? t / 0.05f : Mathf.Lerp(1f, 0.45f, (t - 0.05f) / (FlashTime - 0.05f));
        whiteGlow.color = new Color(1f, 1f, 1f, glowA * 0.7f * flicker);
        bubble.color = shine.color = Color.white;
        bubbleLight.color = new Color(1f, 1f, 1f, 0.5f + 0.5f * glowA);

        float grow = EaseOut(Mathf.Clamp01(t / 0.09f));
        float spikeFade = 1f - Smooth(0.35f, 0.8f, t);
        spikeSpin += FxDelta() * 18f;
        spikes.transform.localRotation = Quaternion.Euler(0f, 0f, spikeSpin);
        spikes.transform.localScale = Vector3.one * Mathf.Lerp(0.85f, 1f, grow);
        Tint(spikes, new Color(1f, 1f, 1f, grow * spikeFade));

        float starScale = t < 0.07f ? 1.5f * EaseOut(t / 0.07f) : Mathf.Lerp(1.5f, 0.8f, (t - 0.07f) / (FlashTime - 0.07f));
        impactStar.transform.localScale = Vector3.one * starScale;
        impactStar.transform.localRotation = Quaternion.Euler(0f, 0f, 12f + t * 35f);
        impactStar.color = new Color(1f, 1f, 1f, 1f - Smooth(0.45f, FlashTime, t));
        impactGlow.transform.localScale = Vector3.one * (0.45f + 0.3f * grow);
        impactGlow.color = new Color(0.92f, 0.9f, 1f, 0.95f * (1f - Smooth(0.1f, 0.6f, t)));

        // Cracks run out from the hit, then across.
        Tint(cracksThin, new Color(1f, 1f, 1f, Smooth(0.28f, 0.4f, t)));
        Tint(cracksRing, new Color(1f, 1f, 1f, Smooth(0.5f, 0.62f, t)));
    }

    void Shatter()
    {
        ShieldShatter.Spawn(transform, shards, impact, bubble.transform.localEulerAngles.z);
        Hide();
    }

    void SetFlashParts(bool on)
    {
        whiteGlow.enabled = impactStar.enabled = impactGlow.enabled = on;
        spikes.enabled = cracksThin.enabled = cracksRing.enabled = on;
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
        spikes = MakeMesh("Spikes", 6);
        impactGlow = MakeSprite("ImpactGlow", glowSprite, 7, 1f, true);
        impactStar = MakeSprite("ImpactStar", starSprite, 8, 1f, true);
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
        r.GetPropertyBlock(block);
        block.SetColor("_Color", c);
        r.SetPropertyBlock(block);
    }

    /// <summary>
    /// Cuts the disc into glass pieces around a point just inside the hit: rays out from it, then a
    /// jagged ring across the rays, with long outer pieces split once more. Crack lines follow the cuts.
    /// </summary>
    void BuildCracks()
    {
        shards = new List<Vector2[]>();
        var rayLines = new List<Vector2[]>();
        var acrossLines = new List<Vector2[]>();
        Vector2 p = impact * 0.42f;
        int rays = Random.Range(8, 11);
        float step = Mathf.PI * 2f / rays;
        float start = Random.value * step;
        var angles = new float[rays + 1];
        var cuts = new float[rays + 1];
        for (int i = 0; i < rays; i++)
        {
            angles[i] = start + i * step + Random.Range(-0.28f, 0.28f) * step;
            cuts[i] = Random.Range(0.4f, 0.62f);
        }
        angles[rays] = angles[0] + Mathf.PI * 2f;
        cuts[rays] = cuts[0];

        for (int i = 0; i < rays; i++)
        {
            float a0 = angles[i], a1 = angles[i + 1];
            int m = Mathf.Max(2, Mathf.CeilToInt((a1 - a0) / 0.16f));
            var inner = new Vector2[m + 1];
            var outer = new Vector2[m + 1];
            for (int k = 0; k <= m; k++)
            {
                float f = k / (float)m;
                float a = Mathf.Lerp(a0, a1, f);
                var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                float len = RimDistance(p, d);
                float cut = Mathf.Lerp(cuts[i], cuts[i + 1], f);
                if (k > 0 && k < m) cut += Random.Range(-0.05f, 0.05f);
                inner[k] = p + d * len * cut;
                outer[k] = p + d * len;
            }

            var innerPiece = new Vector2[m + 2];
            innerPiece[0] = p;
            for (int k = 0; k <= m; k++) innerPiece[k + 1] = inner[k];
            shards.Add(innerPiece);
            rayLines.Add(new[] { p, inner[0], outer[0] });
            acrossLines.Add(inner);

            // Long outer pieces (far from the hit) break once more down the middle.
            float outerSize = (outer[0] - outer[m]).magnitude;
            if (m >= 4 && outerSize > 0.75f)
            {
                int mid = m / 2;
                mid = Mathf.Clamp(mid + Random.Range(-1, 2), 1, m - 1);
                shards.Add(Strip(inner, outer, 0, mid));
                shards.Add(Strip(inner, outer, mid, m));
                acrossLines.Add(new[] { inner[mid], Vector2.Lerp(inner[mid], outer[mid], 0.5f) + Random.insideUnitCircle * 0.04f, outer[mid] });
            }
            else shards.Add(Strip(inner, outer, 0, m));
        }

        SetLines(cracksThin, rayLines, 0.022f, 0.075f);
        SetLines(cracksRing, acrossLines, 0.018f, 0.06f);
    }

    static Vector2[] Strip(Vector2[] inner, Vector2[] outer, int from, int to)
    {
        var poly = new List<Vector2>();
        for (int k = from; k <= to; k++) poly.Add(inner[k]);
        for (int k = to; k >= from; k--) poly.Add(outer[k]);
        return poly.ToArray();
    }

    /// <summary>Distance from p (inside the unit circle) along direction d to the rim.</summary>
    static float RimDistance(Vector2 p, Vector2 d)
    {
        float b = Vector2.Dot(p, d);
        return -b + Mathf.Sqrt(Mathf.Max(0f, b * b - (p.sqrMagnitude - 1f)));
    }

    /// <summary>Bright thin crack lines with a soft cyan glow under them.</summary>
    static void SetLines(MeshRenderer target, List<Vector2[]> lines, float width, float glowWidth)
    {
        var verts = new List<Vector3>();
        var cols = new List<Color>();
        var tris = new List<int>();
        var glow = new Color(Cyan.r, Cyan.g, Cyan.b, 0.35f);
        var core = new Color(0.9f, 0.98f, 1f, 1f);
        foreach (Vector2[] line in lines)
            for (int i = 0; i + 1 < line.Length; i++) AddSegment(verts, cols, tris, line[i], line[i + 1], glowWidth, glow);
        foreach (Vector2[] line in lines)
            for (int i = 0; i + 1 < line.Length; i++) AddSegment(verts, cols, tris, line[i], line[i + 1], width, core);
        var mesh = new Mesh { name = "ShieldCracks" };
        mesh.SetVertices(verts);
        mesh.SetColors(cols);
        mesh.SetTriangles(tris, 0);
        MeshFilter mf = target.GetComponent<MeshFilter>();
        if (mf.sharedMesh != null) Destroy(mf.sharedMesh);
        mf.sharedMesh = mesh;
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

    /// <summary>Thin white spikes shooting out from the rim, like a lens flare.</summary>
    void BuildSpikes()
    {
        var verts = new List<Vector3>();
        var cols = new List<Color>();
        var tris = new List<int>();
        int count = Random.Range(11, 15);
        for (int i = 0; i < count; i++)
        {
            float a = (i + Random.Range(-0.35f, 0.35f)) / count * Mathf.PI * 2f;
            // longer spikes near the hit
            var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            float near = Mathf.Clamp01(Vector2.Dot(d, impact) * 0.5f + 0.5f);
            float len = Random.Range(0.18f, 0.42f) + near * near * 0.35f;
            float half = Random.Range(0.035f, 0.06f);
            var side = new Vector2(-d.y, d.x) * half;
            int k = verts.Count;
            verts.Add(d * 0.9f + side);
            verts.Add(d * 0.9f - side);
            verts.Add(d * (1f + len));
            var baseCol = new Color(0.95f, 0.93f, 1f, 0.95f);
            cols.Add(baseCol); cols.Add(baseCol); cols.Add(new Color(0.85f, 0.8f, 1f, 0f));
            tris.Add(k); tris.Add(k + 1); tris.Add(k + 2);
        }
        var mesh = new Mesh { name = "ShieldSpikes" };
        mesh.SetVertices(verts);
        mesh.SetColors(cols);
        mesh.SetTriangles(tris, 0);
        MeshFilter mf = spikes.GetComponent<MeshFilter>();
        if (mf.sharedMesh != null) Destroy(mf.sharedMesh);
        mf.sharedMesh = mesh;
        spikeSpin = Random.Range(0f, 360f);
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
        starSprite = MakeSprite(256, StarPixel, "ShieldStar");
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

    static Color StarPixel(float u, float v)
    {
        float r = Mathf.Sqrt(u * u + v * v);
        float a = Mathf.Exp(-(r * r) / (0.09f * 0.09f)) + 0.45f * Mathf.Exp(-(r * r) / (0.26f * 0.26f));
        a += Ray(Mathf.Abs(u), Mathf.Abs(v), 1f, 0.03f) + Ray(Mathf.Abs(v), Mathf.Abs(u), 1f, 0.03f);
        float du = (u + v) * 0.7071f, dv = (u - v) * 0.7071f;
        a += 0.8f * (Ray(Mathf.Abs(du), Mathf.Abs(dv), 0.55f, 0.018f) + Ray(Mathf.Abs(dv), Mathf.Abs(du), 0.55f, 0.018f));
        Color col = Color.Lerp(Color.white, new Color(0.82f, 0.78f, 1f), Mathf.Clamp01(r * 1.2f));
        col.a = Mathf.Clamp01(a);
        return col;
    }

    static float Ray(float along, float across, float length, float width)
    {
        float f = Mathf.Clamp01(1f - along / length);
        float w = width * f + 0.003f;
        return Mathf.Exp(-(across * across) / (w * w)) * f * f;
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
