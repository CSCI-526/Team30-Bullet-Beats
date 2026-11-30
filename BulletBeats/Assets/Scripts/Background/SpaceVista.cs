using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// In-game backdrop: a rich blue/purple space scene (planets, spiral galaxy, nebula) that slowly
/// zooms toward the glowing galaxy over the song, so it feels like flying into it. Thin stars stream
/// toward the camera, and now and then a distant galaxy or nebula glows up and drifts past.
/// Everything is additive over black and slightly dimmed, so asteroids stay the brightest thing.
/// </summary>
public class SpaceVista : MonoBehaviour
{
    /// <summary>One theme per backdrop: which levels use it and what it contains.</summary>
    class Theme
    {
        public string[] levels; public string folder; public Vector2 imageSize, focusPx;
        public bool spinningGalaxy, asteroidRoad; public float brightness = 1f;
        public int cloudLayers;            // wispy cloud pieces we fly through (Cloud0..N-1 in the folder)
        public float zoom = 0.3f;
        public int planets;                // planets that drift past (Planet0..N-1)
        public bool drifters = true;
        public float starSize = 1f;        // multiplier on the flying star size
        public bool planetsAreMountains;  // Planet0..N are far, hazy mountain peaks rising from the fog
        public int trees;                  // Tree0..N: tall trees drifting past at the screen edges
        public bool forestExtras;          // distant planet, drifting leaves and the gliding creature
        public Color starA, starB, starC;
    }

    static readonly Theme[] Themes =
    {
        new Theme { levels = new[] { "cut-it-out" }, folder = "Vista", imageSize = new Vector2(1672f, 941f), focusPx = new Vector2(1050f, 430f),
            spinningGalaxy = true, asteroidRoad = true, cloudLayers = 12,
            starA = new Color(0.6f, 0.75f, 1f), starB = Color.white, starC = new Color(0.8f, 0.6f, 1f) },
        new Theme { levels = new[] { "pink-panther" }, folder = "VistaNebula", imageSize = new Vector2(1920f, 1080f), focusPx = new Vector2(1060f, 560f),
            cloudLayers = 12, planets = 4, drifters = false, zoom = 0.3f,
            starA = new Color(0.6f, 0.9f, 1f), starB = Color.white, starC = new Color(1f, 0.7f, 0.6f) },
        new Theme { levels = new[] { "cheat-codes" }, folder = "VistaForest", imageSize = new Vector2(1672f, 941f), focusPx = new Vector2(836f, 470f),
            trees = 3, forestExtras = true, drifters = false, zoom = 0.15f,
            starA = new Color(1f, 0.6f, 0.65f), starB = Color.white, starC = new Color(0.6f, 0.85f, 1f) },
        new Theme { levels = new[] { "boogie-shoes" }, folder = "VistaFire", imageSize = new Vector2(1864f, 1052f), focusPx = new Vector2(930f, 600f),
            brightness = 1.2f, cloudLayers = 12, zoom = 0.45f,
            starA = new Color(1f, 0.75f, 0.55f), starB = Color.white, starC = new Color(0.85f, 0.6f, 1f) },
        new Theme { levels = new[] { "flames" }, folder = "VistaHorizon", imageSize = new Vector2(1920f, 1080f), focusPx = new Vector2(960f, 520f),
            cloudLayers = 10, drifters = false, zoom = 0.2f, starSize = 1.6f,
            starA = new Color(1f, 0.62f, 0.3f), starB = Color.white, starC = new Color(1f, 0.8f, 0.55f) },
    };

    string[] levelIds;
    string folder;
    Theme theme;
    Vector2 Focus => new Vector2(theme.focusPx.x / theme.imageSize.x - 0.5f, -(theme.focusPx.y / theme.imageSize.y - 0.5f));
    float Aspect => theme.imageSize.x / theme.imageSize.y;
    static int showing; // how many backdrops are on (they share the camera and star sphere)

    public float distance = 1300f;
    public float zoomAmount = 0.3f;        // how much the scene grows over a song
    public float zoomSeconds = 180f;
    public float brightness = 1f;      // the image itself is already graded dark and dull
    public float spriteSpeed = 110f;
    public Vector2 spriteEvery = new Vector2(9f, 15f);

    // Point the scene zooms toward (the spiral galaxy core), in image UV offset from the center.

    Camera view;
    Camera[] cams;
    CameraClearFlags[] camFlags;
    Color[] camColors;
    Renderer starSphere;
    Vector3 origin;
    Transform sky;
    Vector2 skySize;
    ParticleSystem dust;
    readonly List<Renderer> owned = new List<Renderer>();
    Material spriteBase;
    Texture2D[] spriteTex;
    readonly List<(Transform t, Material m, float born)> drifters = new List<(Transform, Material, float)>();
    bool? shown;
    ForestLayer forest;

    // Fly-through cloud layers: each sits at its own depth and comes toward us, so near ones
    // sweep past fast and far ones barely move (parallax). Kept off the center line.
    Material cloudBase;
    Texture2D[] cloudTex;
    readonly List<(Transform t, Material m, float spin)> clouds = new List<(Transform, Material, float)>();
    const float CloudFar = 1250f, CloudNear = 120f, CloudSpeed = 150f;
    Texture2D[] planetTex;
    readonly List<(Transform t, Material m, float spin)> planets = new List<(Transform, Material, float)>();
    float nextPlanet;
    Transform galaxy;                       // the spiral, spinning in place on top of the sky
    static readonly Vector2 GalaxyPx = new Vector2(1050f, 430f);
    const float GalaxyRadiusPx = 150f;
    float galaxyAngle;

    [Header("Asteroid road")]
    public int beltRocks = 260;
    public float beltY = -165f;             // below the play area, reads as a road toward the horizon
    public float beltNear = 260f, beltFar = 1300f;
    public float beltSpeed = 95f;
    readonly List<Transform> belt = new List<Transform>();
    readonly List<Vector3> beltSpin = new List<Vector3>();
    ParticleSystem beltTrails;
    float shownSince, nextSprite;

    // Retry, quitting to the menu and song select all reload the scene, which destroys the backdrops.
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
        if (FindFirstObjectByType<SpaceVista>() != null) return;
        if (GameObject.Find("skysphere") == null) return; // only the gameplay scene
        showing = 0;
        foreach (Theme t in Themes)
        {
            if (t.levels.Length == 0) continue; // kept for later, not in use
            var v = new GameObject("SpaceVista " + t.folder).AddComponent<SpaceVista>();
            v.theme = t;
            v.levelIds = t.levels;
            v.folder = t.folder;
            v.brightness = t.brightness;
            v.zoomAmount = t.zoom;
        }
    }

    void Start()
    {
        Camera cam = DisplayCamera.Find();
        if (cam == null) cam = Camera.main;
        view = cam;
        origin = cam != null ? cam.transform.position : new Vector3(0f, 1f, -100f);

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

        spriteBase = Resources.Load<Material>("Tunnel/TunnelSky"); // additive unlit
        spriteTex = new[]
        {
            Resources.Load<Texture2D>(folder + "/VistaGalaxy"),
            Resources.Load<Texture2D>(folder + "/VistaNebulaA"),
            Resources.Load<Texture2D>(folder + "/VistaNebulaB"),
        };
        if (theme.cloudLayers > 0)
        {
            cloudBase = Resources.Load<Material>(folder + "/CloudLayer");
            cloudTex = new Texture2D[theme.cloudLayers];
            for (int i = 0; i < cloudTex.Length; i++) cloudTex[i] = Resources.Load<Texture2D>(folder + "/Cloud" + i);
        }
        if (theme.planets > 0)
        {
            planetTex = new Texture2D[theme.planets];
            for (int i = 0; i < planetTex.Length; i++) planetTex[i] = Resources.Load<Texture2D>(folder + "/Planet" + i);
        }
        if (theme.trees > 0 || theme.forestExtras) { forest = gameObject.AddComponent<ForestLayer>(); forest.Init(origin, folder, theme.trees, theme.forestExtras); }
        BuildSky();
        if (theme.spinningGalaxy) BuildGalaxy();
        BuildDust();
        if (theme.asteroidRoad) BuildBelt();
    }

    void Update()
    {
        GameFlow flow = GameFlow.Instance;
        var level = flow != null ? flow.CurrentLevel : null;
        bool want = level != null && !flow.IsTutorial && System.Array.IndexOf(levelIds, level.id) >= 0;
        if (shown != want) Show(want);
        if (!want) return;

        // Slow zoom toward the galaxy: the planets grow and slide outward as we fly in.
        float p = Mathf.Clamp01((Time.time - shownSince) / zoomSeconds);
        float s = 1f + zoomAmount * (1f - (1f - p) * (1f - p));
        if (sky != null)
        {
            FitSky(); // the window can be any shape and can be resized mid-song
            sky.localScale = new Vector3(skySize.x * s, skySize.y * s, 1f);
            sky.position = origin + new Vector3(Focus.x * skySize.x * (1f - s), Focus.y * skySize.y * (1f - s), distance);
            sky.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 0.05f) * 1.5f);
            if (galaxy != null)
            {
                // Stays glued to its spot in the (zooming, swaying) sky, and slowly swirls.
                Vector2 off = new Vector2((GalaxyPx.x / theme.imageSize.x - 0.5f) * skySize.x * s, -(GalaxyPx.y / theme.imageSize.y - 0.5f) * skySize.y * s);
                galaxy.position = sky.position + sky.rotation * new Vector3(off.x, off.y, -1f);
                galaxyAngle += 6f * Time.deltaTime;
                galaxy.rotation = sky.rotation * Quaternion.Euler(0f, 0f, galaxyAngle);
                float g = 2f * GalaxyRadiusPx / theme.imageSize.x * skySize.x * s;
                galaxy.localScale = new Vector3(g, g, 1f);
            }
        }

        UpdateClouds();
        UpdatePlanets();

        // The asteroid road streams toward us.
        for (int i = 0; i < belt.Count; i++)
        {
            Transform r = belt[i];
            Vector3 pos = r.position + Vector3.back * beltSpeed * Time.deltaTime;
            if (pos.z - origin.z < beltNear) pos = BeltSpot(beltFar);
            r.position = pos;
            r.Rotate(beltSpin[i] * Time.deltaTime, Space.Self);
        }

        // Occasional galaxy / nebula drifting past.
        if (theme.drifters && Time.time >= nextSprite)
        {
            SpawnDrifter();
            nextSprite = Time.time + Random.Range(spriteEvery.x, spriteEvery.y);
        }
        for (int i = drifters.Count - 1; i >= 0; i--)
        {
            var d = drifters[i];
            d.t.position += Vector3.back * spriteSpeed * Time.deltaTime;
            float dist = d.t.position.z - origin.z;
            float a = Mathf.Clamp01((Time.time - d.born) / 3f) * Mathf.Clamp01((dist - 350f) / 250f) * 0.7f;
            d.m.SetColor("_BaseColor", new Color(a, a, a, a));
            if (dist < 350f) { Destroy(d.t.gameObject); drifters.RemoveAt(i); }
        }
    }

    void Show(bool on)
    {
        bool wasOn = shown == true;
        shown = on;
        if (forest != null) forest.SetOn(on);
        if (on) { shownSince = Time.time; nextSprite = Time.time + 4f; }
        foreach (Renderer r in owned) if (r != null) r.enabled = on;
        if (dust != null) { if (on) dust.Play(); else { dust.Stop(); dust.Clear(); } }
        if (beltTrails != null) { if (on) beltTrails.Play(); else { beltTrails.Stop(); beltTrails.Clear(); } }
        foreach (Transform r in belt) r.gameObject.SetActive(on);
        if (!on) { foreach (var d in drifters) Destroy(d.t.gameObject); drifters.Clear(); }
        if (!on) { foreach (var c in clouds) Destroy(c.t.gameObject); clouds.Clear(); foreach (var c in planets) Destroy(c.t.gameObject); planets.Clear(); }
        else if (planetTex != null)
        {
            if (theme.planetsAreMountains) { SpawnPlanet(800f); SpawnPlanet(950f); SpawnPlanet(1100f); }
            else SpawnPlanet(950f);
            nextPlanet = Time.time + 6f;
        }
        else if (cloudTex != null)
            for (int i = 0; i < 12; i++) SpawnCloud(Mathf.Lerp(CloudNear + 150f, CloudFar, i / 11f)); // start already filled
        // The camera and star sphere are shared, so only restore them when no backdrop is on.
        if (on) showing++; else if (wasOn) showing--;
        bool any = showing > 0;
        if (starSphere != null) starSphere.enabled = !any;
        for (int i = 0; i < cams.Length; i++)
        {
            if (cams[i] == null) continue;
            cams[i].clearFlags = any ? CameraClearFlags.SolidColor : camFlags[i];
            cams[i].backgroundColor = any ? Color.black : camColors[i];
        }
    }

    void BuildSky()
    {
        Texture2D tex = Resources.Load<Texture2D>(folder + "/VistaSky");
        if (spriteBase == null || tex == null) return;
        var mat = new Material(spriteBase) { mainTexture = tex };
        mat.SetTexture("_BaseMap", tex);
        mat.SetColor("_BaseColor", new Color(brightness, brightness, brightness, 1f));
        FitSky();
        sky = Quad("VistaSky", mat).transform;
        sky.position = origin + new Vector3(0f, 0f, distance);
        sky.localScale = new Vector3(skySize.x, skySize.y, 1f);
    }

    // Cover the camera's whole view at this distance, whatever the window's shape, with a little
    // margin for the sway. Keeps the image's own proportions, so it is cropped rather than stretched.
    void FitSky()
    {
        float fov = view != null ? view.fieldOfView : 60f;
        float aspect = view != null ? view.aspect : 16f / 9f;
        float h = 2f * distance * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * 1.08f;
        skySize.x = Mathf.Max(h * aspect * 1.05f, h * Aspect);
        skySize.y = skySize.x / Aspect;
    }

    void BuildGalaxy()
    {
        Texture2D tex = Resources.Load<Texture2D>(folder + "/VistaGalaxySpin");
        if (tex == null || spriteBase == null) return;
        var mat = new Material(spriteBase) { mainTexture = tex };
        mat.SetTexture("_BaseMap", tex);
        mat.SetColor("_BaseColor", Color.white);
        galaxy = Quad("VistaGalaxySpin", mat).transform;
    }

    // ---------- Asteroid road: small dark rocks on a flat band below, drifting toward us ----------

    Vector3 BeltSpot(float d)
    {
        // Denser down the middle like a road, thinning out to the sides; a gentle curve to the left.
        float x = (Random.value + Random.value + Random.value - 1.5f) * 900f;
        float curve = -Mathf.Pow(Mathf.Clamp01((d - beltNear) / (beltFar - beltNear)), 2f) * 160f;
        return origin + new Vector3(x + curve, beltY + Random.Range(-18f, 18f), d);
    }

    void BuildBelt()
    {
        Material rock = Resources.Load<Material>(folder + "/BeltRock");
        if (rock == null) return;
        var meshes = new[] { RockMesh(1), RockMesh(2), RockMesh(3), RockMesh(4) };
        for (int i = 0; i < beltRocks; i++)
        {
            var go = new GameObject("BeltRock");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = meshes[i % meshes.Length];
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = rock;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.transform.position = BeltSpot(Random.Range(beltNear, beltFar));
            go.transform.rotation = Random.rotation;
            float size = Random.value < 0.9f ? Random.Range(2.5f, 7f) : Random.Range(9f, 16f);
            go.transform.localScale = Vector3.one * size;
            go.SetActive(shown == true);
            belt.Add(go.transform);
            beltSpin.Add(Random.insideUnitSphere * 25f);
        }
        BuildBeltTrails();
    }

    Mesh RockMesh(int seed)
    {
        // Lumpy low-poly rock: a cube-sphere with each corner pushed in or out.
        var rng = new System.Random(seed * 97);
        GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Mesh m = tmp.GetComponent<MeshFilter>().sharedMesh;
        Destroy(tmp);
        Vector3[] v = m.vertices;
        var bumps = new Dictionary<Vector3Int, float>();
        for (int i = 0; i < v.Length; i++)
        {
            Vector3Int key = Vector3Int.RoundToInt(v[i] * 3f);
            if (!bumps.TryGetValue(key, out float b)) { b = 0.7f + (float)rng.NextDouble() * 0.55f; bumps[key] = b; }
            v[i] = Vector3.Scale(v[i] * b, new Vector3(1f, 0.75f, 0.9f));
        }
        var rockMesh = new Mesh { vertices = v, uv = m.uv, triangles = m.triangles };
        rockMesh.RecalculateNormals();
        rockMesh.RecalculateTangents();
        rockMesh.RecalculateBounds();
        return rockMesh;
    }

    void BuildBeltTrails()
    {
        if (spriteBase == null) return;
        var go = new GameObject("BeltTrails");
        go.transform.SetParent(transform, false);
        go.transform.position = origin + new Vector3(-80f, beltY, beltFar);
        beltTrails = go.AddComponent<ParticleSystem>();
        beltTrails.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = beltTrails.main;
        main.loop = true;
        main.playOnAwake = false;
        main.startLifetime = (beltFar - beltNear) / 220f;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.35f, 0.55f, 1f, 0.55f), new Color(1f, 0.7f, 0.4f, 0.45f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 400;
        var emission = beltTrails.emission;
        emission.rateOverTime = 45f;
        var shape = beltTrails.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(1100f, 10f, 1f);
        var vel = beltTrails.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(0f);
        vel.y = new ParticleSystem.MinMaxCurve(0f);
        vel.z = new ParticleSystem.MinMaxCurve(-220f);
        var pr = go.GetComponent<ParticleSystemRenderer>();
        Material dotMat = dust != null ? dust.GetComponent<ParticleSystemRenderer>().sharedMaterial : spriteBase;
        pr.sharedMaterial = dotMat;
        pr.renderMode = ParticleSystemRenderMode.Stretch;
        pr.velocityScale = 0.25f;   // long thin streaks along the road
        pr.lengthScale = 2f;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    void SpawnCloud(float depth)
    {
        if (cloudBase == null || cloudTex == null) return;
        Texture2D tex = cloudTex[Random.Range(0, cloudTex.Length)];
        if (tex == null) return;
        var mat = new Material(cloudBase) { mainTexture = tex };
        mat.SetTexture("_BaseMap", tex);
        mat.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0f));
        GameObject q = Quad("Cloud", mat);
        q.GetComponent<Renderer>().enabled = true;
        // Somewhere around the tunnel of view, but never right in the middle.
        float ang = Random.Range(0f, Mathf.PI * 2f);
        float rad = Random.Range(0.45f, 1.1f) * depth * 0.6f + 60f;
        q.transform.position = origin + new Vector3(Mathf.Cos(ang) * rad * 1.5f, Mathf.Sin(ang) * rad * 0.9f, depth);
        q.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        float size = Random.Range(0.55f, 0.9f) * depth * 0.9f + 120f;
        q.transform.localScale = new Vector3(size, size, 1f);
        clouds.Add((q.transform, mat, Random.Range(-4f, 4f)));
    }

    void UpdateClouds()
    {
        if (cloudTex == null) return;
        for (int i = clouds.Count - 1; i >= 0; i--)
        {
            var c = clouds[i];
            c.t.position += Vector3.back * CloudSpeed * Time.deltaTime;
            c.t.Rotate(0f, 0f, c.spin * Time.deltaTime);
            float d = c.t.position.z - origin.z;
            // Fade in from the far haze, fade out just before it sweeps past us.
            // Gone well before it gets close enough to fill the screen.
            float a = Mathf.Clamp01((CloudFar - d) / 250f) * Mathf.SmoothStep(0f, 1f, (d - 300f) / 350f) * 0.7f;
            c.m.SetColor("_BaseColor", new Color(1f, 1f, 1f, a));
            if (d < 300f) { Destroy(c.t.gameObject); clouds.RemoveAt(i); }
        }
        // Keep a steady stream coming.
        while (clouds.Count < 12) SpawnCloud(CloudFar);
    }

    // ---------- Planets drifting past: big, slow, always off to the side ----------

    void SpawnPlanet(float depth)
    {
        if (cloudBase == null || planetTex == null) return;
        int pick = Random.Range(0, planetTex.Length);
        Texture2D tex = planetTex[pick];
        if (tex == null) return;
        var mat = new Material(cloudBase) { mainTexture = tex };
        mat.SetTexture("_BaseMap", tex);
        mat.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0f));
        GameObject q = Quad("Cloud", mat);
        q.GetComponent<Renderer>().enabled = true;
        float side = Random.value < 0.5f ? -1f : 1f;
        if (theme.planetsAreMountains)
        {
            // Far away, standing in the fog at the horizon, off to one side; they drift outward as we pass.
            float h = Random.Range(0.32f, 0.5f) * depth;
            q.transform.position = origin + new Vector3(side * Random.Range(0.32f, 0.62f) * depth, -0.12f * depth + h * 0.35f, depth);
            q.transform.localScale = new Vector3(h * 0.8f * (Random.value < 0.5f ? -1f : 1f), h, 1f);
            planets.Add((q.transform, mat, 0f));
            // A bank of cloud around its foot, slightly in front, so it rises out of the clouds.
            Texture2D fogTex = Resources.Load<Texture2D>(folder + "/FogBank");
            if (fogTex != null)
            {
                var fm = new Material(cloudBase) { mainTexture = fogTex };
                fm.SetTexture("_BaseMap", fogTex);
                fm.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0f));
                GameObject fog = Quad("Cloud", fm);
                fog.GetComponent<Renderer>().enabled = true;
                Vector3 mp = q.transform.position;
                fog.transform.position = new Vector3(mp.x + Random.Range(-0.08f, 0.08f) * h, mp.y - h * 0.36f, depth - 4f);
                fog.transform.localScale = new Vector3(h * Random.Range(1.5f, 1.9f), h * 0.5f, 1f);
                planets.Add((fog.transform, fm, 0f));
            }
            return;
        }
        q.transform.position = origin + new Vector3(side * Random.Range(0.3f, 0.5f) * depth, Random.Range(-0.25f, 0.3f) * depth, depth);
        float size = (pick < 2 ? Random.Range(0.28f, 0.4f) : Random.Range(0.1f, 0.16f)) * depth;
        q.transform.localScale = new Vector3(size, size, 1f);
        q.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(-20f, 20f));
        planets.Add((q.transform, mat, Random.Range(-1.5f, 1.5f)));
    }

    void UpdatePlanets()
    {
        if (planetTex == null) return;
        for (int i = planets.Count - 1; i >= 0; i--)
        {
            var c = planets[i];
            c.t.position += Vector3.back * (theme.planetsAreMountains ? 45f : 85f) * Time.deltaTime;
            c.t.Rotate(0f, 0f, c.spin * Time.deltaTime);
            float d = c.t.position.z - origin.z;
            float a = theme.planetsAreMountains
                ? Mathf.Clamp01((1250f - d) / 250f) * Mathf.SmoothStep(0f, 1f, (d - 650f) / 300f)   // solid; the haze is in the colors
                : Mathf.Clamp01((1250f - d) / 200f) * Mathf.SmoothStep(0f, 1f, (d - 420f) / 300f) * 0.95f;
            c.m.SetColor("_BaseColor", new Color(1f, 1f, 1f, a));
            if (d < (theme.planetsAreMountains ? 650f : 420f)) { Destroy(c.t.gameObject); planets.RemoveAt(i); }
        }
        if (Time.time >= nextPlanet && planets.Count < (theme.planetsAreMountains ? 8 : 2))
        {
            SpawnPlanet(1250f);
            nextPlanet = Time.time + (theme.planetsAreMountains ? Random.Range(4f, 7f) : Random.Range(7f, 12f));
        }
    }

    void SpawnDrifter()
    {
        Texture2D tex = spriteTex[Random.Range(0, spriteTex.Length)];
        if (tex == null || spriteBase == null) return;
        var mat = new Material(spriteBase) { mainTexture = tex };
        mat.SetTexture("_BaseMap", tex);
        mat.SetColor("_BaseColor", Color.clear);
        GameObject q = Quad("Drifter", mat);
        // Start far away and off to a side, so it slides outward as it comes closer.
        float side = Random.value < 0.5f ? -1f : 1f;
        q.transform.position = origin + new Vector3(side * Random.Range(180f, 420f), Random.Range(-200f, 220f), 1150f);
        q.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        float size = Random.Range(220f, 360f);
        q.transform.localScale = new Vector3(size, size, 1f);
        drifters.Add((q.transform, mat, Time.time));
    }

    GameObject Quad(string name, Material mat)
    {
        // Never wrap: sampling past an edge would show the opposite side as a hard line.
        if (mat.mainTexture != null) mat.mainTexture.wrapMode = TextureWrapMode.Clamp;
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var mesh = new Mesh
        {
            vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f) },
            uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) },
            triangles = new[] { 0, 2, 1, 2, 3, 1 },
        };
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.enabled = shown == true;
        if (name != "Drifter" && name != "Cloud") owned.Add(r);
        return go;
    }

    void BuildDust()
    {
        if (spriteBase == null) return;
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
        var mat = new Material(spriteBase) { mainTexture = dot };
        mat.SetTexture("_BaseMap", dot);

        var go = new GameObject("VistaStars");
        go.transform.SetParent(transform, false);
        go.transform.position = origin + new Vector3(0f, 0f, 1200f);
        dust = go.AddComponent<ParticleSystem>();
        dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = dust.main;
        main.loop = true;
        main.playOnAwake = false;
        main.startLifetime = 1200f / 170f;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(1.4f * theme.starSize, 3.2f * theme.starSize);
        var colors = new Gradient();
        colors.SetKeys(
            new[] { new GradientColorKey(theme.starA, 0f), new GradientColorKey(theme.starB, 0.5f), new GradientColorKey(theme.starC, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        main.startColor = new ParticleSystem.MinMaxGradient(colors) { mode = ParticleSystemGradientMode.RandomColor };
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 2000;
        var emission = dust.emission;
        emission.rateOverTime = 220f;
        var shape = dust.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(1500f, 900f, 1f);
        var vel = dust.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(0f);
        vel.y = new ParticleSystem.MinMaxCurve(0f);
        vel.z = new ParticleSystem.MinMaxCurve(-170f);
        var col = dust.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 1f) });
        col.color = g;
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = mat;
        pr.renderMode = ParticleSystemRenderMode.Stretch;
        pr.velocityScale = 0.02f;
        pr.lengthScale = 1.5f;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }
}
