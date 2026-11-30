using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Spawns chart targets from MIDI notes. Lanes are four columns across the top two thirds
/// of the screen: far left, left, right, far right. Targets spawn early so they reach the hit plane on time.
/// </summary>
public class ChartTargetSpawner : MonoBehaviour
{
    public static ChartTargetSpawner Instance { get; private set; }
    public static float SharedLeadTime { get; private set; } = 2f;

    [Header("Chart")]
    public string midiFileName = "Tetris.mid";
    public bool loadOnStart = true;
    [Tooltip("Keep only every Nth chart note (2 = half as many notes).")]
    [Min(1)] public int noteStride = 2;


    [Header("Timing")]
    [Tooltip("How long before the note the planet appears. The ring still waits until one quarter note.")]
    public float planetLeadSeconds = 0f;
    [Tooltip("Extra shift applied on top of RhythmSession chart offset (usually leave 0).")]
    public float chartOffsetSeconds = 0f;
    [Tooltip("Distance from the camera when the planet reaches its hit point.")]
    public float distanceFromCamera = 55f;
    [Tooltip("Distance from the camera when the planet first appears, farther than the hit point.")]

    public float spawnDistanceFromCamera = 60f;
    [Tooltip("Multiplier applied to the spawn distance.")]
    public float spawnDistanceMultiplier = 1f;
    [Tooltip("How close a planet must get to the ship to deal damage.")]
    public float shipHitRadius = 3f;
    [Tooltip("Share of asteroids that fly to a random W/A/S/D spot instead of the ship. The rest still aim at the ship, so dodging alone is not enough.")]
    [Range(0f, 1f)] public float spotAimChance = 0.5f;

    [Header("Screen columns")]
    [Tooltip("Inset so targets stay inside their column and off the screen edge.")]
    public float quadrantMargin = 0.08f;
    /// <summary>No asteroid aims in the bottom third of the screen.</summary>
    public const float PlayfieldMinY = 1f / 3f;
    [Tooltip("Highest point on screen (0-1) an asteroid aims for, e.g. to keep them under a banner. 1 = no limit.")]
    [Range(0.5f, 1f)] public float maxViewportY = 1f;
    [Tooltip("Minimum viewport distance between two live targets.")]
    public float minViewportSeparation = 0.14f;
    [Tooltip("No asteroid aims inside this viewport radius around the ship. 0 = off.")]
    [Min(0f)] public float shipKeepOutRadius = 0.12f;
    [Tooltip("Hard-ban aim points under the ship (same X band, lower on screen) so rocks can't hide below it.")]
    public bool banBelowShip = true;
    [Tooltip("How wide the below-ship ban is, as a fraction of screen width (each side of the ship).")]
    [Range(0.05f, 0.5f)] public float belowShipHalfWidth = 0.28f;
    [Tooltip("Extra viewport lift above the ship before an aim point is allowed.")]
    [Min(0f)] public float belowShipPadding = 0.04f;
    [Tooltip("Most asteroids allowed on screen at once. Notes beyond this are skipped. 0 = no limit.")]
    [Min(0)] public int maxLiveAsteroids = 4;

    [Header("Shape bursts")]
    [Tooltip("When this many (or more) chart notes share nearly the same time, place them on a shape instead of random quadrants. Uses that count only — no extras.")]
    public bool shapeBursts = true;
    [Tooltip("Minimum notes in one time cluster to trigger a shape.")]
    [Min(3)] public int shapeMinCount = 3;
    [Tooltip("Notes within this many seconds of the first note count as the same burst.")]
    [Min(0f)] public float shapeClusterWindow = 0.08f;
    [Tooltip("Shape asteroids ignore the on-screen cap so the figure always completes.")]
    public bool shapeIgnoreCap = true;
    [Tooltip("Gap from screen edges for circle / X (viewport 0-0.5).")]
    [Range(0.02f, 0.3f)] public float shapeEdgeMargin = 0.12f;
    [Tooltip("Figure-8 vertical reach above/below center.")]
    [Range(0.02f, 0.5f)] public float shapeFigure8Height = 0.18f;
    public enum BurstShape { Circle, X, Figure8 }
    [Tooltip("Preferred shape. With Mix Shapes on, cycles Circle → X → Figure8.")]
    public BurstShape preferredShape = BurstShape.Circle;
    [Tooltip("Cycle shapes instead of always using Preferred Shape.")]
    public bool mixShapes = true;
    int shapeCycle;

    [Tooltip("Stem-driven spawn path. Empty = found or added on Awake. Only runs when the level has stems.")]
    public AsteroidChoreography choreography;

    [Header("Prefab")]
    [Tooltip("Optional. Empty = spawn a simple cube placeholder.")]
    public ChartTarget targetPrefab;
    public float targetScale = 4.4f;
    [Tooltip("Colour of normal asteroids (turbo asteroids use turboColor).")]
    public Color asteroidColor = new Color(0.62f, 0.66f, 0.74f);
    public Color leftColor = new Color(0.3f, 0.85f, 1f);
    public Color rightColor = new Color(1f, 0.75f, 0.25f);

    [Header("Turbo asteroid")]
    [Tooltip("Every Nth spawned target is a turbo asteroid. 0 = off. Ignored when turboFromNotePairs is on.")]
    [Min(0)] public int turboEveryN = 8;
    [Tooltip("Orange turbos only where two chart notes are back-to-back; the second note is dropped.")]
    public bool turboFromNotePairs = false;
    [Tooltip("Max gap (seconds) between two notes to count as a turbo pair. 0 = one beat at current BPM.")]
    [Min(0f)] public float turboPairWindow = 0f;
    [Tooltip("Shots needed to destroy a turbo asteroid.")]
    [Min(2)] public int turboHits = 2;
    [Tooltip("Life gained when a turbo asteroid is destroyed.")]
    [Min(1)] public int turboHeal = 2;
    [Tooltip("Spawn size of a turbo (two-hit) asteroid compared with a normal one. Bigger so it reads as tougher.")]
    public float turboScale = 2.1f;
    [Tooltip("Size after the first hit, as a fraction of its spawn size (0.5 = half). The last hit destroys it.")]
    [Range(0.1f, 1f)] public float turboShrinkTo = 0.35f;
    [Tooltip("Extra sideways stretch for turbo asteroids so they look oval (1 = round).")]
    [Range(1f, 2f)] public float turboWiden = 1.3f;
    [Tooltip("The first hit on a turbo asteroid counts on the beat nearest this many seconds after it appears, so you can hit it early. 0 = both on arrival.")]
    [Range(0f, 3f)] public float turboFirstHitDelay = 1f;
    [Tooltip("Perfect and Good windows for turbo asteroids, as a multiple of the normal windows.")]
    [Range(1f, 2f)] public float turboWindowScale = 1.4f;
    [Tooltip("Turbo asteroids take this many times longer to arrive than normal ones (scripted levels), or move this much slower (random levels).")]
    [Range(1f, 2f)] public float turboSlow = 1.3f;
    public Color turboColor = new Color(1f, 0.45f, 0.1f);
    int spawnCount;

    [Header("Big asteroid")]
    [Tooltip("Every Nth spawned target is a big, indestructible asteroid. 0 = off.")]
    [Min(0)] public int bigEveryN = 16;
    [Tooltip("Seconds a blinking red ! shows where a big asteroid will appear before it does. 0 = no warning.")]
    [Min(0f)] public float bigWarningSeconds = 3.5f;

    BigAsteroidWarning warning;
    public float bigScale = 3f;
    [Tooltip("How close the asteroid must pass to hit the ship.")]
    public float bigHitRadius = 7f;
    public Color bigColor = new Color(1f, 0.15f, 0.15f);
    [Tooltip("Scripted levels: lowest point on screen (0 = bottom, 1 = top) a big asteroid starts from. It still flies at the ship, " +
             "so with the ship on A, S or D it comes down from above instead of from right behind the ship at the bottom edge.")]
    [Range(0f, 1f)] public float bigMinSpawnY = 0.5f;
    [Tooltip("Scripted levels: how far in from the left and right edges (share of the screen width) a big asteroid starts, " +
             "so one heading for A or D stays on screen as it grows.")]
    [Range(0f, 0.5f)] public float bigSpawnSideInset = 0.2f;

    readonly List<ChartNote> notes = new List<ChartNote>();
    readonly List<Vector2> liveViewports = new List<Vector2>();
    int nextIndex;

    public IReadOnlyList<ChartNote> Notes => notes;

    /// <summary>Raised for every target right after it spawns (and after it is made turbo).</summary>
    public event System.Action<ChartTarget> Spawned;

    public void SetNotes(List<ChartNote> chartNotes, bool keepBandsTogether = false)
    {
        notes.Clear();
        if (chartNotes != null)
        {
            for (int i = 0; i < chartNotes.Count; i++)
            {
                ChartNote n = chartNotes[i];
                n.time += chartOffsetSeconds;
                notes.Add(n);
            }
        }
        notes.Sort((a, b) => a.time.CompareTo(b.time));
        int stride = Mathf.Max(1, noteStride);
        if (stride > 1)
        {
            var thinned = new List<ChartNote>();
            for (int i = 0; i < notes.Count; i += stride)
                thinned.Add(notes[i]);
            notes.Clear();
            notes.AddRange(thinned);
        }
        if (keepBandsTogether) KeepBandsInReach();
        if (turboFromNotePairs) ApplyTurboPairs();
        nextIndex = 0;
        shapeCycle = 0;
        spawnCount = 0;
    }

    /// <summary>
    /// Wherever two notes fall within <see cref="turboPairWindow"/>, the first becomes orange turbo
    /// and the second is removed so it is not also spawned as a normal rock.
    /// </summary>
    void ApplyTurboPairs()
    {
        if (notes.Count < 2) return;
        float window = turboPairWindow;
        if (window <= 0f)
        {
            BeatClock clock = BeatClock.Instance;
            window = clock != null ? clock.SecondsPerBeat : 0.75f;
        }

        var kept = new List<ChartNote>(notes.Count);
        for (int i = 0; i < notes.Count; )
        {
            ChartNote note = notes[i];
            if (i + 1 < notes.Count && notes[i + 1].time - note.time <= window + 0.001f)
            {
                note.turbo = true;
                kept.Add(note);
                i += 2; // drop the following normal note
                continue;
            }
            kept.Add(note);
            i++;
        }
        notes.Clear();
        notes.AddRange(kept);
    }

    /// <summary>
    /// Audio charts ignore the frequency-to-column map. Each band keeps a home column, and a note
    /// can only land on the previous note's column or a neighbor. Dense clusters are left alone
    /// so the shape burst can place them.
    /// </summary>
    void KeepBandsInReach()
    {
        var home = new Dictionary<int, int>();
        int previous = 1;
        int i = 0;
        while (i < notes.Count)
        {
            if (shapeBursts)
            {
                int end = i + 1;
                while (end < notes.Count && notes[end].time - notes[i].time <= shapeClusterWindow)
                    end++;
                if (end - i >= shapeMinCount)
                {
                    i = end;
                    continue;
                }
            }

            ChartNote note = notes[i];
            int column = ColumnForBand(note.pitch, previous, home);
            note.lane = LaneOf(column);
            notes[i] = note;
            previous = column;
            i++;
        }
    }

    static int ColumnForBand(int pitch, int previous, Dictionary<int, int> home)
    {
        if (!home.TryGetValue(pitch, out int preferred))
        {
            preferred = ClaimHome(previous, home);
            home[pitch] = preferred;
        }

        int column = Mathf.Clamp(preferred, previous - 1, previous + 1);
        return Mathf.Clamp(column, 0, 3);
    }

    // The first band keeps the column we are already on. Later bands take a free column,
    // choosing the side that still has more open cells so the right half is not left empty.
    static int ClaimHome(int previous, Dictionary<int, int> home)
    {
        if (!ColumnTaken(home, previous)) return previous;

        int leftFree = 0;
        int rightFree = 0;
        for (int c = 0; c < previous; c++)
            if (!ColumnTaken(home, c)) leftFree++;
        for (int c = previous + 1; c < 4; c++)
            if (!ColumnTaken(home, c)) rightFree++;

        bool goRight = rightFree > leftFree || (rightFree == leftFree && rightFree > 0 && home.Count % 2 == 0);
        if (goRight && previous < 3 && !ColumnTaken(home, previous + 1)) return previous + 1;
        if (!goRight && previous > 0 && !ColumnTaken(home, previous - 1)) return previous - 1;
        if (previous < 3 && !ColumnTaken(home, previous + 1)) return previous + 1;
        if (previous > 0 && !ColumnTaken(home, previous - 1)) return previous - 1;

        int best = previous;
        int bestDist = 99;
        for (int c = 0; c < 4; c++)
        {
            if (ColumnTaken(home, c)) continue;
            int dist = Mathf.Abs(c - previous);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = c;
            }
        }
        return best;
    }

    static bool ColumnTaken(Dictionary<int, int> home, int column)
    {
        foreach (int claimed in home.Values)
            if (claimed == column) return true;
        return false;
    }

    /// <summary>Seconds into the current note window for HUD (0 = just after note, 1 = next note).</summary>
    public bool TryGetNotePulse(float songTime, out float pulse01, out float secondsToNext)
    {
        pulse01 = 0f;
        secondsToNext = 0f;
        if (notes.Count == 0) return false;

        int next = 0;
        while (next < notes.Count && notes[next].time <= songTime)
            next++;

        float prevTime = next > 0 ? notes[next - 1].time : notes[0].time - 0.6f;
        float nextTime = next < notes.Count ? notes[next].time : notes[notes.Count - 1].time + 0.6f;
        float span = Mathf.Max(0.05f, nextTime - prevTime);
        secondsToNext = nextTime - songTime;
        pulse01 = Mathf.Clamp01((songTime - prevTime) / span);
        return true;
    }

    void Awake()
    {
        Instance = this;
        if (choreography == null) choreography = GetComponent<AsteroidChoreography>();
        if (choreography == null) choreography = gameObject.AddComponent<AsteroidChoreography>();
        warning = GetComponent<BigAsteroidWarning>();
        if (warning == null) warning = gameObject.AddComponent<BigAsteroidWarning>();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        if (loadOnStart && notes.Count == 0)
        {
            if (MidiChartReader.TryLoadStreamingChart(midiFileName, out var loaded, out float bpm))
            {
                SetNotes(loaded);
                if (BeatClock.Instance != null) BeatClock.Instance.bpm = bpm;
            }
        }
    }

    void Update()
    {
        BeatClock clock = BeatClock.Instance;
        if (clock == null || notes.Count == 0) return;

        // With a song, wait for it to play; without one (e.g. the tutorial) follow the scene clock.
        if (clock.HasMusic && !clock.IsMusicPlaying) return;

        float songTime = clock.SongTime;
        float planetLead = LeadTime;
        SharedLeadTime = planetLead;

        // Stems are spawning the asteroids (AsteroidChoreography), so the chart is not used.
        if (StemsDriving) return;
        if (WormholeTransit.InTunnel) return;

        // Spawn when fly-in should begin. Missed hit times are dropped. Late starts
        // (e.g. wormhole tunnel blocked spawning) still spawn if the hit is ahead,
        // using whatever lead time remains — otherwise the first post-tunnel notes vanish.
        const float spawnSlack = 0.08f;
        float quarter = clock.SecondsPerBeat;
        while (nextIndex < notes.Count && notes[nextIndex].time - planetLead <= songTime)
        {
            ChartNote note = notes[nextIndex];
            if (songTime > note.time)
            {
                nextIndex++;
                continue;
            }

            float spawnAt = note.time - planetLead;
            float lead = planetLead;
            if (songTime - spawnAt > spawnSlack)
                lead = Mathf.Max(0.05f, note.time - songTime);

            // Peek ahead: notes that hit at nearly the same time form one burst.
            float clusterTime = note.time;
            int end = nextIndex + 1;
            while (end < notes.Count && notes[end].time - clusterTime <= shapeClusterWindow)
                end++;
            int count = end - nextIndex;

            if (shapeBursts && count >= shapeMinCount)
            {
                BurstShape shape = NextBurstShape();
                for (int i = 0; i < count; i++)
                {
                    ChartNote n = notes[nextIndex + i];
                    float nLead = songTime > n.time - planetLead + spawnSlack
                        ? Mathf.Max(0.05f, n.time - songTime)
                        : planetLead;
                    Spawn(n, quarter, nLead, ShapePoint(shape, i, count), shapeIgnoreCap);
                }
                nextIndex = end;
            }
            else
            {
                Spawn(note, quarter, lead);
                nextIndex++;
            }
        }
    }

    /// <summary>Seconds from spawn to the hit point: at least one quarter note.</summary>
    public float LeadTime
    {
        get
        {
            BeatClock clock = BeatClock.Instance;
            float quarter = clock != null ? clock.SecondsPerBeat : 0.5f;
            return Mathf.Max(planetLeadSeconds, quarter);
        }
    }

    bool StemsDriving => choreography != null && choreography.enabled && choreography.HasLoadedStems;

    /// <summary>
    /// Spawns an asteroid that reaches the ship at noteTime, aimed at a point inside
    /// area (viewport 0-1). Used by AsteroidChoreography.
    /// </summary>
    public bool SpawnInArea(float noteTime, Rect area, bool centered = false, bool ignoreCap = false)
    {
        if (!ignoreCap && maxLiveAsteroids > 0 && liveViewports.Count >= maxLiveAsteroids) return false;
        BeatClock clock = BeatClock.Instance;
        float quarter = clock != null ? clock.SecondsPerBeat : 0.5f;
        var note = new ChartNote(noteTime, 0, NoteLane.Left);
        Vector2 viewport = centered
            ? new Vector2(area.center.x, Mathf.Min(area.center.y, maxViewportY))
            : PickInArea(area.xMin, area.xMax, area.yMin, area.yMax);
        SpawnAt(note, quarter, LeadTime, viewport);
        return true;
    }

    void Spawn(ChartNote note, float quarter, float lead) => Spawn(note, quarter, lead, PickViewport(note.lane), false);

    void Spawn(ChartNote note, float quarter, float lead, Vector2 viewport, bool ignoreCap = false)
    {
        if (!ignoreCap && maxLiveAsteroids > 0 && liveViewports.Count >= maxLiveAsteroids) return;
        SpawnAt(note, quarter, lead, viewport);
    }

    BurstShape NextBurstShape()
    {
        if (!mixShapes) return preferredShape;
        BurstShape shape = (BurstShape)(shapeCycle % 3);
        shapeCycle++;
        return shape;
    }

    /// <summary>
    /// Viewport point <paramref name="index"/> of <paramref name="count"/> along a shape.
    /// Count is the burst size — no padding to a fixed step count.
    /// </summary>
    Vector2 ShapePoint(BurstShape shape, int index, int count)
    {
        count = Mathf.Max(1, count);
        index = ((index % count) + count) % count;
        float margin = Mathf.Clamp(shapeEdgeMargin, 0.02f, 0.3f);
        Vector2 point;
        switch (shape)
        {
            case BurstShape.X:
                point = XPoint(index, count, margin);
                break;
            case BurstShape.Figure8:
                point = Figure8Point(index, count, margin);
                break;
            default:
                point = CirclePoint(index, count, margin);
                break;
        }
        point.y = Mathf.Min(point.y, maxViewportY);
        return point;
    }

    static Vector2 CirclePoint(int index, int count, float margin)
    {
        float angle = (270f + index * 360f / count) * Mathf.Deg2Rad;
        float r = 0.5f - margin;
        return new Vector2(0.5f + Mathf.Cos(angle) * r, 0.5f + Mathf.Sin(angle) * r);
    }

    static Vector2 XPoint(int index, int count, float margin)
    {
        // Split the burst across the two diagonals (no extra points).
        int firstLine = (count + 1) / 2;
        bool line0 = index < firstLine;
        int lineCount = line0 ? firstLine : count - firstLine;
        int lineIndex = line0 ? index : index - firstLine;
        float t = lineCount <= 1 ? 0.5f : lineIndex / (float)(lineCount - 1);
        float lo = margin, hi = 1f - margin;
        Vector2 start = line0 ? new Vector2(lo, hi) : new Vector2(hi, hi);
        Vector2 end = line0 ? new Vector2(hi, lo) : new Vector2(lo, lo);
        return Vector2.Lerp(start, end, t);
    }

    Vector2 Figure8Point(int index, int count, float margin)
    {
        float t = index / (float)count * 2f * Mathf.PI;
        float halfWidth = 0.5f - margin;
        float y = Mathf.Clamp(shapeFigure8Height, 0.02f, 0.5f);
        return new Vector2(0.5f + Mathf.Sin(t) * halfWidth, 0.5f + Mathf.Sin(2f * t) * y);
    }

    void SpawnAt(ChartNote note, float quarter, float lead, Vector2 viewport)
    {
        viewport = AwayFromShip(viewport);
        viewport.y = Mathf.Clamp(viewport.y, PlayfieldMinY, Mathf.Max(maxViewportY, PlayfieldMinY));

        Camera cam = DisplayCamera.Find();
        if (cam == null) cam = Camera.main;
        float spawnDistance = Mathf.Max(spawnDistanceFromCamera * Mathf.Max(1f, spawnDistanceMultiplier), distanceFromCamera + 1f);
        if (cam != null && cam.farClipPlane < spawnDistance + 50f)
            cam.farClipPlane = spawnDistance + 50f;
        Vector3 hit = cam != null
            ? cam.ViewportToWorldPoint(new Vector3(viewport.x, viewport.y, distanceFromCamera))
            : new Vector3(FallbackX(note.lane), 8f, 0f);
        Vector3 spawn = cam != null
            ? cam.ViewportToWorldPoint(new Vector3(viewport.x, viewport.y, spawnDistance))
            : hit + Vector3.forward * 80f;
        liveViewports.Add(viewport);

        bool aimAtSpot = false;
        if (spotAimChance > 0f && Random.value < spotAimChance && TryRandomSpot(out Vector3 spot)
            && TryAimOnHitPlane(cam, spawn, hit, spot, out Vector3 aimed))
        {
            hit = aimed;
            aimAtSpot = true;
        }

        ChartTarget target = CreateTarget(note, spawn);
        target.Arm(note, spawn, hit, aimAtSpot);
        target.shipHitRadius = shipHitRadius;
        target.SetLifetime(quarter, lead, viewport);

        spawnCount++;
        if (bigEveryN > 0 && spawnCount % bigEveryN == 0)
            target.MakeBig(bigScale, bigHitRadius, bigColor);
        else if (note.turbo || (!turboFromNotePairs && turboEveryN > 0 && spawnCount % turboEveryN == 0))
        {
            target.MakeTurbo(turboHits, turboHeal, turboScale, turboColor, turboShrinkTo, turboWiden, turboFirstHitDelay, turboWindowScale);
            target.SlowApproach(turboSlow);
        }

        if (WormholeTransit.CalmFlight)
        {
            target.SlowApproach(1f / 0.5f);
            Color calm = WormholeTransit.Pastel;
            foreach (Renderer renderer in target.GetComponentsInChildren<Renderer>())
            {
                Material mat = renderer.material;
                Color from = mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : mat.color;
                Color next = Color.Lerp(from, calm, 0.72f);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", next);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", next);
            }
        }

        Spawned?.Invoke(target);
    }

    /// <summary>One of the four places the ship can stand. The asteroid flies toward that point and hits anyone standing there.</summary>
    static bool TryRandomSpot(out Vector3 world)
    {
        world = default;
        PlayerMovement movement = PlayerHealth.Instance != null
            ? PlayerHealth.Instance.GetComponent<PlayerMovement>()
            : null;
        if (movement == null) return false;
        var spot = (PlayerMovement.Spot)Random.Range(0, 4);
        world = movement.WorldPositionOf(spot);
        return true;
    }

    /// <summary>
    /// Point on the usual hit plane, on the line from <paramref name="aim"/> through <paramref name="spawn"/>.
    /// Keeps the lock-on the normal size; the flight still continues on toward the spot.
    /// </summary>
    static bool TryAimOnHitPlane(Camera cam, Vector3 spawn, Vector3 hit, Vector3 aim, out Vector3 aimed)
    {
        aimed = hit;
        if (cam == null) return false;
        Vector3 fwd = cam.transform.forward;
        float spawnDepth = Vector3.Dot(spawn - aim, fwd);
        float hitDepth = Vector3.Dot(hit - aim, fwd);
        if (spawnDepth <= 0.01f || hitDepth <= 0f) return false;
        aimed = Vector3.Lerp(aim, spawn, hitDepth / spawnDepth);
        return true;
    }

    public enum ScriptedKind { Normal, Turbo, Big }

    /// <summary>Spawns one hand-charted target that flies exactly from spawn to hit.</summary>
    /// <param name="cueSeconds">How long its timing cue shows.</param>
    public ChartTarget SpawnScripted(ChartNote note, Vector3 spawn, Vector3 hit, float lead, float cueSeconds, ScriptedKind kind)
    {
        ChartTarget target = CreateTarget(note, spawn);
        target.Arm(note, spawn, hit, true);
        target.shipHitRadius = shipHitRadius;
        target.SetLifetime(cueSeconds, lead, Vector2.zero);
        if (kind == ScriptedKind.Big) target.MakeBig(bigScale, bigHitRadius, bigColor);
        else if (kind == ScriptedKind.Turbo) target.MakeTurbo(turboHits, turboHeal, turboScale, turboColor, turboShrinkTo, turboWiden, turboFirstHitDelay, turboWindowScale);
        Spawned?.Invoke(target);
        return target;
    }

    /// <summary>The farthest a target starts from the camera; widens the far clip plane to see it.</summary>
    public float PrepareSpawnDistance(Camera cam)
    {
        float distance = Mathf.Max(spawnDistanceFromCamera * Mathf.Max(1f, spawnDistanceMultiplier), distanceFromCamera + 1f);
        if (cam != null && cam.farClipPlane < distance + 50f) cam.farClipPlane = distance + 50f;
        return distance;
    }

    ChartTarget CreateTarget(ChartNote note, Vector3 spawn)
    {
        ChartTarget target;
        if (targetPrefab != null)
        {
            target = Instantiate(targetPrefab, spawn, Quaternion.identity);
        }
        else
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = $"ChartTarget_{note.lane}_{note.time:0.00}";
            go.transform.localScale = Vector3.one * targetScale;
            var col = go.GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            target = go.AddComponent<ChartTarget>();
            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                Material material = NewAsteroidMaterial();
                if (material != null) renderer.material = material;
            }
        }

        return target;
    }

    // A primitive made from code gets the built-in default material, whose shader the URP web build
    // can't draw (magenta). Copy the ship's material instead: it's in the build and renders correctly.
    public Material NewAsteroidMaterial()
    {
        Material template = null;
        if (PlayerHealth.Instance != null)
        {
            Renderer ship = PlayerHealth.Instance.GetComponentInChildren<Renderer>();
            if (ship != null) template = ship.sharedMaterial;
        }

        Material material;
        if (template != null) material = new Material(template);
        else
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (shader == null) return null;
            material = new Material(shader);
        }

        material.name = "Asteroid";
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", asteroidColor);
        if (material.HasProperty("_Color")) material.SetColor("_Color", asteroidColor);
        return material;
    }

    Vector2 PickViewport(NoteLane lane)
    {
        int column = ColumnOf(lane);
        float width = 0.25f;
        float xMin = column * width;
        float xMax = xMin + width;
        float inset = Mathf.Min(quadrantMargin, width * 0.22f);
        return PickInArea(xMin + inset, xMax - inset, PlayfieldMinY, 1f);
    }

    static int ColumnOf(NoteLane lane) => lane switch
    {
        NoteLane.FarLeft => 0,
        NoteLane.Left => 1,
        NoteLane.Right => 2,
        _ => 3
    };

    static NoteLane LaneOf(int column) => column switch
    {
        0 => NoteLane.FarLeft,
        1 => NoteLane.Left,
        2 => NoteLane.Right,
        _ => NoteLane.FarRight
    };

    static float FallbackX(NoteLane lane) => lane switch
    {
        NoteLane.FarLeft => -18f,
        NoteLane.Left => -8f,
        NoteLane.Right => 8f,
        _ => 18f
    };

    Vector2 PickInArea(float xMin, float xMax, float yMin, float yMax)
    {
        yMax = Mathf.Min(yMax, maxViewportY);
        yMin = Mathf.Min(yMin, yMax);

        Vector2 best = new Vector2((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f);
        float bestDist = -1f;
        for (int attempt = 0; attempt < 10; attempt++)
        {
            Vector2 candidate = new Vector2(Random.Range(xMin, xMax), Random.Range(yMin, yMax));
            if (BlockedByShip(candidate)) continue;
            float nearest = float.MaxValue;
            for (int i = 0; i < liveViewports.Count; i++)
                nearest = Mathf.Min(nearest, Vector2.Distance(candidate, liveViewports[i]));
            if (nearest >= minViewportSeparation) return candidate;
            if (nearest > bestDist)
            {
                bestDist = nearest;
                best = candidate;
            }
        }
        return AwayFromShip(best);
    }

    bool BlockedByShip(Vector2 viewport)
    {
        if (!TryGetShipViewport(out Vector2 ship)) return false;
        if (banBelowShip && IsBelowShip(viewport, ship)) return true;
        return shipKeepOutRadius > 0f && Vector2.Distance(viewport, ship) < shipKeepOutRadius;
    }

    bool IsBelowShip(Vector2 viewport, Vector2 ship)
    {
        if (viewport.y >= ship.y + belowShipPadding) return false;
        return Mathf.Abs(viewport.x - ship.x) <= belowShipHalfWidth;
    }

    /// <summary>
    /// Lifts points out from under the ship, then pushes them off the keep-out ring.
    /// Never leaves an aim point in the below-ship ban.
    /// </summary>
    Vector2 AwayFromShip(Vector2 viewport)
    {
        if (!TryGetShipViewport(out Vector2 ship)) return viewport;

        if (banBelowShip && IsBelowShip(viewport, ship))
        {
            viewport.y = Mathf.Min(maxViewportY, ship.y + Mathf.Max(belowShipPadding, shipKeepOutRadius));
            // If still inside the X band and keep-out, nudge sideways too.
            if (shipKeepOutRadius > 0f && Vector2.Distance(viewport, ship) < shipKeepOutRadius)
            {
                float side = viewport.x >= ship.x ? 1f : -1f;
                viewport.x = Mathf.Clamp01(ship.x + side * shipKeepOutRadius);
            }
        }

        if (shipKeepOutRadius > 0f)
        {
            Vector2 delta = viewport - ship;
            float dist = delta.magnitude;
            if (dist < shipKeepOutRadius)
            {
                if (dist < 0.0001f) delta = Vector2.up;
                else delta /= dist;
                // Prefer not to push further under the ship.
                if (banBelowShip && delta.y < 0f) delta.y = Mathf.Abs(delta.y);
                if (delta.sqrMagnitude < 0.0001f) delta = Vector2.up;
                else delta.Normalize();
                viewport = ship + delta * shipKeepOutRadius;
            }
        }

        viewport.x = Mathf.Clamp01(viewport.x);
        viewport.y = Mathf.Clamp(viewport.y, PlayfieldMinY, Mathf.Max(maxViewportY, PlayfieldMinY));
        if (banBelowShip && IsBelowShip(viewport, ship))
            viewport.y = Mathf.Min(maxViewportY, ship.y + Mathf.Max(belowShipPadding, 0.02f));
        return viewport;
    }

    static bool TryGetShipViewport(out Vector2 viewport)
    {
        viewport = default;
        Camera cam = DisplayCamera.Find();
        if (cam == null) cam = Camera.main;
        if (cam == null) return false;

        Transform ship = null;
        if (PlayerHealth.Instance != null) ship = PlayerHealth.Instance.transform;
        else
        {
            PlayerMovement move = FindFirstObjectByType<PlayerMovement>();
            if (move != null) ship = move.transform;
        }
        if (ship == null) return false;

        Vector3 point = cam.WorldToViewportPoint(ship.position);
        if (point.z <= 0f) return false;
        viewport = new Vector2(point.x, point.y);
        return true;
    }

    public void ReleaseViewport(Vector2 viewport)
    {
        for (int i = 0; i < liveViewports.Count; i++)
        {
            if ((liveViewports[i] - viewport).sqrMagnitude < 0.0001f)
            {
                liveViewports.RemoveAt(i);
                return;
            }
        }
    }

    public int ShowBigWarning(Vector2 viewport) => warning != null ? warning.Show(viewport) : -1;
    public void MoveBigWarning(int id, Vector2 viewport) { if (warning != null) warning.Move(id, viewport); }
    public void HideBigWarning(int id) { if (warning != null && id >= 0) warning.Hide(id); }
    public void ClearBigWarnings() { if (warning != null) warning.Clear(); }
}
