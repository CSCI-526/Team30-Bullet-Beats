using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Plays four cycles of 起承转合. 起 and 承 are the same two clips every time. The first 承 has one
/// wormhole, always to zhuan-gjazzminor-cminor; missing it plays zhuan-gjazzminor-cmelodicminor
/// then he-universal-cmario (the default ending 合). Later 承 sections open one to three wormholes
/// to the other 转 clips. A 转 whose last mode matches a 合's first mode opens a wormhole for each
/// of those 合 clips; a 转 with no match goes straight into he-universal-cmario. Clips named
/// zhuan-he-* are 转 and 合 in one, so nothing is spliced after them. The song ends on a 合.
/// </summary>
public class WrittenSongPlayer : MonoBehaviour
{
    public const string LevelId = "written-song";
    public const float Bpm = 80f;
    public const int Cycles = 4;
    public const string FirstBranch = "zhuan-gjazzminor-cminor";
    /// <summary>Played when a 承 wormhole is missed.</summary>
    public const string DefaultZhuan = "zhuan-gjazzminor-cmelodicminor";
    /// <summary>The 合 after the default 转, and the finale if the song would otherwise end on a 转.</summary>
    public const string DefaultHe = "he-universal-cmario";

    [Tooltip("This level only. Off leaves the portal as a tint, without the tunnel run or the slow pastel flight.")]
    public bool wormholeTransit = true;

    public static float Overlap => 4f * (60f / Bpm);

    public bool Ready { get; private set; }
    public float SongEnd => songEnd;

    class Piece
    {
        public AudioClip clip;
        public float masterStart;
        public string role;
        public int cycle;
        public bool armed;
        public bool resolved;
    }

    class Voice
    {
        public AudioSource source;
        public float masterStart;
        public double startDsp;
        public bool busy;
    }

    WrittenSongSet set;
    readonly List<Piece> pieces = new List<Piece>();
    readonly Dictionary<AudioClip, List<ChartNote>> charts = new Dictionary<AudioClip, List<ChartNote>>();
    readonly List<Voice> voices = new List<Voice>();
    readonly List<WormholePortal> open = new List<WormholePortal>();
    readonly Dictionary<WormholePortal, AudioClip> gate = new Dictionary<WormholePortal, AudioClip>();
    BeatClock clock;
    ChartTargetSpawner spawner;
    Piece portalHost;
    float songEnd;
    float lastTime;
    float volume = 0.8f;
    bool playing;
    bool inside;
    float arriveAt;
    float tintUntil;
    Color tintColor = new Color(0.72f, 0.28f, 1f, 1f);

    GameObject tintObject;
    Image tint;
    float tintAlpha;

    public IEnumerator Load()
    {
        set = Resources.Load<WrittenSongSet>("WrittenSongSet");
        if (set == null || set.clips == null)
        {
            Debug.LogError("WrittenSongPlayer: Resources/WrittenSongSet is missing.", this);
            yield break;
        }

        foreach (AudioClip clip in set.clips)
        {
            if (clip == null) continue;
            if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
            while (clip.loadState == AudioDataLoadState.Loading) yield return null;
        }

        BuildPlan();
        if (!Ready) yield break;
        foreach (AudioClip clip in set.clips)
            if (clip != null) ChartFor(clip);
    }

    /// <summary>Song time when the clip that follows <paramref name="piece"/> should start.</summary>
    float HandoffAfter(Piece piece) => piece.masterStart + piece.clip.length - Overlap;

    public List<ChartNote> BuildChart()
    {
        var notes = new List<ChartNote>();
        foreach (Piece piece in pieces)
        {
            if (piece.clip == null) continue;
            List<ChartNote> part = ChartFor(piece.clip);
            for (int i = 0; i < part.Count; i++)
            {
                ChartNote note = part[i];
                note.time += piece.masterStart;
                notes.Add(note);
            }
        }
        return notes;
    }

    public void Begin(BeatClock beatClock, float musicVolume)
    {
        clock = beatClock;
        volume = musicVolume;
        spawner = ChartTargetSpawner.Instance;
        AddVoice();
        AddVoice();

        BuildTint();
        if (clock != null)
        {
            clock.PlayExternal(songEnd);
            clock.songLength = songEnd;
            clock.music = voices[0].source;
        }
        playing = true;
        ConfigureLevel();
        WormholeTransit.Allow(wormholeTransit);
        if (wormholeTransit && GetComponent<WormholeTransit>() == null)
            gameObject.AddComponent<WormholeTransit>();
        if (pieces.Count > 0) Arm(pieces[0]);
        Debug.Log($"WrittenSongPlayer: {Cycles} cycles ending on 合, {songEnd:0.0}s at {Bpm:0} BPM.", this);
    }

    void Update()
    {
        if (!playing || clock == null) return;

        float pitch = clock.music != null ? Mathf.Max(0.05f, clock.music.pitch) : 1f;
        foreach (Voice voice in voices)
            if (voice.source != null) voice.source.pitch = pitch;

        ArmDue();
        float now = SongNow();
        lastTime = now;
        clock.songLength = songEnd;
        clock.SetExternal(now, songEnd);
        UpdatePortal(now);
        ArmDue();
        UpdateTint(SongNow());
    }

    void BuildPlan()
    {
        pieces.Clear();
        AudioClip qi = Find("qi");
        AudioClip cheng = Find("cheng");
        AudioClip zhuan = Find(DefaultZhuan);
        AudioClip he = Find(DefaultHe);
        if (qi == null || cheng == null || zhuan == null || he == null || Find(FirstBranch) == null)
        {
            Debug.LogError("WrittenSongPlayer: qi, cheng, the default 转/合, and zhuan-gjazzminor-cminor are required.", this);
            Ready = false;
            return;
        }
        Piece openingQi = Add("qi", qi, 0f, 0);
        float time = HandoffAfter(openingQi);
        Piece opening = Add("cheng", cheng, time, 0);
        time = HandoffAfter(opening);
        Piece firstZhuan = Add("zhuan", zhuan, time, 0);
        time = HandoffAfter(firstZhuan);
        Piece firstHe = Add("he", he, time, 0);
        AppendCycles(HandoffAfter(firstHe), 1);
        EnsureFinale();
        RecalculateEnd();
        Ready = true;
    }

    void AppendCycles(float time, int fromCycle)
    {
        AudioClip qi = Find("qi");
        AudioClip cheng = Find("cheng");
        AudioClip zhuan = Find(DefaultZhuan);
        if (qi == null || cheng == null || zhuan == null) return;
        for (int cycle = fromCycle; cycle < Cycles; cycle++)
        {
            Piece q = Add("qi", qi, time, cycle);
            time = HandoffAfter(q);
            Piece c = Add("cheng", cheng, time, cycle);
            time = HandoffAfter(c);
            Piece z = Add("zhuan", zhuan, time, cycle);
            time = HandoffAfter(z);
        }
    }

    Piece Add(string role, AudioClip clip, float time, int cycle)
    {
        var piece = new Piece { clip = clip, masterStart = time, role = role, cycle = cycle };
        pieces.Add(piece);
        return piece;
    }

    /// <summary>The timeline's last clip is a 合. Nothing is scheduled after it.</summary>
    void EnsureFinale()
    {
        Piece last = null;
        foreach (Piece piece in pieces)
            if (last == null || piece.masterStart > last.masterStart) last = piece;
        if (last == null || last.role == "he") return;
        AudioClip he = Find(DefaultHe);
        if (he == null) return;
        Add("he", he, HandoffAfter(last), last.cycle);
    }

    void RecalculateEnd()
    {
        songEnd = 0.01f;
        foreach (Piece piece in pieces)
            if (piece.clip != null)
                songEnd = Mathf.Max(songEnd, piece.masterStart + piece.clip.length);
    }

    void UpdatePortal(float now)
    {
        if (open.Count > 0)
        {
            bool windowOver = portalHost == null || portalHost.clip == null
                || now >= portalHost.masterStart + portalHost.clip.length;
            if (windowOver)
            {
                if (portalHost != null) portalHost.resolved = true;
                ClosePortals();
            }
            return;
        }

        if (WormholeTransit.InTunnel) return;
        Piece host = ActiveHost(now);
        if (host == null) return;
        List<AudioClip> pool = PoolFor(host);
        if (pool.Count == 0)
        {
            host.resolved = true;
            if (host.role == "zhuan")
                Debug.Log($"WrittenSongPlayer: {host.clip.name} has no matching 合 portal.", this);
            return;
        }

        bool offerAll = host.role == "zhuan" || host.cycle == 0;
        Shuffle(pool);
        int count = offerAll ? pool.Count : Mathf.Min(pool.Count, Random.Range(1, 4));
        if (pool.Count > count) pool.RemoveRange(count, pool.Count - count);
        SpawnOffers(host, pool);
    }

    Piece ActiveHost(float now)
    {
        Piece host = null;
        foreach (Piece piece in pieces)
        {
            if (piece.resolved || piece.clip == null) continue;
            if (piece.role != "cheng" && piece.role != "zhuan") continue;
            float openAt = piece.masterStart + Overlap;
            float shut = piece.masterStart + piece.clip.length;
            if (now < openAt || now >= shut) continue;
            if (host == null || piece.masterStart > host.masterStart) host = piece;
        }
        return host;
    }

    List<AudioClip> PoolFor(Piece host)
    {
        if (host.role == "cheng") return host.cycle == 0 ? FirstBranchOnly() : LaterZhuans();
        // zhuan-he-* is already 转+合; no further 合 portals.
        if (host.role == "zhuan" && host.clip != null && IsZhuanHeCombo(host.clip.name))
            return new List<AudioClip>();
        if (host.role == "zhuan") return MatchingHes(EndingMode(host.clip.name));
        return new List<AudioClip>();
    }

    List<AudioClip> FirstBranchOnly()
    {
        var list = new List<AudioClip>();
        AudioClip clip = Find(FirstBranch);
        if (clip != null) list.Add(clip);
        return list;
    }

    List<AudioClip> LaterZhuans()
    {
        var list = new List<AudioClip>();
        if (set == null || set.clips == null) return list;
        foreach (AudioClip clip in set.clips)
        {
            if (clip == null || !clip.name.StartsWith("zhuan-") || clip.name == FirstBranch || clip.name == DefaultZhuan) continue;
            list.Add(clip);
        }
        return list;
    }

    List<AudioClip> MatchingHes(string mode)
    {
        var list = new List<AudioClip>();
        if (string.IsNullOrEmpty(mode) || set == null || set.clips == null) return list;
        foreach (AudioClip clip in set.clips)
        {
            if (clip == null || !clip.name.StartsWith("he-") || clip.name == DefaultHe) continue;
            if (string.Equals(StartingMode(clip.name), mode, System.StringComparison.OrdinalIgnoreCase))
                list.Add(clip);
        }
        return list;
    }

    void SpawnOffers(Piece host, List<AudioClip> choices)
    {
        PlayerMovement movement = FindFirstObjectByType<PlayerMovement>();
        List<PlayerMovement.Spot> spots = SpotsFor(choices.Count, movement);
        int n = Mathf.Min(choices.Count, spots.Count);
        if (n <= 0) return;

        string log = "";
        for (int i = 0; i < n; i++)
        {
            Vector3 at = movement != null
                ? PortalWorldPosition(movement, spots[i])
                : new Vector3((i - 1) * 5f, 6f, 0f);
            WormholePortal portal = CreatePortal(at, ColorFor(choices[i]));
            portal.BindStand(spots[i]);
            gate[portal] = choices[i];
            open.Add(portal);
            Piece captured = host;
            portal.Entered += entered => OnEntered(captured, entered);
            if (log.Length > 0) log += ", ";
            log += SpotKey(spots[i]) + " " + choices[i].name;
        }
        portalHost = host;
        HoldPickups = true;
        ClearPickups();
        Debug.Log($"WrittenSongPlayer: {host.role} wormholes — {log}.", this);
    }

    void OnEntered(Piece host, WormholePortal entered)
    {
        if (host == null || host.resolved || entered == null) return;
        if (!gate.TryGetValue(entered, out AudioClip clip) || clip == null) return;
        tintColor = entered.color;
        Splice(host, clip);
    }

    void Splice(Piece host, AudioClip clip)
    {
        if (host == null || host.resolved || clip == null) return;
        host.resolved = true;
        inside = true;
        ClosePortals();

        float handoff = HandoffAfter(host);
        float now = SongNow();
        if (handoff < now) handoff = now;

        CutAfter(host);
        string role = host.role == "cheng" ? "zhuan" : "he";
        Piece next = Add(role, clip, handoff, host.cycle);
        float continueAt = HandoffAfter(next);
        // After a branch 转 (not zhuan-he-*): schedule the default 合. Matching 合 portals
        // still appear on the 转; taking one splices over this fallback. Missing them
        // (first wormhole in, second missed) keeps he-universal-cmario.
        if (role == "zhuan" && !IsZhuanHeCombo(clip.name))
        {
            AudioClip fallback = Find(DefaultHe);
            if (fallback != null)
            {
                Piece he = Add("he", fallback, continueAt, host.cycle);
                continueAt = HandoffAfter(he);
            }
        }
        AppendCycles(continueAt, host.cycle + 1);
        EnsureFinale();
        RecalculateEnd();
        arriveAt = handoff + Overlap;
        tintUntil = handoff + clip.length;
        WormholeTransit.Enter(tintColor, arriveAt, tintUntil);
        if (clock != null) clock.songLength = songEnd;
        if (spawner != null) spawner.SetNotes(BuildChart(), true);
        Debug.Log($"WrittenSongPlayer: {host.clip.name} → {clip.name}. Song now ends at {songEnd:0.0}s.", this);
    }

    /// <summary>Names like zhuan-he-gjazzminor-cmario are 转 and 合 in one clip.</summary>
    static bool IsZhuanHeCombo(string clipName) =>
        !string.IsNullOrEmpty(clipName)
        && clipName.StartsWith("zhuan-he-", System.StringComparison.OrdinalIgnoreCase);

    void CutAfter(Piece host)
    {
        pieces.RemoveAll(piece => piece.masterStart > host.masterStart + 0.01f);
        foreach (Voice voice in voices)
        {
            if (!voice.busy || voice.source == null || voice.masterStart <= host.masterStart + 0.01f) continue;
            voice.source.Stop();
            voice.busy = false;
        }
    }

    List<PlayerMovement.Spot> SpotsFor(int count, PlayerMovement movement)
    {
        var spots = new List<PlayerMovement.Spot>
        {
            PlayerMovement.Spot.Center,
            PlayerMovement.Spot.Left,
            PlayerMovement.Spot.Right,
            PlayerMovement.Spot.Bottom,
        };
        if (movement != null) spots.Remove(movement.Current);
        Shuffle(spots);
        if (spots.Count > count) spots.RemoveRange(count, spots.Count - count);
        return spots;
    }

    WormholePortal CreatePortal(Vector3 at, Color color)
    {
        WormholePortal prefab = set != null ? set.portalPrefab : null;
        WormholePortal portal = prefab != null
            ? Instantiate(prefab, at, Quaternion.identity)
            : new GameObject("WormholePortal").AddComponent<WormholePortal>();
        portal.transform.position = at;
        portal.ApplyColor(color);
        return portal;
    }

    void ClosePortals()
    {
        foreach (WormholePortal portal in open)
            if (portal != null) Destroy(portal.gameObject);
        open.Clear();
        gate.Clear();
        portalHost = null;
        HoldPickups = false;
    }

    /// <summary>True while wormhole stands are up; power-up stars pause so they don't sit beside portals.</summary>
    public static bool HoldPickups { get; private set; }

    static void ClearPickups()
    {
        PowerUpSpawner powers = FindFirstObjectByType<PowerUpSpawner>();
        if (powers != null) powers.ClearLive();
    }

    /// <summary>
    /// WASD stand nudged a little toward the diamond's middle: enough that the vortex isn't
    /// clipped by the screen edge, still close to the real stand so it reads as that key.
    /// </summary>
    static Vector3 PortalWorldPosition(PlayerMovement movement, PlayerMovement.Spot spot)
    {
        Vector3 at = movement.WorldPositionOf(spot);
        Vector3 home = Vector3.Lerp(
            movement.WorldPositionOf(PlayerMovement.Spot.Bottom),
            movement.WorldPositionOf(PlayerMovement.Spot.Center),
            0.2f);
        float pull = spot switch
        {
            PlayerMovement.Spot.Bottom => 0.06f,
            PlayerMovement.Spot.Center => 0.16f,
            _ => 0.22f // A / D
        };
        return Vector3.Lerp(at, home, pull);
    }

    static void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            T tmp = list[i];
            list[i] = list[j];
            list[j] = tmp;
        }
    }

    static string SpotKey(PlayerMovement.Spot spot)
    {
        switch (spot)
        {
            case PlayerMovement.Spot.Center: return "W";
            case PlayerMovement.Spot.Left: return "A";
            case PlayerMovement.Spot.Bottom: return "S";
            case PlayerMovement.Spot.Right: return "D";
            default: return "?";
        }
    }

    void ArmDue()
    {
        float now = SongNow();
        foreach (Piece piece in pieces)
        {
            if (piece.armed) continue;
            if (now >= piece.masterStart - 0.8f) Arm(piece);
        }
    }

    void Arm(Piece piece)
    {
        Voice voice = FreeVoice();
        float now = SongNow();
        float pitch = clock != null && clock.music != null ? Mathf.Max(0.05f, clock.music.pitch) : 1f;
        double dsp = AudioSettings.dspTime + (piece.masterStart - now) / pitch;
        if (dsp < AudioSettings.dspTime + 0.03) dsp = AudioSettings.dspTime + 0.03;

        voice.source.Stop();
        voice.source.clip = piece.clip;
        voice.source.pitch = pitch;
        voice.source.volume = volume;
        voice.source.PlayScheduled(dsp);
        voice.masterStart = piece.masterStart;
        voice.startDsp = dsp;
        voice.busy = true;
        piece.armed = true;
        if (clock != null && clock.music == null) clock.music = voice.source;
    }

    Voice AddVoice()
    {
        var go = new GameObject("WrittenSongVoice" + voices.Count);
        go.transform.SetParent(transform, false);
        var source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.loop = false;
        var voice = new Voice { source = source };
        voices.Add(voice);
        return voice;
    }

    /// <summary>
    /// A voice that is not playing and not waiting to start. Never the one carrying the
    /// current clip — stopping that one freezes the song clock inside the next wormhole.
    /// </summary>
    Voice FreeVoice()
    {
        double dsp = AudioSettings.dspTime;
        foreach (Voice voice in voices)
        {
            bool live = voice.busy && voice.source != null
                && (voice.source.isPlaying || dsp < voice.startDsp + 0.2);
            if (live) continue;
            voice.busy = false;
            return voice;
        }
        return AddVoice();
    }

    bool clockStalled;
    double stallDsp;
    float stallTime;

    float SongNow()
    {
        Voice lead = null;
        double dsp = AudioSettings.dspTime;
        foreach (Voice voice in voices)
        {
            if (!voice.busy || voice.source == null || dsp < voice.startDsp) continue;
            if (!voice.source.isPlaying && dsp > voice.startDsp + 0.05) continue;
            if (lead == null || voice.masterStart > lead.masterStart) lead = voice;
        }
        if (lead != null)
        {
            clockStalled = false;
            return lead.masterStart + lead.source.time;
        }

        foreach (Voice voice in voices)
            if (voice.busy && voice.source != null && dsp < voice.startDsp + 0.05) return lastTime;

        if (!clockStalled)
        {
            clockStalled = true;
            stallDsp = dsp;
            stallTime = lastTime;
        }
        return stallTime + (float)(dsp - stallDsp);
    }

    List<ChartNote> ChartFor(AudioClip clip)
    {
        if (charts.TryGetValue(clip, out List<ChartNote> cached)) return cached;
        List<ChartNote> built = AudioSpectrumChart.Build(clip, out _) ?? new List<ChartNote>();
        charts[clip] = built;
        return built;
    }

    AudioClip Find(string name)
    {
        if (set == null || set.clips == null) return null;
        foreach (AudioClip clip in set.clips)
            if (clip != null && clip.name == name) return clip;
        return null;
    }

    static string EndingMode(string clipName)
    {
        if (clipName == "zhuan-gjazzminor-cminor_1") return "gjazzminor";
        int dash = clipName.LastIndexOf('-');
        if (dash < 0 || dash == clipName.Length - 1) return null;
        string mode = clipName.Substring(dash + 1);
        int underscore = mode.LastIndexOf('_');
        if (underscore > 0)
        {
            string suffix = mode.Substring(underscore + 1);
            bool digits = suffix.Length > 0;
            for (int i = 0; i < suffix.Length; i++)
                if (!char.IsDigit(suffix[i])) digits = false;
            if (digits) mode = mode.Substring(0, underscore);
        }
        if (string.Equals(mode, "gmixolydianb6", System.StringComparison.OrdinalIgnoreCase))
            return "gmixolydian";
        return mode.Length == 0 ? null : mode;
    }

    static Color ColorFor(AudioClip clip)
    {
        switch (clip != null ? clip.name : "")
        {
            case "zhuan-gjazzminor-cminor": return new Color(0.72f, 0.28f, 1f);
            case "zhuan-gjazzminor-cminor_1": return new Color(0.85f, 0.45f, 1f);
            case "zhuan-g-gmixolydianb6": return new Color(0.15f, 0.75f, 1f);
            case "he-gmixolydian-cmixolydian": return new Color(0.25f, 0.4f, 1f);
            case "he-gmixolydian-cmario": return new Color(0.15f, 0.9f, 0.75f);
            case "he-g-gjazzminor-cphygian": return new Color(1f, 0.28f, 0.4f);
            case "he-gjazzminor-cM-cm-bemajor": return new Color(1f, 0.82f, 0.2f);
            case "zhuan-he-gjazzminor-cmario": return new Color(0.35f, 0.9f, 0.35f);
            default: return new Color(0.72f, 0.28f, 1f);
        }
    }

    static string StartingMode(string clipName)
    {
        const string prefix = "he-";
        if (!clipName.StartsWith(prefix)) return null;
        string rest = clipName.Substring(prefix.Length);
        // he-g-gjazzminor-... : the lone "g" is a stem tag, the real start mode follows.
        if (rest.StartsWith("g-", System.StringComparison.OrdinalIgnoreCase))
            rest = rest.Substring(2);
        int dash = rest.IndexOf('-');
        return dash < 0 ? rest : rest.Substring(0, dash);
    }

    void BuildTint()
    {
        tintObject = new GameObject("WormholeTint", typeof(Canvas), typeof(CanvasScaler));
        var canvas = tintObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 86;
        var scaler = tintObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;

        tint = new GameObject("Tint", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        tint.rectTransform.SetParent(tintObject.transform, false);
        tint.rectTransform.anchorMin = Vector2.zero;
        tint.rectTransform.anchorMax = Vector2.one;
        tint.rectTransform.offsetMin = tint.rectTransform.offsetMax = Vector2.zero;
        tint.raycastTarget = false;
        tint.color = new Color(tintColor.r, tintColor.g, tintColor.b, 0f);
        tintObject.SetActive(false);
    }

    void ConfigureLevel()
    {
        PowerUpSpawner powers = FindFirstObjectByType<PowerUpSpawner>();
        if (powers != null) powers.allowSlowMo = false;
        if (spawner != null) spawner.bigEveryN = 0;
        SkyFlight.Speed = 1f;
    }

    void UpdateTint(float now)
    {
        bool tunnel = WormholeTransit.InTunnel;
        bool exiting = WormholeTransit.Exiting;
        // Pastel wash is up while the hole opens, so exit lands on colour instead of a black sky beat.
        bool scene = inside && now < tintUntil && (exiting || (!tunnel && now >= arriveAt));
        float target = scene ? 0.14f : 0f;
        float rate = exiting ? 10f : scene ? 2.5f : 0.8f;
        tintAlpha = Mathf.MoveTowards(tintAlpha, target, Time.unscaledDeltaTime * rate);
        if (exiting && tintAlpha < target) tintAlpha = Mathf.Max(tintAlpha, target * 0.85f);
        float flight = tunnel && !exiting
            ? (WormholeTransit.Boosting ? 12f : 6f)
            : scene ? 0.5f : 1f;
        SkyFlight.Speed = Mathf.MoveTowards(SkyFlight.Speed, flight, Time.unscaledDeltaTime * (tunnel ? 18f : 2.5f));
        if (scene) tintColor = WormholeTransit.Pastel;

        if (tintObject == null) return;
        bool show = tintAlpha > 0.001f;
        if (tintObject.activeSelf != show) tintObject.SetActive(show);
        if (!show) return;
        tint.color = new Color(tintColor.r, tintColor.g, tintColor.b, tintAlpha);
    }

    void OnDestroy()
    {
        WormholeTransit.Allow(false);
        HoldPickups = false;
        SkyFlight.Speed = 1f;
        if (tintObject != null) Destroy(tintObject);
        ClosePortals();
    }
}
