using UnityEngine;

/// <summary>
/// Looks only: a pair of blue engine flames streaming out of the back of the ship. Built from code with the existing
/// BurstAdditive material, so it needs no new art. The flame follows the ship instead of being parented to
/// it, so the scripts that tint, measure or copy the ship's renderers never see it. It hides whenever the
/// ship's hull is hidden (explosion, tutorial ghost).
/// </summary>
public class ShipThrusters : MonoBehaviour
{
    [Tooltip("Colour at the nozzle.")]
    public Color hotColor = new Color(0.75f, 0.95f, 1f);
    [Tooltip("Colour of the body of the flame.")]
    public Color flameColor = new Color(0.2f, 0.55f, 1f);
    [Tooltip("Colour of the tail as it fades out.")]
    public Color tailColor = new Color(0.05f, 0.2f, 1f);
    [Tooltip("Flame thickness as a share of the ship's width.")]
    [Range(0.02f, 0.5f)] public float width = 0.12f;
    [Tooltip("Flame length as a share of the ship's width.")]
    [Range(0.1f, 2f)] public float length = 0.45f;
    [Tooltip("How far each flame sits left and right of the nozzle, as a share of the ship's width.")]
    [Range(0f, 0.5f)] public float spread = 0.06f;
    [Tooltip("Moves the nozzle right/up from the middle of the ship's back, as a share of the ship's width.")]
    public Vector2 nozzleOffset = new Vector2(0f, -0.04f);

    GameObject root;
    Material material;
    Renderer hull;
    Vector3 nozzleLocal;

    void Start()
    {
        Material additive = Resources.Load<Material>("VFX/BurstAdditive");
        if (additive == null || !FindHull(out Bounds local)) return;

        float shipWidth = local.size.x * transform.lossyScale.x;
        nozzleLocal = new Vector3(local.center.x + nozzleOffset.x * local.size.x,
            local.center.y + nozzleOffset.y * local.size.x, local.min.z);

        material = new Material(additive) { name = "ThrusterFlame" };
        material.SetTexture("_BaseMap", ShipExplosion.SoftDot());

        root = new GameObject("ShipThrusters");
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * shipWidth * spread;
            MakeFlame("Flame", x, shipWidth * width, shipWidth * length, 70f, 1f);
            MakeFlame("Core", x, shipWidth * width * 0.5f, shipWidth * length * 0.55f, 50f, 0.5f);
        }
        Follow();
    }

    /// <summary>Box around the ship's meshes in the ship's own space, so the back is its lowest z.</summary>
    bool FindHull(out Bounds local)
    {
        local = new Bounds();
        bool found = false;
        PlayerShooter shooter = GetComponent<PlayerShooter>();
        Transform gun = shooter != null ? shooter.gunPivot : null;
        foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>())
        {
            Renderer r = filter.GetComponent<MeshRenderer>();
            if (r == null || filter.sharedMesh == null) continue;
            if (gun != null && filter.transform.IsChildOf(gun)) continue; // the gun turns, and sits above the hull
            if (hull == null) hull = r;
            Bounds b = filter.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                Vector3 p = transform.InverseTransformPoint(filter.transform.TransformPoint(b.center + Vector3.Scale(b.extents, corner)));
                if (found) local.Encapsulate(p); else local = new Bounds(p, Vector3.zero);
                found = true;
            }
        }
        return found;
    }

    void MakeFlame(string name, float sideways, float size, float reach, float rate, float tint)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        go.transform.localPosition = new Vector3(sideways, 0f, 0f);
        var ps = go.AddComponent<ParticleSystem>();

        const float life = 0.3f;
        var main = ps.main;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.Local; // stays glued to the ship while it dashes
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.7f, life);
        main.startSpeed = new ParticleSystem.MinMaxCurve(reach / life * 0.8f, reach / life);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.8f, size * 1.2f);
        main.startColor = Color.white;
        main.maxParticles = 80;

        var emission = ps.emission;
        emission.rateOverTime = rate;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 3f;
        shape.radius = size * 0.2f;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.15f)));

        var colorOverLife = ps.colorOverLifetime;
        colorOverLife.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(Color.Lerp(Color.white, hotColor, tint), 0f),
                new GradientColorKey(Color.Lerp(hotColor, flameColor, tint), 0.35f),
                new GradientColorKey(Color.Lerp(flameColor, tailColor, tint), 1f),
            },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.4f), new GradientAlphaKey(0f, 1f) });
        colorOverLife.color = gradient;

        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.renderMode = ParticleSystemRenderMode.Billboard;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        pr.sharedMaterial = material;
    }

    void LateUpdate() => Follow();

    void Follow()
    {
        if (root == null) return;
        bool visible = hull != null && hull.enabled && hull.gameObject.activeInHierarchy;
        if (root.activeSelf != visible) root.SetActive(visible);
        // The flame shoots along its own forward, so face it out of the ship's back.
        root.transform.SetPositionAndRotation(transform.TransformPoint(nozzleLocal),
            transform.rotation * Quaternion.Euler(0f, 180f, 0f));
    }

    void OnDisable()
    {
        if (root != null) root.SetActive(false);
    }

    void OnDestroy()
    {
        if (root != null) Destroy(root);
        if (material != null) Destroy(material);
    }
}
