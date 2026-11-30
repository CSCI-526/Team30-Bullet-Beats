using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// In-game backdrop for Far Out: painted bronze/iron rings, open with gaps, fly toward the camera
/// in front of a starry night-mountain sky, so the ship feels like it is travelling down a tunnel.
/// The tunnel bends gently (far rings drift sideways) so it reads as a path, not a still picture.
/// Clarity rules: the ring hole is wider than where asteroids fly, the rings are dulled and softly
/// blurred, and far rings fade into the sky color instead of using fog, so asteroids stay crisp.
/// </summary>
public class RingTunnel : MonoBehaviour
{
    [Header("Rings")]
    public int ringCount = 7;
    public float ringRadius = 270f;       // inner radius; asteroids fly well inside this
    public float spacing = 230f;
    public float farDistance = 1400f;     // the star sphere is enlarged to fit this
    public float speed = 70f;             // units per second toward the camera

    [Header("Look")]
    public Color skyTint = new Color(0.06f, 0.09f, 0.17f);
    public float bend = 60f;              // how far the far end of the tunnel drifts sideways

    struct Ring { public Transform t; public MeshRenderer renderer; public float spin; }

    /// <summary>Levels that use this backdrop.</summary>
    public static readonly string[] LevelIds = { "far-out" };

    readonly List<Ring> rings = new List<Ring>();
    MeshRenderer skyRenderer;
    float skyAspect = 16f / 9f;
    Camera view;
    Renderer starSphere;
    ParticleSystem dust;
    Camera[] cams;
    CameraClearFlags[] camFlags;
    Color[] camColors;
    bool? shown;
    MaterialPropertyBlock block;
    Vector3 origin;
    Mesh quad;
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    // Retry, quitting to the menu and song select all reload the scene, which destroys the tunnel.
    // AfterSceneLoad only runs once per session, so later loads come through sceneLoaded.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        AutoCreate();
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single) AutoCreate();
    }

    static void AutoCreate()
    {
        if (LevelIds.Length == 0 || FindFirstObjectByType<RingTunnel>() != null) return;
        if (GameObject.Find("skysphere") == null) return; // only the gameplay scene
        new GameObject("RingTunnel").AddComponent<RingTunnel>();
    }

    void Start()
    {
        Camera cam = DisplayCamera.Find();
        if (cam == null) cam = Camera.main;
        view = cam;
        origin = cam != null ? cam.transform.position : new Vector3(0f, 1f, -100f);
        block = new MaterialPropertyBlock();
        quad = new Mesh
        {
            vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f) },
            uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) },
            triangles = new[] { 0, 2, 1, 2, 3, 1 },
        };
        quad.RecalculateBounds();

        // Enlarge the star sphere so the tunnel has room to stretch into the distance.
        GameObject stars = GameObject.Find("skysphere");
        if (stars != null)
        {
            if (stars.transform.localScale.x < 100000f) stars.transform.localScale *= 3f;
            starSphere = stars.GetComponentInChildren<Renderer>();
        }
        cams = FindObjectsByType<Camera>(FindObjectsSortMode.None);
        camFlags = new CameraClearFlags[cams.Length];
        camColors = new Color[cams.Length];
        for (int i = 0; i < cams.Length; i++)
        {
            cams[i].farClipPlane = Mathf.Max(cams[i].farClipPlane, 2200f);
            camFlags[i] = cams[i].clearFlags;
            camColors[i] = cams[i].backgroundColor;
        }

        Material additive = Resources.Load<Material>("Tunnel/TunnelSky");
        BuildSky(additive);
        BuildDust(additive);
        BuildRings();
    }

    void Update()
    {
        GameFlow flow = GameFlow.Instance;
        var level = flow != null ? flow.CurrentLevel : null;
        bool want = level != null && !flow.IsTutorial && System.Array.IndexOf(LevelIds, level.id) >= 0;
        if (shown != want)
        {
            shown = want;
            foreach (Ring r in rings) r.renderer.enabled = want;
            if (skyRenderer != null) skyRenderer.enabled = want;
            if (dust != null) { if (want) dust.Play(); else { dust.Stop(); dust.Clear(); } }
            // The tunnel brings its own sky: hide the streaky star sphere and clear to black.
            if (starSphere != null) starSphere.enabled = !want;
            for (int i = 0; i < cams.Length; i++)
            {
                if (cams[i] == null) continue;
                cams[i].clearFlags = want ? CameraClearFlags.SolidColor : camFlags[i];
                cams[i].backgroundColor = want ? Color.black : camColors[i];
            }
        }
        if (shown != true) return;
        FitSky(); // the window can be any shape and can be resized mid-song
        // Other backdrops share the camera and star sphere; keep ours applied while showing.
        if (starSphere != null && starSphere.enabled) starSphere.enabled = false;
        foreach (Camera c in cams)
            if (c != null && c.clearFlags != CameraClearFlags.SolidColor) { c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = Color.black; }

        float step = speed * Time.deltaTime;
        foreach (Ring r in rings)
        {
            float d = r.t.position.z - origin.z - step;
            if (d < -80f) d += ringCount * spacing; // recycle to the far end
            r.t.Rotate(0f, 0f, r.spin * Time.deltaTime, Space.Self);
            Place(r, d);
        }
    }

    void BuildRings()
    {
        // The ring picture is already cut open (one big gap, two small breaks), dulled and softened.
        Texture2D ringTex = Resources.Load<Texture2D>("Tunnel/RingSprite");
        Material alphaBase = Resources.Load<Material>("Tunnel/RingLayer");
        if (ringTex == null || alphaBase == null) return;
        ringTex.wrapMode = TextureWrapMode.Clamp;
        var ringMat = new Material(alphaBase) { mainTexture = ringTex };
        ringMat.SetTexture("_BaseMap", ringTex);
        float side = ringRadius / 0.28f;   // the hole is ~28% of the picture's width
        for (int i = 0; i < ringCount; i++)
        {
            var go = new GameObject("Ring" + i);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = quad;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = ringMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.transform.localScale = new Vector3(side, side, 1f);
            go.transform.localRotation = Quaternion.Euler(0f, 0f, i * 137f); // gaps never line up
            var ring = new Ring { t = go.transform, renderer = mr, spin = (i % 2 == 0 ? 1f : -1f) * (1.5f + i % 3) };
            rings.Add(ring);
            Place(ring, farDistance - i * spacing);
        }
    }

    void Place(Ring r, float d)
    {
        // The tunnel bends slowly: the further away, the more it drifts, so it feels like a path.
        float t = Time.time;
        float k = Mathf.Clamp01(d / farDistance);
        k *= k;
        Vector3 drift = new Vector3(Mathf.Sin(t * 0.21f) * bend, Mathf.Sin(t * 0.17f + 1.3f) * bend * 0.6f, 0f) * k;
        r.t.position = new Vector3(origin.x, origin.y, origin.z + d) + drift;

        // Dull, and melting into the night sky with distance (no fog, so asteroids stay crisp).
        float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(220f, farDistance * 0.85f, d));
        Color c = Color.Lerp(new Color(0.8f, 0.78f, 0.82f), skyTint, fade);
        c.a = 1f - fade * 0.65f;
        block.SetColor(BaseColor, c);
        r.renderer.SetPropertyBlock(block);
    }

    void BuildSky(Material sky)
    {
        Texture2D tex = Resources.Load<Texture2D>("Tunnel/TunnelSkyImage");
        if (sky == null || tex == null) return;
        var mat = new Material(sky) { mainTexture = tex };
        mat.SetTexture("_BaseMap", tex);
        mat.SetColor("_BaseColor", new Color(0.8f, 0.8f, 0.85f)); // a touch dimmer so asteroids pop
        var go = new GameObject("TunnelSky");
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = quad;
        skyRenderer = go.AddComponent<MeshRenderer>();
        skyRenderer.sharedMaterial = mat;
        skyRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        go.transform.position = origin + new Vector3(0f, 0f, farDistance + 15f);
        skyAspect = (float)tex.width / tex.height;
        FitSky();
    }

    // Cover the camera's whole view at the sky's distance, whatever the window's shape, keeping the
    // image's proportions (cropped, not stretched). Never smaller than the original 3100 wide.
    void FitSky()
    {
        if (skyRenderer == null) return;
        float fov = view != null ? view.fieldOfView : 60f;
        float aspect = view != null ? view.aspect : 16f / 9f;
        float h = 2f * (farDistance + 15f) * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * 1.05f;
        float width = Mathf.Max(3100f, h * aspect * 1.05f, h * skyAspect);
        skyRenderer.transform.localScale = new Vector3(width, width / skyAspect, 1f);
    }

    // ---------- Thin stars drifting toward the camera ----------

    void BuildDust(Material baseMat)
    {
        if (baseMat == null) return;
        const int N = 16;
        var dot = new Texture2D(N, N, TextureFormat.RGBA32, false);
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            float r = new Vector2(x - N / 2f + 0.5f, y - N / 2f + 0.5f).magnitude / (N / 2f);
            float a = Mathf.Clamp01(1f - r);
            a *= a;
            dot.SetPixel(x, y, new Color(a, a, a, a));
        }
        dot.Apply();
        var mat = new Material(baseMat) { mainTexture = dot };
        mat.SetTexture("_BaseMap", dot);

        var go = new GameObject("TunnelStars");
        go.transform.SetParent(transform, false);
        go.transform.position = origin + new Vector3(0f, 0f, farDistance);
        dust = go.AddComponent<ParticleSystem>();
        dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = dust.main;
        main.loop = true;
        main.playOnAwake = false;
        main.startLifetime = farDistance / 160f;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(1.6f, 3.4f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.75f, 0.85f, 1f, 0.9f), new Color(1f, 1f, 1f, 1f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 1500;
        var emission = dust.emission;
        emission.rateOverTime = 160f;
        var shape = dust.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(1500f, 900f, 1f);
        var vel = dust.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(0f);
        vel.y = new ParticleSystem.MinMaxCurve(0f);
        vel.z = new ParticleSystem.MinMaxCurve(-160f);
        var col = dust.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 1f) });
        col.color = g;
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = mat;
        pr.renderMode = ParticleSystemRenderMode.Stretch;
        pr.velocityScale = 0.02f;   // short, thin streaks
        pr.lengthScale = 1.5f;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }
}
