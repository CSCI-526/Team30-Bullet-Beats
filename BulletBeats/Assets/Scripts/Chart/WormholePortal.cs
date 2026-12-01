using System;
using UnityEngine;

/// <summary>
/// A coloured whirlpool the ship enters by moving onto its W/A/S/D stand (or close enough).
/// The look is the Vortex quad on <c>Prefabs/WormholePortal</c>, drawn by BulletBeats/WormholeVortex.
/// A large "ENTER" tag shows on the first portal ever, then never again.
/// </summary>
public class WormholePortal : MonoBehaviour
{
    const string EnterPref = "BulletBeats.WormholeEnterShown";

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
    TextMesh enterLabel;

    void Awake()
    {
        face = GetComponentInChildren<MeshRenderer>();
        if (face == null) face = BuildFallback();
        faceScale = face.transform.localScale;
        material = face.material;
        Texture mouth = Resources.Load<Texture2D>("VFX/Wormhole/WormholeMouth");
        if (mouth != null) material.SetTexture("_MainTex", mouth);
        ApplyColor(color);
        BuildEnterLabel();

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
            // Stronger breathe so it reads as a doorway, not a rock.
            float pulse = 1f + Mathf.Sin(spin * 2.6f) * 0.08f;
            face.transform.localScale = faceScale * pulse;
        }
        if (enterLabel != null)
        {
            float bob = Mathf.Sin(spin * 3.1f) * 0.12f;
            enterLabel.transform.localPosition = new Vector3(0f, radius * 1.7f + bob, 0f);
            float blink = 0.75f + 0.25f * Mathf.Sin(spin * 4.2f);
            Color c = enterLabel.color;
            c.a = blink;
            enterLabel.color = c;
        }
        if (Consumed) return;

        PlayerHealth ship = PlayerHealth.Instance;
        if (ship == null) return;
        if (!Reached(ship)) return;
        Consumed = true;
        Entered?.Invoke(this);
        if (face != null) face.enabled = false;
        if (enterLabel != null) enterLabel.gameObject.SetActive(false);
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
        if (enterLabel != null)
            enterLabel.color = new Color(Mathf.Min(1f, next.r + 0.35f), Mathf.Min(1f, next.g + 0.35f), Mathf.Min(1f, next.b + 0.35f), 1f);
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

    void BuildEnterLabel()
    {
        // Teach once: later portals keep the pulse, but skip the word.
        if (PlayerPrefs.GetInt(EnterPref, 0) != 0) return;
        PlayerPrefs.SetInt(EnterPref, 1);
        PlayerPrefs.Save();

        var go = new GameObject("Enter");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, radius * 1.7f, 0f);
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one * 0.7f;
        enterLabel = go.AddComponent<TextMesh>();
        enterLabel.text = "ENTER";
        enterLabel.anchor = TextAnchor.MiddleCenter;
        enterLabel.alignment = TextAlignment.Center;
        enterLabel.fontSize = 72;
        enterLabel.characterSize = 0.2f;
        enterLabel.fontStyle = FontStyle.Bold;
        enterLabel.color = Color.white;
        // Built-in font ships in WebGL; no OS font lookup.
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font != null) enterLabel.font = font;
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
