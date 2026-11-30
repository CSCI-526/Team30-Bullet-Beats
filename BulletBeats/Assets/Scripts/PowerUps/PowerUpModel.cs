using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 3D pickup models built from code, no textures: a bomb orb (orange core in a broken violet crystal
/// shell with orbiting shards), a shield (layered faceted crest in the shield's own colour), and a
/// freeze crystal (faceted gem with an orbiting ring and shards). Drawn by BulletBeats/PowerUpGem
/// (Resources/VFX/PowerUps/PowerUpGem), which gives flat facets a key light, rim glow and a glint.
/// </summary>
public class PowerUpModel : MonoBehaviour
{
    struct Spin
    {
        public Transform part;
        public Vector3 axis;
        public float speed;
    }

    readonly List<Spin> spins = new List<Spin>();

    static Material template;
    static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
    static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();

    /// <summary>Builds the model for <paramref name="kind"/> under <paramref name="parent"/>. Null if the gem material is missing.</summary>
    public static Transform Build(Transform parent, PowerUpPickup.Kind kind, Color color, float size)
    {
        if (Template() == null) return null;
        var root = new GameObject("Model");
        root.transform.SetParent(parent, false);
        root.transform.localScale = Vector3.one * size;
        var model = root.AddComponent<PowerUpModel>();
        switch (kind)
        {
            case PowerUpPickup.Kind.Bomb: model.BuildBomb(color); break;
            case PowerUpPickup.Kind.SlowMo: model.BuildFreeze(color); break;
            default: model.BuildShield(color); break;
        }
        return root.transform;
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        foreach (Spin spin in spins)
            if (spin.part != null) spin.part.Rotate(spin.axis, spin.speed * dt, Space.Self);
    }

    // ------------------------------------------------------------------ models

    void BuildBomb(Color core)
    {
        Color shell = new Color(0.62f, 0.33f, 0.98f);
        Part("Core", Sphere(), Mat(core, new Color(1f, 0.95f, 0.65f), 1.1f), Vector3.zero, Vector3.one * 0.58f);
        Part("Shell", ShellPlates(), Mat(shell, new Color(1f, 0.62f, 1f), 0.25f), Vector3.zero, Vector3.one);
        AddShards(7, 1.22f, 0.26f, shell, new Color(1f, 0.6f, 0.3f), -40f);
    }

    void BuildShield(Color face)
    {
        Color frame = Color.Lerp(face, Color.white, 0.55f);
        Color rim = Color.Lerp(face, Color.white, 0.6f);
        Part("Frame", ShieldLayer(1f, -0.12f, 0.18f, 0.06f), Mat(frame, rim, 0.2f), Vector3.zero, Vector3.one);
        Part("Face", ShieldLayer(0.76f, -0.22f, -0.08f, 0.04f), Mat(face, rim, 0.45f), Vector3.zero, Vector3.one);
        Part("Crest", ShieldLayer(0.42f, -0.3f, -0.2f, 0.1f), Mat(Color.Lerp(face, Color.white, 0.3f), Color.white, 0.6f), Vector3.zero, Vector3.one);
    }

    void BuildFreeze(Color ring)
    {
        Color gem = new Color(0.52f, 0.44f, 1f);
        Transform crystal = Part("Crystal", Crystal(), Mat(gem, new Color(0.7f, 0.92f, 1f), 0.3f, 0.9f), Vector3.zero, new Vector3(0.62f, 0.62f, 0.62f));
        AddSpin(crystal, Vector3.up, 55f);
        var tilt = new GameObject("RingTilt").transform;
        tilt.SetParent(transform, false);
        tilt.localRotation = Quaternion.Euler(72f, 0f, -14f);
        Transform halo = Part("Ring", Torus(1.0f, 0.045f), Mat(ring, Color.white, 1.2f), Vector3.zero, Vector3.one, tilt);
        AddSpin(halo, Vector3.forward, 90f);
        AddShards(5, 1.15f, 0.2f, new Color(0.45f, 0.62f, 1f), new Color(0.75f, 0.95f, 1f), 30f);
    }

    void AddShards(int count, float radius, float length, Color body, Color rim, float orbitSpeed)
    {
        var orbit = new GameObject("Shards").transform;
        orbit.SetParent(transform, false);
        Material material = Mat(body, rim, 0.35f);
        for (int i = 0; i < count; i++)
        {
            float a = (i + 0.3f * (i % 2)) / count * Mathf.PI * 2f;
            float y = ((i * 37) % 7 / 6f - 0.5f) * 0.9f;
            var at = new Vector3(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius);
            float s = length * (0.75f + 0.5f * ((i * 53) % 5 / 4f));
            Transform shard = Part("Shard" + i, Shard(), material, at, new Vector3(s * 0.45f, s, s * 0.45f), orbit);
            shard.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 35f + (i % 3) * 20f);
            AddSpin(shard, Vector3.up, 120f + i * 15f);
        }
        AddSpin(orbit, Vector3.up, orbitSpeed);
    }

    Transform Part(string name, Mesh mesh, Material material, Vector3 at, Vector3 scale, Transform parent = null)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent != null ? parent : transform, false);
        go.transform.localPosition = at;
        go.transform.localScale = scale;
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return go.transform;
    }

    void AddSpin(Transform part, Vector3 axis, float speed) =>
        spins.Add(new Spin { part = part, axis = axis, speed = speed });

    // ------------------------------------------------------------------ materials

    static Material Template()
    {
        if (template == null) template = Resources.Load<Material>("VFX/PowerUps/PowerUpGem");
        return template;
    }

    static Material Mat(Color body, Color rim, float glow, float alpha = 1f)
    {
        string key = $"{body}{rim}{glow}{alpha}";
        if (materials.TryGetValue(key, out Material cached) && cached != null) return cached;
        var material = new Material(Template());
        material.SetColor("_Color", body);
        material.SetColor("_Rim", rim);
        material.SetFloat("_Glow", glow);
        material.SetFloat("_Alpha", alpha);
        materials[key] = material;
        return material;
    }

    // ------------------------------------------------------------------ meshes

    /// <summary>Flat-shaded triangles; each one is turned to face away from its piece's centre.</summary>
    class Facets
    {
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<int> triangles = new List<int>();

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 centre)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(normal, (a + b + c) / 3f - centre) < 0f) (b, c) = (c, b);
            int i = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 centre)
        {
            Tri(a, b, c, centre);
            Tri(a, c, d, centre);
        }

        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    static Mesh Cached(string name, System.Func<Mesh> make)
    {
        if (meshes.TryGetValue(name, out Mesh mesh) && mesh != null) return mesh;
        mesh = make();
        meshes[name] = mesh;
        return mesh;
    }

    /// <summary>Long thin double point (an octahedron stretched along Y).</summary>
    static Mesh Shard() => Cached("Shard", () =>
    {
        var f = new Facets();
        Vector3 top = new Vector3(0f, 1f, 0f), bottom = new Vector3(0f, -1f, 0f);
        var ring = new[] { new Vector3(1f, 0.1f, 0f), new Vector3(0f, 0.1f, 0.7f), new Vector3(-1f, 0.1f, 0f), new Vector3(0f, 0.1f, -0.7f) };
        for (int i = 0; i < 4; i++)
        {
            Vector3 a = ring[i], b = ring[(i + 1) % 4];
            f.Tri(top, a, b, Vector3.zero);
            f.Tri(bottom, a, b, Vector3.zero);
        }
        return f.Build("Shard");
    });

    /// <summary>Six-sided gem: point, upper girdle, lower girdle, longer point.</summary>
    static Mesh Crystal() => Cached("Crystal", () =>
    {
        var f = new Facets();
        const int sides = 6;
        Vector3 top = new Vector3(0f, 2.3f, 0f), bottom = new Vector3(0f, -2.6f, 0f);
        var upper = new Vector3[sides];
        var lower = new Vector3[sides];
        for (int i = 0; i < sides; i++)
        {
            float a = i / (float)sides * Mathf.PI * 2f;
            float wobble = 1f + 0.12f * Mathf.Sin(i * 2.3f);
            upper[i] = new Vector3(Mathf.Cos(a) * 0.95f * wobble, 0.9f, Mathf.Sin(a) * 0.95f * wobble);
            lower[i] = new Vector3(Mathf.Cos(a + 0.25f) * 0.85f * wobble, -0.7f, Mathf.Sin(a + 0.25f) * 0.85f * wobble);
        }
        for (int i = 0; i < sides; i++)
        {
            int j = (i + 1) % sides;
            f.Tri(top, upper[i], upper[j], Vector3.zero);
            f.Quad(upper[i], upper[j], lower[j], lower[i], Vector3.zero);
            f.Tri(bottom, lower[i], lower[j], Vector3.zero);
        }
        return f.Build("Crystal");
    });

    /// <summary>Broken crystal shell: curved slabs over a sphere, with gaps and a window in front for the core.</summary>
    static Mesh ShellPlates() => Cached("ShellPlates", () =>
    {
        var f = new Facets();
        float[] bands = { -80f, -46f, -12f, 22f, 54f, 84f };
        const int segments = 6;
        const float inner = 0.66f, outer = 0.86f, gap = 0.1f;
        for (int b = 0; b < bands.Length - 1; b++)
        {
            for (int s = 0; s < segments; s++)
            {
                float lat0 = bands[b], lat1 = bands[b + 1];
                float lon0 = s * 60f + b * 27f, lon1 = lon0 + 60f;
                float latPad = (lat1 - lat0) * gap, lonPad = 60f * gap;
                lat0 += latPad; lat1 -= latPad; lon0 += lonPad; lon1 -= lonPad;

                Vector3 mid = Dir((lat0 + lat1) * 0.5f, (lon0 + lon1) * 0.5f);
                // Open the front (toward the camera, -Z) so the core shows, leaving a couple of plates.
                if (mid.z < -0.5f && (b + s) % 3 != 0) continue;

                Vector3 d00 = Dir(lat0, lon0), d01 = Dir(lat0, lon1), d11 = Dir(lat1, lon1), d10 = Dir(lat1, lon0);
                Vector3 centre = mid * (inner + outer) * 0.5f;
                float lift = outer + 0.04f * ((b * 7 + s * 3) % 3);
                f.Quad(d00 * lift, d01 * lift, d11 * lift, d10 * lift, centre);
                f.Quad(d00 * inner, d01 * inner, d11 * inner, d10 * inner, centre);
                f.Quad(d00 * inner, d01 * inner, d01 * lift, d00 * lift, centre);
                f.Quad(d01 * inner, d11 * inner, d11 * lift, d01 * lift, centre);
                f.Quad(d11 * inner, d10 * inner, d10 * lift, d11 * lift, centre);
                f.Quad(d10 * inner, d00 * inner, d00 * lift, d10 * lift, centre);
            }
        }
        return f.Build("ShellPlates");
    });

    static Vector3 Dir(float lat, float lon)
    {
        float la = lat * Mathf.Deg2Rad, lo = lon * Mathf.Deg2Rad;
        return new Vector3(Mathf.Cos(la) * Mathf.Cos(lo), Mathf.Sin(la), Mathf.Cos(la) * Mathf.Sin(lo));
    }

    /// <summary>Heater-shield outline extruded from <paramref name="front"/> (toward the camera, -Z) to <paramref name="back"/>, with a raised centre.</summary>
    static Mesh ShieldLayer(float scale, float front, float back, float bulge) => Cached($"Shield{scale}", () =>
    {
        List<Vector2> outline = ShieldOutline();
        var f = new Facets();
        Vector2 c2 = new Vector2(0f, 0.05f) * scale;
        Vector3 centre = new Vector3(c2.x, c2.y, (front + back) * 0.5f);
        Vector3 peak = new Vector3(c2.x, c2.y, front - bulge);
        Vector3 backMid = new Vector3(c2.x, c2.y, back);
        for (int i = 0; i < outline.Count; i++)
        {
            Vector2 p = outline[i] * scale, q = outline[(i + 1) % outline.Count] * scale;
            Vector3 pf = new Vector3(p.x, p.y, front), qf = new Vector3(q.x, q.y, front);
            Vector3 pb = new Vector3(p.x, p.y, back), qb = new Vector3(q.x, q.y, back);
            f.Tri(peak, pf, qf, centre);
            f.Tri(backMid, pb, qb, centre);
            f.Quad(pf, qf, qb, pb, centre);
        }
        return f.Build("ShieldLayer");
    });

    static List<Vector2> ShieldOutline()
    {
        var right = new List<Vector2> { new Vector2(0f, 0.84f), new Vector2(0.46f, 1f), new Vector2(0.92f, 0.88f), new Vector2(0.98f, 0.36f) };
        Vector2 from = new Vector2(0.98f, 0.36f), control = new Vector2(0.92f, -0.62f), to = new Vector2(0f, -1.18f);
        const int steps = 7;
        for (int i = 1; i <= steps; i++)
        {
            float t = i / (float)steps;
            right.Add((1 - t) * (1 - t) * from + 2 * (1 - t) * t * control + t * t * to);
        }
        var outline = new List<Vector2>(right);
        for (int i = right.Count - 2; i >= 1; i--)
            outline.Add(new Vector2(-right[i].x, right[i].y));
        return outline;
    }

    /// <summary>Smooth sphere with real normals, for the glowing core.</summary>
    static Mesh Sphere() => Cached("Sphere", () =>
    {
        const int lat = 16, lon = 24;
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var triangles = new List<int>();
        for (int y = 0; y <= lat; y++)
        {
            float la = Mathf.PI * (y / (float)lat - 0.5f);
            for (int x = 0; x <= lon; x++)
            {
                float lo = 2f * Mathf.PI * x / lon;
                var n = new Vector3(Mathf.Cos(la) * Mathf.Cos(lo), Mathf.Sin(la), Mathf.Cos(la) * Mathf.Sin(lo));
                vertices.Add(n);
                normals.Add(n);
            }
        }
        for (int y = 0; y < lat; y++)
            for (int x = 0; x < lon; x++)
            {
                int a = y * (lon + 1) + x, b = a + lon + 1;
                triangles.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
            }
        var mesh = new Mesh { name = "CoreSphere" };
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        return mesh;
    });

    /// <summary>Thin ring in the XY plane.</summary>
    static Mesh Torus(float radius, float tube) => Cached($"Torus{radius}{tube}", () =>
    {
        const int around = 48, sides = 8;
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var triangles = new List<int>();
        for (int i = 0; i <= around; i++)
        {
            float a = 2f * Mathf.PI * i / around;
            var centre = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * radius;
            var outward = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
            for (int j = 0; j <= sides; j++)
            {
                float b = 2f * Mathf.PI * j / sides;
                Vector3 n = outward * Mathf.Cos(b) + Vector3.forward * Mathf.Sin(b);
                vertices.Add(centre + n * tube);
                normals.Add(n);
            }
        }
        for (int i = 0; i < around; i++)
            for (int j = 0; j < sides; j++)
            {
                int a = i * (sides + 1) + j, b = a + sides + 1;
                triangles.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
            }
        var mesh = new Mesh { name = "Ring" };
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        return mesh;
    });
}
