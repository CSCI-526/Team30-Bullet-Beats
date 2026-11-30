using System;
using UnityEngine;

/// <summary>
/// One extra hit on top of the ship's health. <see cref="PlayerHealth.TakeDamage"/> breaks it before
/// any health is lost. While it's up, a glossy bubble surrounds the ship; when it takes a hit it flashes
/// white and shatters (see <see cref="ShieldBubbleFX"/>). Granted by a <see cref="PowerUpPickup"/>.
/// </summary>
public class BasicShield : MonoBehaviour
{
    [Tooltip("Bubble radius in world units. 0 = fit it around the ship's meshes.")]
    public float ringRadius = 0f;
    [Tooltip("When Ring Radius is 0: how much bigger than the ship the bubble is.")]
    public float ringPadding = 1.25f;

    /// <summary>Raised when the shield goes up or breaks, with the new state.</summary>
    public event Action<bool> Changed;

    public bool Active { get; private set; }

    ShieldBubbleFX fx;
    Vector3 localCenter;
    float radius = 1f;

    void Start()
    {
        FitToShip();
        fx = ShieldBubbleFX.Create();
        fx.transform.localScale = Vector3.one * radius;
        Follow();
        if (Active) fx.Show(true);
    }

    void OnEnable()
    {
        if (fx != null && Active) fx.Show(false);
    }

    void OnDisable()
    {
        if (fx != null) fx.Hide();
    }

    void OnDestroy()
    {
        if (fx != null) Destroy(fx.gameObject);
    }

    /// <summary>Raises the shield. Does nothing if it's already up.</summary>
    public void Grant()
    {
        if (Active) return;
        Active = true;
        if (fx != null) fx.Show(true);
        Changed?.Invoke(true);
    }

    /// <returns>True if the shield took the hit (and broke).</returns>
    public bool TryAbsorb()
    {
        if (!Active) return false;
        Active = false;
        if (fx != null) fx.Break(ImpactPoint());
        Changed?.Invoke(false);
        return true;
    }

    // The bubble isn't a child of the ship, so it doesn't count toward the ship's bounds
    // (PowerUpSpawner.ShipCenter) and doesn't scale with it. It follows the ship here instead.
    void LateUpdate() => Follow();

    void Follow()
    {
        if (fx == null) return;
        fx.transform.position = transform.TransformPoint(localCenter);
        Camera cam = DisplayCamera.Find();
        if (cam == null) cam = Camera.main;
        if (cam != null) fx.transform.rotation = Quaternion.LookRotation(cam.transform.forward, cam.transform.up);
    }

    /// <summary>Where on the bubble's rim the hit lands: toward the asteroid that hit it (bubble space, rim = 1).</summary>
    Vector2 ImpactPoint()
    {
        Vector2 fallback = new Vector2(0.7f, 0.7f).normalized;
        if (fx == null) return fallback;
        Vector3 center = fx.transform.position;
        ChartTarget nearest = null;
        float best = float.MaxValue;
        foreach (ChartTarget t in FindObjectsByType<ChartTarget>(FindObjectsSortMode.None))
        {
            float d = (t.transform.position - center).sqrMagnitude;
            if (d < best) { best = d; nearest = t; }
        }
        if (nearest == null) return fallback;
        Vector2 local = fx.transform.InverseTransformPoint(nearest.transform.position);
        return local.sqrMagnitude < 0.02f ? fallback : local.normalized;
    }

    /// <summary>Centers the bubble on the ship's visible body (its origin sits off to the side of the mesh).</summary>
    void FitToShip()
    {
        bool found = false;
        Bounds bounds = default;
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (found) bounds.Encapsulate(r.bounds);
            else bounds = r.bounds;
            found = true;
        }
        Vector3 center = found ? bounds.center : transform.position;
        localCenter = transform.InverseTransformPoint(center);
        float fit = found ? Mathf.Max(bounds.extents.x, bounds.extents.y) * ringPadding : 2f;
        radius = ringRadius > 0f ? ringRadius : fit;
    }
}
