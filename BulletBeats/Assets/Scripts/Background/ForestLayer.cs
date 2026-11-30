using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Cosmic forest for a <see cref="SpaceVista"/> theme: two walls of crimson trees (groves and
/// leaning trees) line the left and right edges and stream toward the camera, so it feels like
/// flying down a corridor through a thick forest. Trunk bases always sit below the bottom of the
/// frame and fade into a low mist; far trees are small, blurred and hazy. Also a distant blue
/// planet, a few drifting leaves, and a crimson glider in the upper corner. The center stays open.
/// </summary>
public class ForestLayer : MonoBehaviour
{
    struct Kind { public Texture2D near, far; public float trunk; public bool left; }

    Vector3 origin;
    Camera cam;
    Material baseMat;
    readonly List<Kind> kinds = new List<Kind>();
    Texture2D leafTex, mistTex;
    bool on;
    float nextLeft, nextRight, nextLeaf, nextFarL, nextFarR, nextRimL, nextRimR;

    readonly List<(Transform t, Material m, bool far)> trees = new List<(Transform, Material, bool)>();
    readonly List<(Transform t, Material m, Vector3 vel, float spin)> leaves = new List<(Transform, Material, Vector3, float)>();
    readonly List<Transform> mist = new List<Transform>();
    Transform planet, glider;
    readonly List<Transform> morePlanets = new List<Transform>();
    Texture2D planetTex;

    const float Far = 1500f, Speed = 95f, NearCut = 420f, Gap = 1.0f;

    public void Init(Vector3 cameraPos, string folder, int unused, bool extras)
    {
        origin = cameraPos;
        cam = DisplayCamera.Find();
        if (cam == null) cam = Camera.main;
        baseMat = Resources.Load<Material>(folder + "/CloudLayer");
        // trunk = where the trunks stand, as a fraction of the image width
        AddKind(folder, "SideL0", 0.33f, true);
        AddKind(folder, "SideL1", 0.14f, true);
        AddKind(folder, "SideR0", 0.66f, false);
        AddKind(folder, "SideR1", 0.79f, false);
        mistTex = Resources.Load<Texture2D>(folder + "/GroundMist");
        if (extras)
        {
            leafTex = Resources.Load<Texture2D>(folder + "/Leaf");
            planetTex = Resources.Load<Texture2D>(folder + "/BigPlanet");
            planet = Sprite(planetTex, 0.6f, out _).transform;
            glider = Sprite(Resources.Load<Texture2D>(folder + "/Glider"), 0.7f, out _).transform;
        }
        SetOn(false);
    }

    void AddKind(string folder, string name, float trunk, bool left)
    {
        var k = new Kind
        {
            near = Resources.Load<Texture2D>(folder + "/" + name),
            far = Resources.Load<Texture2D>(folder + "/" + name + "Far"),
            trunk = trunk, left = left,
        };
        if (k.near != null) kinds.Add(k);
    }

    float Aspect => cam != null ? cam.aspect : 16f / 9f;
    float HalfH(float d) => d * Mathf.Tan(30f * Mathf.Deg2Rad);

    public void SetOn(bool value)
    {
        on = value;
        foreach (var t in trees) Destroy(t.t.gameObject);
        trees.Clear();
        foreach (var l in leaves) Destroy(l.t.gameObject);
        leaves.Clear();
        foreach (Transform m in mist) Destroy(m.gameObject);
        mist.Clear();
        if (planet != null) planet.gameObject.SetActive(value);
        foreach (Transform p in morePlanets) Destroy(p.gameObject);
        morePlanets.Clear();
        if (glider != null) glider.gameObject.SetActive(value);
        if (!value) return;
        if (planet != null)
        {
            planet.position = origin + new Vector3(640f, 340f, 1350f);
            planet.localScale = new Vector3(85f, 85f, 1f);
            // A few more of the same planet scattered in the sky, never near the middle.
            for (int i = 0; i < 3; i++)
            {
                Transform p = Sprite(planetTex, 0.75f, out Material pm).transform;
                float d = Random.Range(1200f, 1400f);
                float hh = HalfH(d), hw = hh * Aspect;
                float side = i == 1 ? 1f : -1f;
                p.position = origin + new Vector3(side * hw * Random.Range(0.35f, 0.85f), hh * Random.Range(0.3f, 0.8f), d);
                float size = Random.Range(30f, 60f);
                p.localScale = new Vector3(size, size, 1f);
                p.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                pm.SetColor("_BaseColor", new Color(Random.Range(0.7f, 0.85f), Random.Range(0.65f, 0.8f), 0.9f, 0.5f));
                morePlanets.Add(p);
            }
        }
        // Fill both walls along the whole corridor, near trees in front and a blurred band behind.
        for (float d = 500f; d < Far; d += 110f)
        {
            SpawnTree(true, d, false);
            SpawnTree(false, d + 40f, false);
        }
        for (float d = 900f; d < 1450f; d += 45f)
        {
            SpawnTree(true, d, true);
            SpawnTree(false, d + 20f, true);
        }
        for (float d = 650f; d < Far; d += 150f)
        {
            SpawnTree(true, d, false, true);
            SpawnTree(false, d + 70f, false, true);
        }
        BuildMist();
        nextLeft = nextRight = nextFarL = nextFarR = nextRimL = nextRimR = Time.time;
    }

    void Update()
    {
        if (!on) return;
        float dt = Time.deltaTime;

        for (int i = trees.Count - 1; i >= 0; i--)
        {
            var t = trees[i];
            t.t.position += Vector3.back * Speed * dt;
            float d = t.t.position.z - origin.z;
            // Far trees: hazy violet; near trees: full color but a touch dull so asteroids pop.
            float haze = Mathf.InverseLerp(500f, Far, d);
            float fadeIn = Mathf.Clamp01((Far - d) / 220f);
            float fadeOut = t.far ? Mathf.SmoothStep(0f, 1f, (d - 700f) / 200f) : Mathf.SmoothStep(0f, 1f, (d - NearCut) / 200f);
            Color c = Color.Lerp(new Color(0.46f, 0.40f, 0.50f), new Color(0.22f, 0.18f, 0.30f), haze);
            c.a = fadeIn * fadeOut;
            t.m.SetColor("_BaseColor", c);
            if (d < (t.far ? 700f : NearCut)) { Destroy(t.t.gameObject); trees.RemoveAt(i); }
        }
        // Keep the walls continuous: a new tree enters at the far end every ~Gap seconds per side.
        if (Time.time >= nextLeft) { SpawnTree(true, Far, false); nextLeft = Time.time + Gap * Random.Range(0.75f, 1.2f); }
        if (Time.time >= nextRight) { SpawnTree(false, Far, false); nextRight = Time.time + Gap * Random.Range(0.75f, 1.2f); }
        if (Time.time >= nextRimL) { SpawnTree(true, Far, false, true); nextRimL = Time.time + Random.Range(1.2f, 1.8f); }
        if (Time.time >= nextRimR) { SpawnTree(false, Far, false, true); nextRimR = Time.time + Random.Range(1.2f, 1.8f); }
        if (Time.time >= nextFarL) { SpawnTree(true, 1450f, true); nextFarL = Time.time + 0.5f * Random.Range(0.7f, 1.3f); }
        if (Time.time >= nextFarR) { SpawnTree(false, 1450f, true); nextFarR = Time.time + 0.5f * Random.Range(0.7f, 1.3f); }

        if (leafTex != null)
        {
            for (int i = leaves.Count - 1; i >= 0; i--)
            {
                var l = leaves[i];
                l.t.position += l.vel * dt;
                l.t.Rotate(0f, 0f, l.spin * dt);
                float d = l.t.position.z - origin.z;
                float a = Mathf.Clamp01((900f - d) / 150f) * Mathf.Clamp01((d - 120f) / 120f) * 0.55f;
                l.m.SetColor("_BaseColor", new Color(1f, 1f, 1f, a));
                if (d < 120f) { Destroy(l.t.gameObject); leaves.RemoveAt(i); }
            }
            if (Time.time >= nextLeaf && leaves.Count < 10)
            {
                SpawnLeaf();
                nextLeaf = Time.time + Random.Range(0.6f, 1.4f);
            }
        }

        if (glider != null)
        {
            // Near the hearts (top-left), drifting in a small, slow loop with gently beating wings.
            float d = 700f;
            float halfH = HalfH(d), halfW = halfH * Aspect;
            float w = 0.13f * 2f * halfW;
            float t = Time.time;
            float ox = Mathf.Sin(t * 0.35f) * halfW * 0.06f;
            float oy = Mathf.Sin(t * 0.7f) * halfH * 0.035f;
            glider.position = origin + new Vector3(-halfW * 0.62f + ox, halfH * 0.48f + oy, d);
            float flap = 1f + Mathf.Sin(t * 1.6f) * 0.08f;
            glider.localScale = new Vector3(-w, w * 0.5f * flap, 1f); // faces right, into the screen
            glider.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 0.4f) * 1.2f);
        }
    }

    void SpawnTree(bool left, float depth, bool far, bool rim = false)
    {
        var options = kinds.FindAll(k => k.left == left);
        if (options.Count == 0) return;
        Kind k = options[Random.Range(0, options.Count)];
        Texture2D tex = far ? k.far : k.near;
        if (tex == null) return;
        GameObject q = Sprite(tex, 0f, out Material m);

        float halfH = HalfH(depth), halfW = halfH * Aspect;
        // Tall enough to fill most of the screen height; the base sits below the bottom edge.
        float sideSign = left ? -1f : 1f;
        float h, w, trunkX, baseY;
        if (far)
        {
            // Distant forest band: low in the middle, climbing toward both sides (a bowl).
            h = Random.Range(0.3f, 0.48f) * halfH;
            w = h * tex.width / tex.height;
            trunkX = sideSign * halfW * Mathf.Lerp(0.05f, 1.05f, Mathf.Sqrt(Random.value));
            float edge = Mathf.Clamp01(Mathf.Abs(trunkX) / halfW);
            baseY = -halfH * (0.78f - 0.4f * edge * edge);
        }
        else if (rim)
        {
            // Bowl rim: a taller, narrower tree right at the side edge.
            // Side walls (as sketched): from below the frame up to ~a third from the top,
            // reaching only about a fifth of the screen width in from the edge.
            h = Random.Range(1.25f, 1.45f) * halfH;
            w = h * tex.width / tex.height * 0.55f;
            float reachIn = (left ? 1f - k.trunk : k.trunk) * w;
            trunkX = sideSign * Mathf.Max(halfW * Random.Range(0.98f, 1.06f), halfW * 0.6f + reachIn);
            baseY = -halfH * 1.08f;
        }
        else
        {
            // Low canopy band along the bottom (the look you liked), set a little lower.
            h = Random.Range(0.8f, 1.0f) * halfH;
            w = h * tex.width / tex.height;
            trunkX = sideSign * halfW * Random.Range(0.92f, 1.08f);
            baseY = -halfH * 1.13f;
        }
        float centerX = trunkX + (0.5f - k.trunk) * w;
        q.transform.position = origin + new Vector3(centerX, baseY + h * 0.5f, depth + Random.Range(-15f, 15f));
        q.transform.localScale = new Vector3(w, h, 1f);
        trees.Add((q.transform, m, far));
    }

    void BuildMist()
    {
        if (mistTex == null) return;
        // Low mist bands at a few depths so tree roots and the far forest melt into the ground.
        foreach (float d in new[] { 1300f, 950f, 650f })
        {
            GameObject q = Sprite(mistTex, 0.85f, out Material mm);
            mm.SetColor("_BaseColor", new Color(0.5f, 0.42f, 0.55f, 0.8f)); // dark, low-key mist
            float halfH = HalfH(d), halfW = halfH * Aspect;
            q.transform.position = origin + new Vector3(0f, -halfH * 0.8f, d - 30f);
            q.transform.localScale = new Vector3(halfW * 2.6f, halfH * 0.75f, 1f);
            mist.Add(q.transform);
        }
    }

    void SpawnLeaf()
    {
        GameObject q = Sprite(leafTex, 0f, out Material m);
        float d = 900f;
        float side = Random.value < 0.5f ? -1f : 1f;
        q.transform.position = origin + new Vector3(side * Random.Range(0.25f, 0.8f) * d * 0.9f, Random.Range(-0.2f, 0.45f) * d, d);
        float s = Random.Range(14f, 26f);
        q.transform.localScale = new Vector3(s, s, 1f);
        q.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        leaves.Add((q.transform, m, new Vector3(Random.Range(-8f, 8f), Random.Range(-14f, -5f), -150f), Random.Range(-40f, 40f)));
    }

    GameObject Sprite(Texture2D tex, float alpha, out Material m)
    {
        var go = new GameObject("ForestSprite");
        go.transform.SetParent(transform, false);
        m = new Material(baseMat) { mainTexture = tex };
        if (tex != null) { m.SetTexture("_BaseMap", tex); tex.wrapMode = TextureWrapMode.Clamp; }
        m.SetColor("_BaseColor", new Color(1f, 1f, 1f, alpha));
        var mesh = new Mesh
        {
            vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f) },
            uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) },
            triangles = new[] { 0, 2, 1, 2, 3, 1 },
        };
        mesh.RecalculateBounds();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }
}
