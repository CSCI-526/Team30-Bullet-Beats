using UnityEngine;

/// <summary>
/// Makes a <see cref="PowerUpPickup"/> look like a glowing star in its power-up's color (the
/// prefab's own mesh is hidden; its collider stays for shooting). <see cref="FlyTo"/> can also fly it
/// in from the middle of the screen to a W/A/S/D spot so it lands on a beat, with a shrinking ring
/// for the last beat like an asteroid's. It can't be shot while flying (it crosses the middle of the
/// screen, where the player aims at asteroids). The flight runs on <see cref="BeatClock.SongTime"/>,
/// so slow motion slows it too. Built from code, so it needs no art assets.
/// </summary>
[RequireComponent(typeof(PowerUpPickup))]
public class PickupStar : MonoBehaviour
{
    [Tooltip("Star radius in the pickup's local units.")]
    public float starRadius = 0.9f;
    [Tooltip("How far behind its spot (world units) the star starts its flight.")]
    public float flightDistance = 140f;
    [Tooltip("Song seconds the star waits at its spot after landing before it's gone.")]
    public float lingerSeconds = 3f;

    Color color = Color.white;
    Transform star, glow;
    LineRenderer ring;
    float pulseSeed;

    bool flying, shootable = true;
    Vector3 start, target;
    float startTime, landTime;

    static Mesh starMesh, quadMesh;
    static Texture2D glowTexture, aura;

    // 3D version (Resources/PowerUps): the model, with its effects behind and around it.
    Transform visual;

    BeatClock Clock => BeatClock.Instance;

    // Looked up once and reused: DisplayCamera.Find walks every camera and allocates each call.
    Camera viewCamera;
    Camera ViewCamera()
    {
        if (viewCamera == null || !viewCamera.isActiveAndEnabled)
        {
            viewCamera = DisplayCamera.Find();
            if (viewCamera == null) viewCamera = Camera.main;
        }
        return viewCamera;
    }
    float SongTime => Clock != null ? Clock.SongTime : Time.time;

    /// <summary>Hides the prefab's mesh and shows a star of this color instead.</summary>
    public void Init(Color starColor)
    {
        color = starColor;
        foreach (Renderer r in GetComponents<Renderer>()) r.enabled = false;
        pulseSeed = Random.value * 10f;

        if (BuildArt()) return;
        star = NewChild("Star", StarMesh(), Color.white, 3001).transform;
        star.localScale = Vector3.one * starRadius;
        TintStar();

        glow = NewChild("Glow", QuadMesh(), new Color(color.r, color.g, color.b, 0.55f), 3000).transform;
        glow.GetComponent<MeshRenderer>().sharedMaterial.mainTexture = GlowTexture();
    }

    /// <summary>
    /// Flies the star in to <paramref name="target"/> (world), landing on the first beat at least
    /// <paramref name="minSeconds"/> of song time away. Returns false if there's no camera to fly from.
    /// </summary>
    public bool FlyTo(Vector3 target, float minSeconds)
    {
        Camera cam = DisplayCamera.Find();
        if (cam == null) cam = Camera.main;
        if (cam == null) return false;

        startTime = SongTime;
        landTime = startTime + minSeconds;
        if (Clock != null)
        {
            float beat = Clock.SecondsPerBeat;
            landTime = Clock.firstBeatOffset + Mathf.Ceil((landTime - Clock.firstBeatOffset) / beat) * beat;
        }

        // Start far away in the middle of the screen (where the asteroids come from) and travel out
        // to the spot, so the player sees it heading for that spot.
        this.target = target;
        start = cam.transform.position + cam.transform.forward * (Vector3.Distance(cam.transform.position, target) + flightDistance);
        flying = true;
        SetShootable(false);
        ring = NewRing();
        Place(0f);
        return true;
    }

    /// <summary>Makes a star already flying land at this exact song time.</summary>
    public void LandAt(float songTime) => landTime = songTime;

    void Update()
    {
        if (star == null) return;

        if (visual != null) AnimateArt();
        else
        {
            // Gentle pulse on the glow.
            float pulse = 0.5f + 0.5f * Mathf.Sin((Time.unscaledTime + pulseSeed) * 5f);
            glow.localScale = Vector3.one * starRadius * Mathf.Lerp(2.6f, 3.3f, pulse);
        }

        if (!flying) return;
        float now = SongTime;
        float t = Mathf.InverseLerp(startTime, landTime, now);
        Place(t);
        if (t >= 1f) SetShootable(true);
        UpdateRing(landTime - now);
        if (now > landTime + lingerSeconds) Destroy(gameObject);
    }

    void LateUpdate()
    {
        Camera cam = ViewCamera();

        if (cam == null || glow == null) return;
        Quaternion facing = Quaternion.LookRotation(cam.transform.forward, cam.transform.up);
        if (visual != null)
        {
            // Billboard, with a slow tilt so the art feels like an object, not a flat sticker.
            float w = Time.unscaledTime + pulseSeed;
            // A real model can swing further and show its depth; the picture keeps a small tilt.
            float swing = isModel ? 3f : 1f;
            visual.rotation = facing * Quaternion.Euler(Mathf.Sin(w * 1.3f) * 10f, Mathf.Cos(w * 1.1f) * 14f * swing, Mathf.Sin(w * 0.9f) * 6f);
            glow.rotation = facing;
            if (ring != null) ring.transform.rotation = facing;
            PlaceTrail(cam, facing);
            return;
        }
        glow.rotation = facing;
        if (ring != null) ring.transform.rotation = facing;
        // Face the player and turn flat (the pickup's own spin would show the star edge-on),
        // with a slight wobble so its facets catch the eye.
        float t = Time.unscaledTime + pulseSeed;
        star.rotation = facing * Quaternion.Euler(Mathf.Sin(t * 2f) * 18f, Mathf.Cos(t * 1.7f) * 18f, t * 70f);
    }

    void OnDestroy()
    {
        if (ring != null) Destroy(ring.gameObject);
    }

    // Off while flying, so shots and aim assist go to the asteroids it passes in front of.
    void SetShootable(bool on)
    {
        if (shootable == on) return;
        shootable = on;
        foreach (Collider c in GetComponents<Collider>()) c.enabled = on;
    }

    void Place(float t) => transform.position = Vector3.LerpUnclamped(start, target, Mathf.Min(t, 1f));

    void UpdateRing(float untilLand)
    {
        if (ring == null) return;
        float beat = Clock != null ? Clock.SecondsPerBeat : 1f;
        bool show = untilLand >= 0f && untilLand <= beat;
        ring.enabled = show;
        if (!show) return;
        float worldStar = starRadius * transform.lossyScale.x;
        ring.transform.position = transform.position;
        ring.transform.localScale = Vector3.one * Mathf.Lerp(worldStar * 1.3f, worldStar * 3f, untilLand / beat);
    }

    // ------------------------------------------------------------------ building

    void TintStar()
    {
        // Light center, full color at the tips.
        Mesh mesh = star.GetComponent<MeshFilter>().sharedMesh;
        var colors = new Color[mesh.vertexCount];
        Color center = Color.Lerp(color, Color.white, 0.65f);
        for (int i = 0; i < colors.Length; i++) colors[i] = i < 2 ? center : color;
        Mesh tinted = Instantiate(mesh);
        tinted.colors = colors;
        star.GetComponent<MeshFilter>().sharedMesh = tinted;
    }

    GameObject NewChild(string name, Mesh mesh, Color tint, int queue)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(transform, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        Material material = NewMaterial();
        if (material != null)
        {
            material.color = tint;
            material.renderQueue = queue;
            renderer.sharedMaterial = material;
        }
        return go;
    }

    LineRenderer NewRing()
    {
        var go = new GameObject("StarRing");
        var line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.loop = true;
        const int segments = 48;
        line.positionCount = segments;
        line.widthMultiplier = 0.2f;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.material = NewMaterial();
        line.startColor = line.endColor = color;
        for (int i = 0; i < segments; i++)
        {
            float a = i / (float)segments * Mathf.PI * 2f;
            line.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f));
        }
        line.enabled = false;
        return line;
    }

    static Material NewMaterial()
    {
        // Same unlit shader as the asteroid rings, which is known to be in the web build.
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        return shader != null ? new Material(shader) : null;
    }

    /// <summary>A chunky five-point star: two center points (front and back) joined to a ring of 10 points.</summary>
    static Mesh StarMesh()
    {
        if (starMesh != null) return starMesh;
        const int points = 5;
        const float inner = 0.45f, depth = 0.35f;
        var vertices = new Vector3[2 + points * 2];
        vertices[0] = new Vector3(0f, 0f, -depth);
        vertices[1] = new Vector3(0f, 0f, depth);
        for (int i = 0; i < points * 2; i++)
        {
            float a = Mathf.PI / 2f + i * Mathf.PI / points;
            float r = i % 2 == 0 ? 1f : inner;
            vertices[2 + i] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f);
        }
        var triangles = new int[points * 2 * 6];
        for (int i = 0, n = points * 2; i < n; i++)
        {
            int a = 2 + i, b = 2 + (i + 1) % n;
            triangles[i * 6 + 0] = 0; triangles[i * 6 + 1] = b; triangles[i * 6 + 2] = a;
            triangles[i * 6 + 3] = 1; triangles[i * 6 + 4] = a; triangles[i * 6 + 5] = b;
        }
        starMesh = new Mesh { name = "Star", vertices = vertices, triangles = triangles };
        starMesh.RecalculateNormals();
        starMesh.RecalculateBounds();
        return starMesh;
    }

    // ------------------------------------------------------------------ art version

    PowerUpPickup.Kind artKind;
    Transform bloom, layerA, layerB, layerC, pulseRing, trailFx;
    float landedAt = -1f;

    static Texture2D Load(string name)
    {
        var tex = Resources.Load<Texture2D>("PowerUps/" + name);
        if (tex != null && name.StartsWith("model_"))
        {
            // Keep the model's painted detail crisp while it's small and moving.
            tex.anisoLevel = 4;
            tex.mipMapBias = -0.5f;
        }
        return tex;
    }

    /// <summary>
    /// The pickup's 3D model (Resources/PowerUps/model_*) with effects cut from the power-up art set
    /// (fx_*.png): every effect texture is square, so the quads keep the art's true proportions.
    /// Returns false (and the code-built star is used) if the model or its shader is missing.
    /// </summary>
    bool BuildArt()
    {
        artKind = GetComponent<PowerUpPickup>().kind;
        string id = artKind == PowerUpPickup.Kind.Bomb ? "bomb" : artKind == PowerUpPickup.Kind.SlowMo ? "freeze" : "shield";
        if (Resources.Load<GameObject>("PowerUps/model_" + id) == null || Shader.Find("BulletBeats/PickupModel") == null)
            return false; // falls back to the star built from code

        // Effect layers sit on "glow", which always faces the camera; the model sits on "visual".
        glow = new GameObject("Effects").transform;
        glow.SetParent(transform, false);
        bloom = Layer("Bloom", glow, AuraTexture(), new Color(color.r, color.g, color.b, 0.5f), 2999);
        switch (artKind)
        {
            case PowerUpPickup.Kind.Bomb:
                layerA = Layer("Burst", glow, Load("fx_bomb_burst"), Color.white, 3000);
                pulseRing = Layer("Ring", glow, Load("fx_bomb_ring"), Color.white, 3000);
                trailFx = Layer("Trail", transform, Load("fx_bomb_trail"), Color.white, 2998);
                break;
            case PowerUpPickup.Kind.Shield:
                layerA = Layer("Hex", glow, Load("fx_shield_hex"), new Color(1f, 1f, 1f, 0.7f), 3000);
                pulseRing = Layer("Ring", glow, Load("fx_shield_ring"), Color.white, 3000);
                layerB = Layer("OrbitBack", glow, Load("fx_shield_swirl"), Color.white, 3000);
                layerC = Layer("OrbitFront", glow, Load("fx_shield_swirl"), Color.white, 3002);
                layerC.localPosition = new Vector3(0f, 0f, -starRadius * 0.8f); // in front of a 3D model
                break;
            default:
                layerA = Layer("Shards", glow, Load("fx_freeze_shards"), Color.white, 3000);
                layerB = Layer("Flakes", glow, Load("fx_freeze_flakes"), Color.white, 3002);
                layerC = Layer("Flakes2", glow, Load("fx_freeze_flakes"), Color.white, 3002);
                trailFx = Layer("Trail", transform, Load("fx_freeze_trail"), Color.white, 2998);
                break;
        }

        visual = new GameObject("Icon").transform;
        visual.SetParent(transform, false);
        BuildModel(id);
        if (trailFx != null) trailFx.gameObject.SetActive(false);
        return true;
    }

    static Shader modelShader;
    Material modelMaterial;
    bool isModel;

    /// <summary>
    /// The real 3D version (Resources/PowerUps/model_*.fbx with its colour and normal maps), shaded by
    /// PickupModel: a light that moves, a glint and a rim glow in the power-up's colour.
    /// </summary>
    bool BuildModel(string id)
    {
        var prefab = Resources.Load<GameObject>("PowerUps/model_" + id);
        if (modelShader == null) modelShader = Shader.Find("BulletBeats/PickupModel");
        if (prefab == null || modelShader == null) return false;

        modelMaterial = new Material(modelShader);
        modelMaterial.SetTexture("_MainTex", Load("model_" + id));
        if (id == "freeze")
        {
            // Only the ice star uses its normal map (it shows the crystal facets without blotching).
            modelMaterial.SetTexture("_NormalTex", Load("model_freeze_normal"));
            modelMaterial.SetFloat("_NormalStrength", 0.5f);
        }
        modelMaterial.SetColor("_RimColor", Color.Lerp(color, Color.white, 0.25f));

        GameObject model = Instantiate(prefab, visual, false);
        model.name = "Model";
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
        {
            r.sharedMaterial = modelMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        // Turn its thinnest side toward the camera and size it like the picture version. Measured in
        // world space at spawn (the pickup starts unrotated), which includes the FBX's own axis fix.
        Renderer body = model.GetComponentInChildren<Renderer>();
        Vector3 e = body.bounds.extents;
        Quaternion face = Quaternion.identity;
        if (e.y <= e.x && e.y <= e.z) face = Quaternion.Euler(90f, 0f, 0f);
        else if (e.x <= e.y && e.x <= e.z) face = Quaternion.Euler(0f, 90f, 0f);
        model.transform.rotation = face * model.transform.rotation;
        float size = Mathf.Max(e.x, e.y, e.z) / Mathf.Max(0.0001f, transform.lossyScale.x);
        model.transform.localScale = model.transform.localScale * (starRadius * 1.25f / Mathf.Max(0.001f, size));
        star = model.transform;
        isModel = true;
        return true;
    }

    Transform Layer(string name, Transform parent, Texture2D tex, Color tint, int queue)
    {
        Transform t = NewChild(name, QuadMesh(), tint, queue).transform;
        t.SetParent(parent, false);
        var material = t.GetComponent<MeshRenderer>().sharedMaterial;
        if (tex != null) { tex.wrapMode = TextureWrapMode.Clamp; material.mainTexture = tex; }
        return t;
    }

    static void Fade(Transform t, float alpha)
    {
        var m = t.GetComponent<MeshRenderer>().sharedMaterial;
        Color c = m.color;
        m.color = new Color(c.r, c.g, c.b, alpha);
    }

    void AnimateArt()
    {
        float w = Time.unscaledTime + pulseSeed;
        float r = starRadius;
        bloom.localScale = Vector3.one * r * (3.6f + 0.3f * Mathf.Sin(w * 2.2f));
        // While it flies in, keep the see-through glow faint so the solid model reads clearly.
        bool inFlight = flying && SongTime < landTime;
        if (isModel) Fade(bloom, inFlight ? 0.12f : 0.5f);
        visual.localScale = Vector3.one * (1f + 0.03f * Mathf.Sin(w * 3f));
        if (modelMaterial != null)
        {
            Camera cam = ViewCamera();

            if (cam != null)
            {
                // Light from the viewer's upper side, circling a little, so the glint slides over the facets.
                Vector3 l = -cam.transform.forward + cam.transform.right * Mathf.Cos(w * 0.9f) * 0.7f + cam.transform.up * (0.5f + Mathf.Sin(w * 0.9f) * 0.4f);
                modelMaterial.SetVector("_LightDir", l);
            }
        }

        // A ring that keeps rippling out from the pickup and fading, like a beacon.
        if (pulseRing != null)
        {
            float p = Mathf.Repeat(w * 0.8f, 1f);
            pulseRing.localScale = Vector3.one * r * Mathf.Lerp(2.2f, 4.2f, p);
            Fade(pulseRing, (1f - p) * (isModel && inFlight ? 0.2f : 0.9f));
        }

        switch (artKind)
        {
            case PowerUpPickup.Kind.Bomb:
                // The spark burst flickers and turns behind the bomb.
                layerA.localScale = Vector3.one * r * (3.2f + 0.5f * Mathf.Abs(Mathf.Sin(w * 7f)));
                layerA.localRotation = Quaternion.Euler(0f, 0f, w * 40f);
                Fade(layerA, 0.7f + 0.3f * Mathf.Sin(w * 11f));
                break;
            case PowerUpPickup.Kind.Shield:
                layerA.localScale = Vector3.one * r * 3f;
                layerA.localRotation = Quaternion.Euler(0f, 0f, w * 12f);
                Fade(layerA, 0.45f + 0.2f * Mathf.Sin(w * 2f));
                // Two energy orbits swing around the shield, one behind it and one in front.
                layerB.localScale = Vector3.one * r * 4f;
                layerB.localRotation = Quaternion.Euler(0f, 0f, w * 70f);
                layerC.localScale = Vector3.one * r * 3.4f;
                layerC.localRotation = Quaternion.Euler(0f, 0f, -w * 55f + 140f);
                Fade(layerC, 0.75f);
                break;
            default:
                // Ice shards drift round the snowflake; small flakes twinkle in and out.
                layerA.localScale = Vector3.one * r * 3.6f;
                layerA.localRotation = Quaternion.Euler(0f, 0f, w * 18f);
                layerB.localScale = Vector3.one * r * 2.4f;
                layerB.localPosition = new Vector3(r * 1.5f, r * 0.9f, -r * 0.8f);
                Fade(layerB, Mathf.Clamp01(Mathf.Sin(w * 2.3f)));
                layerC.localScale = Vector3.one * r * 2f;
                layerC.localPosition = new Vector3(-r * 1.4f, -r * 1.1f, -r * 0.8f);
                Fade(layerC, Mathf.Clamp01(Mathf.Sin(w * 2.3f + 2.5f)));
                break;
        }
    }

    /// <summary>Lays the trail art behind the pickup, pointing back where it came from, while it flies.</summary>
    void PlaceTrail(Camera cam, Quaternion facing)
    {
        if (trailFx == null) return;
        float alpha = flying ? 1f : 0f;
        if (flying && SongTime > landTime)
        {
            if (landedAt < 0f) landedAt = Time.unscaledTime;
            alpha = 1f - (Time.unscaledTime - landedAt) / 0.35f;
        }
        trailFx.gameObject.SetActive(alpha > 0f);
        if (alpha <= 0f) return;

        // Direction it travels across the screen: out from the middle toward its spot.
        Vector3 v = transform.position - cam.transform.position;
        Vector2 d = new Vector2(Vector3.Dot(v, cam.transform.right), Vector3.Dot(v, cam.transform.up));
        if (d.sqrMagnitude < 0.0001f) d = Vector2.right;
        d.Normalize();
        float size = starRadius * 3.6f * transform.lossyScale.x;
        Vector3 back = -(cam.transform.right * d.x + cam.transform.up * d.y);
        trailFx.position = transform.position + back * size * 0.4f;
        trailFx.rotation = facing * Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        trailFx.localScale = Vector3.one * starRadius * 3.6f;
        Fade(trailFx, alpha);
    }

    /// <summary>Smooth 256 px bloom: a tight bright core with a long soft falloff, so it never shows rings.</summary>
    static Texture2D AuraTexture()
    {
        if (aura != null) return aura;
        const int size = 256;
        aura = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, name = "PickupAura" };
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Exp(-d * d * 9f) * 0.75f + Mathf.Exp(-d * 4.5f) * 0.35f;
                a *= Mathf.Clamp01((1f - d) * 4f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(a)));
            }
        aura.SetPixels32(px);
        aura.Apply(true);
        return aura;
    }

    static Mesh QuadMesh()
    {
        if (quadMesh != null) return quadMesh;
        quadMesh = new Mesh
        {
            name = "GlowQuad",
            vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f) },
            uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) },
            triangles = new[] { 0, 2, 1, 2, 3, 1 }
        };
        quadMesh.RecalculateBounds();
        return quadMesh;
    }

    /// <summary>Soft round glow: white, fading out from the middle.</summary>
    static Texture2D GlowTexture()
    {
        if (glowTexture != null) return glowTexture;
        const int size = 64;
        glowTexture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float fade = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                pixels[y * size + x] = new Color(1f, 1f, 1f, fade * fade);
            }
        glowTexture.SetPixels(pixels);
        glowTexture.Apply();
        return glowTexture;
    }
}
