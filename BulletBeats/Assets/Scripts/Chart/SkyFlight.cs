using UnityEngine;

/// <summary>
/// How fast the ship is flying forward. The starfield keeps scrolling on its own clock
/// and this only scales that rate. Bullets do not read it.
/// 1 is a normal cruise. The calm wormhole environment uses 0.5, the same as slow motion.
/// </summary>
public class SkyFlight : MonoBehaviour
{
    public static float Speed = 1f;

    static readonly int ScaleId = Shader.PropertyToID("_ScrollScale");

    Material sky;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        var go = new GameObject("SkyFlight");
        DontDestroyOnLoad(go);
        go.AddComponent<SkyFlight>();
    }

    void Update()
    {
        if (sky == null && !Bind()) return;
        sky.SetFloat(ScaleId, Speed);
    }

    bool Bind()
    {
        GameObject sphere = GameObject.Find("sky_sphere");
        Renderer renderer = sphere != null ? sphere.GetComponent<Renderer>() : null;
        if (renderer == null) return false;
        sky = renderer.material;
        return true;
    }
}
