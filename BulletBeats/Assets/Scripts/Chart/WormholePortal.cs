using System;
using UnityEngine;

/// <summary>
/// A coloured whirlpool the ship enters by moving onto its W/A/S/D stand (or close enough).
/// The look is the Vortex quad on <c>Prefabs/WormholePortal</c>, drawn by BulletBeats/WormholeVortex.
/// </summary>
public class WormholePortal : MonoBehaviour
{
    public Color color = new Color(0.72f, 0.28f, 1f, 1f);
    public float radius = 2.6f;
    [Tooltip("Fallback: ship origin within this distance counts as entering.")]
    public float enterRadius = 3.2f;

    public bool Consumed { get; private set; }
    public event Action<WormholePortal> Entered;

    /// <summary>The W/A/S/D stand that opens this portal; dash there to enter even if the art is inset.</summary>
    public PlayerMovement.Spot? Stand { get; private set; }

    Renderer face;
    Material material;
    Vector3 faceScale;
    float spin;

    void Awake()
    {
        face = GetComponentInChildren<MeshRenderer>();
        if (face == null) face = BuildFallback();
        faceScale = face.transform.localScale;
        material = face.material;
        Texture mouth = Resources.Load<Texture2D>("VFX/Wormhole/WormholeMouth");
        if (mouth != null) material.SetTexture("_MainTex", mouth);
        ApplyColor(color);

        SphereCollider body = GetComponent<SphereCollider>();
        if (body == null) body = gameObject.AddComponent<SphereCollider>();
        body.isTrigger = true;
        body.radius = enterRadius;
    }

    /// <summary>Which stand opens this portal when the ship parks there.</summary>
    public void BindStand(PlayerMovement.Spot spot) => Stand = spot;

    void Update()
    {
        spin += Time.deltaTime;
        if (face != null)
        {
            float pulse = 1f + Mathf.Sin(spin * 2.4f) * 0.03f;
            face.transform.localScale = faceScale * pulse;
        }
        if (Consumed) return;

        PlayerHealth ship = PlayerHealth.Instance;
        if (ship == null) return;
        if (!Reached(ship)) return;
        Consumed = true;
        Entered?.Invoke(this);
        if (face != null) face.enabled = false;
    }

    bool Reached(PlayerHealth ship)
    {
        // Prefer the stand: the vortex is pulled inward for framing, so distance alone can miss.
        if (Stand.HasValue && ship.TryGetComponent(out PlayerMovement move)
            && move.Current == Stand.Value && !move.IsDashing)
            return true;

        Vector3 gap = ship.transform.position - transform.position;
        Camera cam = DisplayCamera.Find();
        if (cam == null) cam = Camera.main;
        if (cam != null) gap = Vector3.ProjectOnPlane(gap, cam.transform.forward);
        return gap.magnitude <= enterRadius;
    }

    void LateUpdate()
    {
        Camera cam = DisplayCamera.Find();
        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        transform.rotation = Quaternion.LookRotation(cam.transform.forward, cam.transform.up);
    }

    public void ApplyColor(Color next)
    {
        color = next;
        if (material != null) material.SetColor("_Color", next);
    }

    public void Close()
    {
        Consumed = true;
        gameObject.SetActive(false);
    }

    void OnDestroy()
    {
        if (material != null) Destroy(material);
    }

    Renderer BuildFallback()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = "Vortex";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform, false);
        go.transform.localScale = Vector3.one * radius * 2.15f;
        Shader shader = Shader.Find("BulletBeats/WormholeVortex");
        if (shader != null) go.GetComponent<MeshRenderer>().sharedMaterial = new Material(shader);
        return go.GetComponent<MeshRenderer>();
    }
}
