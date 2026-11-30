using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Written Song only. <see cref="Enabled"/> is the switch: other levels leave it off.
/// Entering a wormhole clears the asteroids, rushes the ship down a coloured tunnel while a
/// W A S D sequence is pressed, then bursts out through an opening black hole into a slow
/// pastel flight in that same colour. Finishing the sequence grants a shield as the ship exits.
/// </summary>
public class WormholeTransit : MonoBehaviour
{
    public static bool Enabled { get; private set; }
    public static bool InTunnel { get; private set; }
    public static bool CalmFlight { get; private set; }
    /// <summary>The black hole is opening; the pastel scene wash should already be up behind it.</summary>
    public static bool Exiting { get; private set; }
    /// <summary>The whole sequence was pressed and the tunnel has time left: the ship surges ahead.</summary>
    public static bool Boosting { get; private set; }
    public static Color Pastel { get; private set; } = Color.white;

    public static WormholeTransit Instance { get; private set; }

    const int MinKeys = 4;
    const int MaxKeys = 12;
    const float ExitSeconds = 0.75f;
    // Hole radius past the screen corners (aspect-corrected), so the tunnel fully clears.
    const float ExitOpenTo = 2.8f;

    Color family;
    float arriveAt;
    float calmUntil;
    float tunnelUntil;
    float tunnelRealtime;
    int index;
    char[] keys = System.Array.Empty<char>();
    bool running;
    bool won;
    bool exiting;
    float exitAge;

    const string TipPref = "BulletBeats.WormholeTipShown";

    GameObject canvasObject;
    Image flash;
    Text tip;
    float tipUntil;
    readonly List<Image> chips = new List<Image>();
    readonly List<Text> keyLabels = new List<Text>();
    static Font keyFont;
    Transform tunnel;
    Material tunnelMaterial;
    PlayerMovement ship;
    float flashAlpha;

    public static void Allow(bool on)
    {
        Enabled = on;
        if (!on && Instance != null) Instance.Shutdown();
    }

    public static void Enter(Color color, float arrive, float until)
    {
        if (!Enabled || Instance == null) return;
        Instance.BeginRun(color, arrive, until);
    }

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        ReleaseShip();
        if (tunnelMaterial != null) Destroy(tunnelMaterial);
        if (canvasObject != null) Destroy(canvasObject);
        if (tunnel != null) Destroy(tunnel.gameObject);
    }

    void BeginRun(Color color, float arrive, float until)
    {
        family = color;
        Color.RGBToHSV(color, out float h, out float s, out float v);
        Pastel = Color.HSVToRGB(h, Mathf.Clamp(s * 0.42f, 0.12f, 0.38f), Mathf.Lerp(v, 1f, 0.55f));
        arriveAt = arrive;
        calmUntil = until;
        float now = SongTime();
        tunnelUntil = arrive;
        tunnelRealtime = Time.unscaledTime + Mathf.Max(0f, arrive - now) + 0.5f;
        running = true;
        won = false;
        exiting = false;
        Exiting = false;
        exitAge = 0f;
        InTunnel = true;
        CalmFlight = false;
        Boosting = false;
        Boom();
        PowerUpSpawner powers = FindFirstObjectByType<PowerUpSpawner>();
        if (powers != null) powers.ClearLive();
        BuildSequence(Mathf.Max(0.8f, tunnelUntil - now));
        ShowTipOnce();
        ShowTunnel(true);
        if (tunnelMaterial != null) tunnelMaterial.SetFloat("_Open", 0f);
        ship = PlayerHealth.Instance != null ? PlayerHealth.Instance.GetComponent<PlayerMovement>() : null;
        if (ship != null) ship.BeginShuttle();
    }

    void Update()
    {
        if (!running) return;
        float now = SongTime();
        flashAlpha = Mathf.MoveTowards(flashAlpha, 0f, Time.unscaledDeltaTime * 1.8f);
        if (flash != null)
        {
            flash.color = new Color(1f, 1f, 1f, flashAlpha);
            flash.enabled = flashAlpha > 0.01f;
        }
        if (tip != null && tip.gameObject.activeSelf && Time.unscaledTime > tipUntil)
            tip.gameObject.SetActive(false);

        if (InTunnel)
        {
            if (exiting) TickExit();
            else
            {
                if (tunnelMaterial != null) tunnelMaterial.SetFloat("_Rush", SkyFlight.Speed);
                ReadKeys();
                PaintKeys();
                if (now >= tunnelUntil || Time.unscaledTime >= tunnelRealtime) BeginExit();
            }
        }

        if (!InTunnel && now >= arriveAt && now < calmUntil)
            CalmFlight = true;
        else if (!InTunnel && now >= calmUntil)
        {
            CalmFlight = false;
            running = false;
        }
    }

    /// <summary>
    /// The black hole at the far end of the tunnel opens past the screen edges so the real sky
    /// shows through, then the ship drops back onto S. A finished sequence grants the shield here
    /// so the SHIELD banner and purple wash pop as the ship bursts out.
    /// </summary>
    void BeginExit()
    {
        if (exiting) return;
        exiting = true;
        Exiting = true;
        exitAge = 0f;
        HideKeys();
        if (won) Reward();
        // Soft flash — a full white blast made the landing look black after it cleared.
        flashAlpha = Mathf.Max(flashAlpha, 0.35f);
        if (tunnelMaterial != null) tunnelMaterial.SetFloat("_Rush", Mathf.Max(SkyFlight.Speed, 14f));
    }

    void TickExit()
    {
        exitAge += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(exitAge / ExitSeconds);
        // Ease out: the hole stays small, then tears open onto the pastel scene already behind it.
        float open = Mathf.Pow(t, 1.6f) * ExitOpenTo;
        if (tunnelMaterial != null)
        {
            tunnelMaterial.SetFloat("_Open", open);
            tunnelMaterial.SetFloat("_Rush", Mathf.Lerp(12f, 22f, t));
        }
        if (t < 1f) return;

        exiting = false;
        Exiting = false;
        InTunnel = false;
        Boosting = false;
        ShowTunnel(false);
        ReleaseShip();
        if (tunnelMaterial != null) tunnelMaterial.SetFloat("_Open", 0f);
    }

    void Reward()
    {
        PlayerHealth health = PlayerHealth.Instance;
        if (health != null && health.TryGetComponent(out BasicShield shield)) shield.Grant();
    }

    void Boom()
    {
        var rocks = new List<ChartTarget>(ChartTarget.Active);
        foreach (ChartTarget rock in rocks)
            if (rock != null) rock.DestroyByBomb();
        EnsureCanvas();
        flashAlpha = 0.9f;
    }

    void BuildSequence(float seconds)
    {
        int count = Mathf.Clamp(Mathf.RoundToInt(seconds / 0.55f), MinKeys, MaxKeys);
        keys = new char[count];
        index = 0;
        const string alphabet = "WASD";
        char previous = ' ';
        for (int i = 0; i < count; i++)
        {
            char next = alphabet[Random.Range(0, alphabet.Length)];
            if (next == previous) next = alphabet[(alphabet.IndexOf(next) + 1) % alphabet.Length];
            keys[i] = next;
            previous = next;
        }
        EnsureCanvas();
        RebuildChips();
    }

    void ReadKeys()
    {
        if (index >= keys.Length) return;
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;
        char pressed = '\0';
        if (keyboard.wKey.wasPressedThisFrame || keyboard.upArrowKey.wasPressedThisFrame) pressed = 'W';
        else if (keyboard.aKey.wasPressedThisFrame || keyboard.leftArrowKey.wasPressedThisFrame) pressed = 'A';
        else if (keyboard.sKey.wasPressedThisFrame || keyboard.downArrowKey.wasPressedThisFrame) pressed = 'S';
        else if (keyboard.dKey.wasPressedThisFrame || keyboard.rightArrowKey.wasPressedThisFrame) pressed = 'D';
        if (pressed == '\0') return;

        if (pressed != keys[index])
        {
            if (ship != null) ship.ShuttleNudge(Direction(pressed) * 0.35f);
            return;
        }
        if (ship != null) ship.ShuttleNudge(Direction(pressed));
        index++;
        if (index >= keys.Length) Succeed();
    }

    /// <summary>Every arrow pressed: the ship surges for the rest of the tunnel; the shield is granted on exit.</summary>
    void Succeed()
    {
        won = true;
        Boosting = true;
        flashAlpha = Mathf.Max(flashAlpha, 0.45f);
        if (ship != null) ship.BoostShuttle();
    }

    static Vector2 Direction(char key)
    {
        switch (key)
        {
            case 'W': return new Vector2(0f, 5.5f);
            case 'A': return new Vector2(-6.5f, 0.4f);
            case 'S': return new Vector2(0f, -4.5f);
            default: return new Vector2(6.5f, 0.4f);
        }
    }

    void ShowTunnel(bool on)
    {
        if (on && tunnel == null) BuildTunnel();
        if (tunnel != null) tunnel.gameObject.SetActive(on);
        if (on && tunnelMaterial != null)
        {
            tunnelMaterial.SetColor("_Color", family);
            tunnelMaterial.SetFloat("_Open", 0f);
        }
    }

    void BuildTunnel()
    {
        Camera cam = DisplayCamera.Find();
        if (cam == null) cam = Camera.main;
        if (cam == null) return;

        Material template = Resources.Load<Material>("VFX/Wormhole/WormholeTunnel");
        if (template == null) return;
        tunnelMaterial = new Material(template);
        Texture wall = Resources.Load<Texture2D>("VFX/Wormhole/WormholeTunnelWall");
        if (wall != null)
        {
            wall.wrapMode = TextureWrapMode.Repeat;
            tunnelMaterial.SetTexture("_MainTex", wall);
        }
        tunnelMaterial.SetColor("_Color", family);
        tunnelMaterial.SetFloat("_Aspect", cam.aspect);

        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = "WormholeTunnel";
        Destroy(go.GetComponent<Collider>());
        tunnel = go.transform;
        tunnel.SetParent(cam.transform, false);
        float dist = 55f;
        float height = 2f * dist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float width = height * cam.aspect;
        tunnel.localPosition = new Vector3(0f, 0f, dist);
        tunnel.localRotation = Quaternion.identity;
        tunnel.localScale = new Vector3(width * 1.15f, height * 1.15f, 1f);
        go.GetComponent<MeshRenderer>().sharedMaterial = tunnelMaterial;
    }

    void EnsureCanvas()
    {
        if (canvasObject != null) return;
        canvasObject = new GameObject("WormholeTransitUI", typeof(Canvas), typeof(CanvasScaler));
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 88;
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;

        flash = NewImage("Boom", canvasObject.transform);
        flash.rectTransform.anchorMin = Vector2.zero;
        flash.rectTransform.anchorMax = Vector2.one;
        flash.rectTransform.offsetMin = flash.rectTransform.offsetMax = Vector2.zero;
        flash.color = new Color(1f, 1f, 1f, 0f);
        flash.raycastTarget = false;

        tip = new GameObject("Tip", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
        tip.rectTransform.SetParent(canvasObject.transform, false);
        tip.rectTransform.anchorMin = new Vector2(0.5f, 1f);
        tip.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        tip.rectTransform.pivot = new Vector2(0.5f, 1f);
        tip.rectTransform.sizeDelta = new Vector2(1400f, 64f);
        tip.rectTransform.anchoredPosition = new Vector2(0f, -36f);
        tip.alignment = TextAnchor.MiddleCenter;
        tip.font = KeyFont();
        tip.fontSize = 32;
        tip.fontStyle = FontStyle.Bold;
        tip.color = Color.white;
        tip.raycastTarget = false;
        tip.text = "Press W A S D in order to ride the wormhole!";
        tip.gameObject.SetActive(false);
    }

    /// <summary>First ride only: a one-line coach at the top (WebGL-safe built-in font).</summary>
    void ShowTipOnce()
    {
        EnsureCanvas();
        if (tip == null) return;
        if (PlayerPrefs.GetInt(TipPref, 0) != 0) return;
        PlayerPrefs.SetInt(TipPref, 1);
        PlayerPrefs.Save();
        tip.gameObject.SetActive(true);
        tipUntil = Time.unscaledTime + 5.5f;
    }

    void RebuildChips()
    {
        foreach (Image chip in chips)
            if (chip != null) Destroy(chip.gameObject);
        chips.Clear();
        keyLabels.Clear();
        float width = 72f;
        float gap = 16f;
        float total = keys.Length * width + (keys.Length - 1) * gap;
        float x = -total * 0.5f + width * 0.5f;
        for (int i = 0; i < keys.Length; i++)
        {
            Image chip = NewImage("Key" + i, canvasObject.transform);
            chip.rectTransform.anchorMin = chip.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            chip.rectTransform.sizeDelta = new Vector2(width, width);
            chip.rectTransform.anchoredPosition = new Vector2(x, 220f);
            chip.raycastTarget = false;
            AddKeyLabel(chip.rectTransform, keys[i]);
            chips.Add(chip);
            x += width + gap;
        }
    }

    void PaintKeys()
    {
        for (int i = 0; i < chips.Count; i++)
        {
            bool done = i < index;
            bool current = i == index;
            Color body = done ? new Color(family.r, family.g, family.b, 0.28f)
                : current ? Color.Lerp(family, Color.white, 0.35f)
                : new Color(family.r, family.g, family.b, 0.55f);
            chips[i].color = body;
            chips[i].rectTransform.localScale = Vector3.one * (current ? 1.12f : 1f);
            if (i < keyLabels.Count)
                keyLabels[i].color = done ? new Color(1f, 1f, 1f, 0.45f) : Color.white;
        }
    }

    void AddKeyLabel(RectTransform chip, char key)
    {
        // Plain W/A/S/D — OS arrow glyphs are missing in the WebGL build.
        var text = new GameObject("Key", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
        text.rectTransform.SetParent(chip, false);
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
        text.alignment = TextAnchor.MiddleCenter;
        text.font = KeyFont();
        text.fontSize = 42;
        text.fontStyle = FontStyle.Bold;
        text.color = Color.white;
        text.raycastTarget = false;
        text.text = key.ToString();
        keyLabels.Add(text);
    }

    static Font KeyFont()
    {
        if (keyFont != null) return keyFont;
        keyFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        return keyFont;
    }

    void HideKeys()
    {
        foreach (Image chip in chips)
            if (chip != null) chip.gameObject.SetActive(false);
        if (tip != null) tip.gameObject.SetActive(false);
    }

    void ReleaseShip()
    {
        if (ship != null) ship.EndShuttle();
    }

    void Shutdown()
    {
        InTunnel = false;
        CalmFlight = false;
        Boosting = false;
        Exiting = false;
        running = false;
        exiting = false;
        won = false;
        ReleaseShip();
        ShowTunnel(false);
        HideKeys();
    }

    static float SongTime()
    {
        BeatClock clock = BeatClock.Instance;
        return clock != null ? clock.SongTime : Time.time;
    }

    static Image NewImage(string name, Transform parent)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.rectTransform.SetParent(parent, false);
        image.raycastTarget = false;
        return image;
    }
}
