using System.Collections;
using UnityEngine;

/// <summary>
/// Spawns asteroids from a level's isolated stems (drums / other / vocals / bass).
/// Energy is read from each stem <see cref="AudioClip"/> at song time + lead (PCM samples),
/// so detection still works while <see cref="CornerMute"/> silences the listener. When a stem's
/// energy jumps above its recent average, an asteroid is spawned in that stem's screen section,
/// timed to reach the ship when the song gets to that moment. The screen is a 3 x 2 grid.
/// Levels without stems use the normal chart.
/// </summary>
public class AsteroidChoreography : MonoBehaviour
{
    [Header("Sections (3 columns x 2 rows, row 0 = bottom)")]
    public Vector2Int drumsCell = new Vector2Int(1, 1);   // top center
    public Vector2Int otherCell = new Vector2Int(0, 1);   // top left
    public Vector2Int vocalsCell = new Vector2Int(2, 1);  // top right
    public Vector2Int bassCell = new Vector2Int(1, 0);    // bottom center
    [Range(0f, 0.15f)] public float sectionMargin = 0.04f;
    [Tooltip("On: asteroids aim at the exact center of their section. Off: a random point inside it.")]
    public bool spawnAtCenter = true;

    [Header("Detection")]
    [Tooltip("PCM samples per energy read (per channel). Higher = smoother, heavier. Changing it needs a re-bake (Bullet Beats > Bake Stem Tracks).")]
    [Min(64)] public int spectrumSize = DefaultSpectrumSize;
    public const int DefaultSpectrumSize = 512;
    [Tooltip("A stem triggers when its energy is this many times its running average.")]
    public float peakRatio = 1.6f;
    [Tooltip("Ignore energy below this (relative to the stem's loudest recent read).")]
    [Range(0f, 1f)] public float minRelativeEnergy = 0.25f;
    [Tooltip("How quickly the running average follows the energy (per second).")]
    public float averageSpeed = 4f;
    [Tooltip("Shortest time between two asteroids from the same stem.")]
    public float minGapSeconds = 0.6f;
    [Tooltip("Unused: analysis reads clip samples, so mute no longer needs silent stem playback.")]
    [Range(0.0001f, 1f)] public float analysisVolume = 0.001f;
    [Tooltip("Unused: stems are no longer played as AudioSources.")]
    public float resyncSeconds = 0.05f;

    [Header("Busy stem")]
    [Tooltip("Seconds of history used to measure how busy each stem is.")]
    public float activityWindow = 2f;
    [Tooltip("Hits within the window for a stem to count as busy.")]
    [Min(1)] public int busyHits = 4;
    [Tooltip("Asteroids spawned per hit while a stem is busy.")]
    [Min(1)] public int burstCount = 2;
    [Tooltip("Seconds between the asteroids of one burst.")]
    public float burstSpacing = 0.12f;

    [Header("Priority")]
    [Tooltip("When drums and other are both active, drums spawn instead of other.")]
    public bool drumsOverOther = true;

    [Header("Other circle")]
    [Tooltip("While other is busy, its asteroids go one after another around a counterclockwise circle.")]
    [UnityEngine.Serialization.FormerlySerializedAs("bassCircle")]
    public bool otherCircle = true;

    public enum OtherPattern { X, Circle, Figure8 }
    [Tooltip("Shape traced while other is busy. X: two diagonals corner to corner. Circle: around the screen.")]
    public OtherPattern otherPattern = OtherPattern.X;
    [Tooltip("Mix both shapes instead of only otherPattern: circlesPerX circles, then one X.")]
    public bool mixShapes = true;
    [Min(0)] public int circlesPerX = 3;
    OtherPattern activeShape = OtherPattern.Circle;
    int circlesSinceX;
    [Tooltip("Busy vocals trace a sideways figure 8 through the screen center.")]
    public bool vocalsFigure8 = true;
    [Min(4)] public int figure8Steps = 16;
    [Tooltip("Horizontal inset from the left/right edges (viewport).")]
    [Range(0f, 0.4f)] public float figure8EdgeMargin = 0.06f;
    [Tooltip("Vertical reach above/below center (viewport). Small keeps it near the middle.")]
    [Range(0.02f, 0.5f)] public float figure8Height = 0.18f;
    [Tooltip("X: asteroids along each diagonal (corner to corner, inclusive).")]
    [Min(2)] public int xStepsPerLine = 5;
    [Tooltip("X: gap kept between the corners and the screen edges (viewport 0-0.5).")]
    [Range(0.02f, 0.3f)] public float xEdgeMargin = 0.12f;
    [Tooltip("X: the first X starts from the top left. Each X after that switches side.")]
    public bool xStartLeft = true;
    [Tooltip("On: the circle goes around the whole screen (center and radius below are ignored). Off: uses Circle Center and Circle Radius.")]
    public bool circleFullScreen = true;
    [Tooltip("Full-screen circle: gap kept between the circle and the screen edges (viewport 0-0.5).")]
    [Range(0.02f, 0.3f)] public float circleEdgeMargin = 0.12f;
    [Tooltip("Points around the circle.")]
    [Min(3)] public int circleSteps = 8;
    [Tooltip("Circle radius as a fraction of the screen height.")]
    [Range(0.05f, 0.4f)] public float circleRadius = 0.15f;
    [Tooltip("Circle center on screen (viewport 0-1). Default is the center of the top-left section.")]
    public Vector2 circleCenter = new Vector2(1f / 6f, 0.75f);
    [Tooltip("Angle of the first point, in degrees (0 = right, 90 = top).")]
    public float circleStartAngle = 270f;
    [Tooltip("Asteroids per bass hit while circling.")]
    [Min(1)] public int circlePerHit = 2;
    [Tooltip("Hits by other within the activity window that start the circle.")]
    [Min(1)] public int circleBusyHits = 3;
    [Tooltip("Seconds between consecutive asteroids on the circle.")]
    public float circleSpacing = 0.35f;
    [Tooltip("Log to the console when the circle starts and stops.")]
    public bool logCircle = true;
    [Tooltip("Seconds after a shape finishes before another can start.")]
    [Min(0f)] public float shapeCooldown = 4f;
    [Tooltip("Shape asteroids ignore the spawner's on-screen limit so the shape always forms fully.")]
    public bool shapesIgnoreCap = true;

    [Header("Easy difficulty")]
    [Tooltip("Min Gap Seconds is multiplied by this on Easy.")]
    [Min(1f)] public float easyGapMultiplier = 2.5f;
    [Tooltip("Circle Spacing is multiplied by this on Easy.")]
    [Min(1f)] public float easyCircleSpacingMultiplier = 3f;
    [Tooltip("On Easy, at least this many seconds between any two asteroids.")]
    [Min(0f)] public float easyMinSpawnInterval = 1f;
    [Tooltip("Asteroids per busy-stem hit on Easy.")]
    [Min(1)] public int easyBurstCount = 1;
    [Tooltip("Most asteroids on screen at once on Easy.")]
    [Min(1)] public int easyMaxLiveAsteroids = 2;
    [Tooltip("Turn off big (unshootable) asteroids on Easy.")]
    public bool easyNoBigAsteroids = true;

    [Header("Difficult")]
    [Tooltip("Min Gap Seconds is multiplied by this on Difficult (below 1 = more often).")]
    [Range(0.1f, 1f)] public float hardGapMultiplier = 0.5f;
    [Tooltip("Circle Spacing is multiplied by this on Difficult (below 1 = faster circle).")]
    [Range(0.1f, 1f)] public float hardCircleSpacingMultiplier = 0.6f;
    [Tooltip("Asteroids per busy-stem hit on Difficult.")]
    [Min(1)] public int hardBurstCount = 3;
    [Tooltip("Most asteroids on screen at once on Difficult.")]
    [Min(1)] public int hardMaxLiveAsteroids = 5;
    [Tooltip("Every Nth asteroid is big (unshootable) on Difficult. 0 = keep the spawner's value.")]
    [Min(0)] public int hardBigEveryN = 8;
    [Tooltip("Every Nth asteroid is turbo (2 hits) on Difficult. 0 = keep the spawner's value.")]
    [Min(0)] public int hardTurboEveryN = 4;
    [Tooltip("Peak Ratio is multiplied by this on Difficult (below 1 = more hits detected).")]
    [Range(0.5f, 1f)] public float hardPeakRatioMultiplier = 0.8f;

    public enum CircleAlternate { EveryLap, EveryCircle, Never }
    [Tooltip("When the circle switches between counterclockwise and clockwise. EveryLap: after each full trip around. EveryCircle: each time other gets busy again.")]
    public CircleAlternate alternateDirection = CircleAlternate.EveryLap;
    [Tooltip("Direction of the very first circle.")]
    public bool startCounterclockwise = true;

    class Stem
    {
        public string name;
        public AudioClip clip;
        public Vector2Int cell;
        public AudioSource source;
        public float energy;
        public float average;
        public float peak;
        public float lastSpawn = float.NegativeInfinity;
        public readonly System.Collections.Generic.Queue<float> hits = new System.Collections.Generic.Queue<float>();
        public float[] energyTrack;
    }

    struct ScheduledSpawn
    {
        public float spawnAt;
        public float hitTime;
        public Rect area;
        public bool centered;
        public bool ignoreCap;
    }

    /// <summary>Seconds between two loudness values in a stem's track.</summary>
    public const float BakeStep = 1f / 60f;

    Stem[] stems;
    /// <summary>The level's loudness tracks baked in the Editor (<see cref="StemTracks"/>), or null to read the stems' audio.</summary>
    StemTracks.Data bakedTracks;
    float[] sampleBuf;
    readonly System.Collections.Generic.List<ScheduledSpawn> chart = new System.Collections.Generic.List<ScheduledSpawn>();
    int nextChart;
    bool baked;
    bool recording;
    float stepNoteTime;
    AudioSource music;
    ChartTargetSpawner spawner;
    float lead;
    int circleIndex;
    bool circling;
    float nextCircleTime;
    bool counterclockwise = true;
    bool firstCircle = true;
    bool xLeftFirst = true;
    bool firstX = true;
    int shapeLength;
    float shapeReadyAt = float.NegativeInfinity;

    // Settings for the current run, after the difficulty is applied.
    float gapScale = 1f, circleScale = 1f, minSpawnInterval, peakScale = 1f;
    int runBurstCount;
    float lastAnySpawn = float.NegativeInfinity;
    bool savedSpawnerSettings;
    int baseMaxLive, baseBigEveryN, baseTurboEveryN;

    /// <summary>True once stems are loaded for the current level.</summary>
    public bool HasLoadedStems => stems != null && stems.Length > 0;

    public static bool HasStems(GameFlow.Level level) =>
        level != null && (level.drumsStem != null || level.otherStem != null || level.vocalsStem != null || level.bassStem != null);

    /// <summary>
    /// Gets the level's stems ready. With tracks baked in the Editor (<see cref="StemTracks"/>) their audio
    /// isn't needed; otherwise each stem clip is loaded into memory for PCM reads. Call before the song starts.
    /// </summary>
    public IEnumerator Load(GameFlow.Level level)
    {
        Stop();
        if (!HasStems(level)) yield break;

        Stem[] all =
        {
            new Stem { name = "drums", clip = level.drumsStem, cell = drumsCell },
            new Stem { name = "other", clip = level.otherStem, cell = otherCell },
            new Stem { name = "vocals", clip = level.vocalsStem, cell = vocalsCell },
            new Stem { name = "bass", clip = level.bassStem, cell = bassCell }
        };
        Stem[] found = System.Array.FindAll(all, s => s.clip != null);

        bakedTracks = StemTracks.TryLoad(level.id, out StemTracks.Data data) && UsableTracks(data) ? data : null;
        if (bakedTracks == null)
            Debug.LogWarning($"AsteroidChoreography: no baked stem tracks for {level.id} (Bullet Beats > Bake Stem Tracks); reading the stems' audio instead.", this);

        foreach (Stem stem in found)
        {
            if (HasBakedTrack(stem)) continue; // no need for its audio
            if (stem.clip.loadState != AudioDataLoadState.Loaded) stem.clip.LoadAudioData();
            while (stem.clip.loadState == AudioDataLoadState.Loading) yield return null;
        }
        stems = found;
    }

    /// <summary>Samples per loudness window, the same in the Editor bake and at runtime.</summary>
    int Window => Mathf.Max(64, spectrumSize);

    bool UsableTracks(StemTracks.Data data)
    {
        if (Mathf.Abs(data.step - BakeStep) < 1e-6f && data.window == Window) return true;
        Debug.LogWarning($"AsteroidChoreography: baked stem tracks don't match (step {data.step}, window {data.window}); re-bake them. Reading the stems' audio instead.", this);
        return false;
    }

    bool HasBakedTrack(Stem stem) => bakedTracks != null && bakedTracks.tracks.ContainsKey(stem.name);

    /// <summary>
    /// Runs the stem analysis for the whole song before playback, then <see cref="Update"/> only spawns
    /// what was already decided. The count-in can keep going while this yields.
    /// </summary>
    public IEnumerator Prepare(AudioSource song, ChartTargetSpawner targetSpawner, float leadSeconds, float songLength)
    {
        Play(song, targetSpawner, leadSeconds);
        chart.Clear();
        nextChart = 0;
        baked = false;
        recording = true;

        float length = Mathf.Max(0f, songLength);
        if (stems != null)
        {
            foreach (Stem stem in stems)
                if (stem.clip != null) length = Mathf.Max(length, stem.clip.length);
        }

        if (stems != null)
        {
            foreach (Stem stem in stems)
            {
                stem.energyTrack = HasBakedTrack(stem) ? bakedTracks.tracks[stem.name] : BuildTrack(stem.clip, length + lead);
                yield return null;
            }
        }

        float songTime = 0f;
        float yielded = 0f;
        while (songTime <= length)
        {
            Step(songTime + lead, BakeStep);
            songTime += BakeStep;
            if (songTime - yielded >= 2f)
            {
                yielded = songTime;
                yield return null;
            }
        }

        if (stems != null)
        {
            foreach (Stem stem in stems)
                stem.energyTrack = null;
        }
        recording = false;
        baked = true;
        Debug.Log($"AsteroidChoreography: baked {chart.Count} asteroids before playback " +
                  $"({(bakedTracks != null ? "from the Editor-baked stem tracks" : "from the stems' audio")}).", this);
    }

    /// <summary>Arms stem analysis <paramref name="leadSeconds"/> ahead of <paramref name="song"/>.</summary>
    public void Play(AudioSource song, ChartTargetSpawner targetSpawner, float leadSeconds)
    {
        if (!HasLoadedStems || song == null) return;
        music = song;
        spawner = targetSpawner;
        lead = Mathf.Max(0f, leadSeconds);
        circleIndex = 0;
        circling = false;
        counterclockwise = startCounterclockwise;
        firstCircle = true;
        xLeftFirst = xStartLeft;
        firstX = true;
        shapeLength = 0;
        shapeReadyAt = float.NegativeInfinity;
        ApplyDifficulty(ScoreKeeper.SelectedDifficulty);

        foreach (Stem stem in stems)
        {
            stem.average = 0f;
            stem.peak = 0f;
            stem.lastSpawn = float.NegativeInfinity;
            stem.hits.Clear();
        }
    }

    public void Stop()
    {
        music = null;
        chart.Clear();
        nextChart = 0;
        baked = false;
        recording = false;
        bakedTracks = null;
        if (stems == null) return;
        foreach (Stem stem in stems)
            if (stem.source != null) Destroy(stem.source.gameObject);
        stems = null;
    }

    void OnDestroy() => Stop();

    void Update()
    {
        if (music == null || !HasLoadedStems || spawner == null) return;
        BeatClock clock = BeatClock.Instance;
        // music.isPlaying is true while the song runs, even if CornerMute set listener volume to 0.
        if (clock == null || !music.isPlaying) return;
        if (baked)
        {
            DrainChart(clock.SongTime + lead);
            return;
        }

        Step(clock.SongTime + lead, Time.unscaledDeltaTime);
    }

    void Step(float noteTime, float dt)
    {
        stepNoteTime = noteTime;

        // Read every stem from clip PCM (works while muted), then only the loudest may spawn.
        Stem loudest = null;
        foreach (Stem stem in stems)
        {
            stem.energy = EnergyOf(stem, noteTime);
            stem.peak = Mathf.Max(stem.peak * (1f - 0.05f * dt), stem.energy);

            if (loudest == null || stem.energy > loudest.energy) loudest = stem;
        }

        // Count hits on every stem (even ones that don't spawn) to see which is busiest.
        Stem busiest = null;
        foreach (Stem stem in stems)
        {
            if (stem.energy > 0f && stem.energy >= stem.peak * minRelativeEnergy
                && stem.energy > stem.average * peakRatio * peakScale
                && (stem.hits.Count == 0 || noteTime - LastHit(stem) >= minGapSeconds))
                stem.hits.Enqueue(noteTime);
            while (stem.hits.Count > 0 && noteTime - stem.hits.Peek() > activityWindow)
                stem.hits.Dequeue();
            if (stem.hits.Count >= busyHits && (busiest == null || stem.hits.Count > busiest.hits.Count))
                busiest = stem;
        }

        // A busy stem takes over: only it spawns, several asteroids per hit, all in its section.
        Stem spawning = busiest ?? loudest;

        // Drums beat other: if other would spawn but drums are hitting (or busy) too, use drums.
        if (drumsOverOther && spawning != null && spawning.name == "other")
        {
            Stem drums = System.Array.Find(stems, s => s.name == "drums");
            if (drums != null && (IsHit(drums) || drums.hits.Count >= busyHits))
            {
                if (busiest == spawning) busiest = drums.hits.Count >= busyHits ? drums : null;
                spawning = drums;
            }
        }
        int count = busiest != null && busiest == spawning ? runBurstCount : 1;

        // Busy other starts a shape (X or circle). Once started it always finishes: one asteroid
        // every circleSpacing seconds until every point is placed, then a cooldown before the next.
        Stem other = System.Array.Find(stems, s => s.name == "other");
        bool otherBusy = otherCircle && other != null && other.hits.Count >= circleBusyHits;
        Stem vocals = System.Array.Find(stems, s => s.name == "vocals");
        bool vocalsBusy = vocalsFigure8 && vocals != null && vocals.hits.Count >= circleBusyHits;
        if (!circling && (otherBusy || vocalsBusy) && noteTime >= shapeReadyAt)
        {
            circling = true;
            circleIndex = 0;
            nextCircleTime = noteTime;
            if (!otherBusy)
                activeShape = OtherPattern.Figure8;
            else if (mixShapes)
            {
                activeShape = circlesSinceX >= circlesPerX ? OtherPattern.X : OtherPattern.Circle;
                circlesSinceX = activeShape == OtherPattern.X ? 0 : circlesSinceX + 1;
            }
            else activeShape = otherPattern;
            if (activeShape == OtherPattern.X)
            {
                if (!firstX) xLeftFirst = !xLeftFirst;
                firstX = false;
                shapeLength = 2 * Mathf.Max(2, xStepsPerLine);
            }
            else if (activeShape == OtherPattern.Figure8)
            {
                shapeLength = figure8Steps;
            }
            else
            {
                if (alternateDirection == CircleAlternate.EveryCircle && !firstCircle) counterclockwise = !counterclockwise;
                firstCircle = false;
                shapeLength = alternateDirection == CircleAlternate.EveryLap ? circleSteps * 2 : circleSteps;
            }
            if (logCircle) Debug.Log($"AsteroidChoreography: {activeShape} start at {noteTime:0.00}s ({shapeLength} asteroids, {(activeShape == OtherPattern.X ? (xLeftFirst ? "from left" : "from right") : (counterclockwise ? "counterclockwise" : "clockwise"))}).", this);
        }

        if (circling)
        {
            if (noteTime >= nextCircleTime)
            {
                Vector2 point;
                if (activeShape == OtherPattern.X)
                    point = XPoint(circleIndex);
                else if (activeShape == OtherPattern.Figure8)
                    point = Figure8Point(circleIndex);
                else
                {
                    // A full lap is done: turn around and head back the other way from the same point.
                    if (alternateDirection == CircleAlternate.EveryLap && circleIndex > 0 && circleIndex % circleSteps == 0)
                        counterclockwise = !counterclockwise;
                    point = CirclePoint(circleIndex);
                }
                circleIndex++;
                Emit(noteTime, noteTime, new Rect(point.x, point.y, 0f, 0f), true, shapesIgnoreCap);
                lastAnySpawn = noteTime;
                nextCircleTime = noteTime + Mathf.Max(0.05f, circleSpacing * circleScale);

                if (circleIndex >= shapeLength)
                {
                    circling = false;
                    shapeReadyAt = noteTime + shapeCooldown;
                    if (logCircle) Debug.Log($"AsteroidChoreography: {activeShape} done at {noteTime:0.00}s.", this);
                }
            }
        }
        else if (spawning != null)
        {
            bool rested = noteTime - spawning.lastSpawn >= minGapSeconds * gapScale;
            if (IsHit(spawning) && rested)
            {
                Rect area = Section(spawning.cell);
                for (int i = 0; i < count; i++)
                    if (TrySpawn(noteTime + i * burstSpacing, area, spawnAtCenter))
                        spawning.lastSpawn = noteTime;
            }
        }

        foreach (Stem stem in stems)
            stem.average = Mathf.Lerp(stem.average, stem.energy, Mathf.Clamp01(dt * averageSpeed));
    }

    /// <summary>
    /// Viewport point <paramref name="index"/> along the X: first diagonal from the top corner on the
    /// starting side down to the opposite bottom corner, then the other diagonal the same way.
    /// </summary>
    Vector2 XPoint(int index)
    {
        int steps = Mathf.Max(2, xStepsPerLine);
        int line = (index / steps) % 2;
        float t = (index % steps) / (float)(steps - 1);
        float lo = xEdgeMargin, hi = 1f - xEdgeMargin;
        // Line 0 starts on the starting side, line 1 on the other side; both go top to bottom.
        bool fromLeft = line == 0 ? xLeftFirst : !xLeftFirst;
        Vector2 start = new Vector2(fromLeft ? lo : hi, hi);
        Vector2 end = new Vector2(fromLeft ? hi : lo, lo);
        return Vector2.Lerp(start, end, t);
    }

    /// <summary>Viewport point on a sideways figure 8 (lemniscate) starting at the screen center.</summary>
    Vector2 Figure8Point(int index)
    {
        float t = (index % figure8Steps) / (float)figure8Steps * 2f * Mathf.PI;
        float halfWidth = 0.5f - figure8EdgeMargin;
        return new Vector2(0.5f + Mathf.Sin(t) * halfWidth, 0.5f + Mathf.Sin(2f * t) * figure8Height);
    }

    /// <summary>Viewport point <paramref name="index"/> steps counterclockwise around the circle.</summary>
    Vector2 CirclePoint(int index)
    {
        Camera cam = DisplayCamera.Find();
        if (cam == null) cam = Camera.main;
        float aspect = cam != null && cam.aspect > 0f ? cam.aspect : 16f / 9f;
        // Viewport y points up, so a growing angle turns counterclockwise on screen.
        // Counting each lap from 0 means a reversed lap starts where the last one ended.
        int step = index % circleSteps;
        float sign = counterclockwise ? 1f : -1f;
        float angle = (circleStartAngle + sign * step * 360f / circleSteps) * Mathf.Deg2Rad;
        if (circleFullScreen)
        {
            // Around the whole screen: an ellipse filling the viewport, inset by the edge margin.
            float r = 0.5f - circleEdgeMargin;
            return new Vector2(0.5f + Mathf.Cos(angle) * r, 0.5f + Mathf.Sin(angle) * r);
        }
        Vector2 point = circleCenter + new Vector2(Mathf.Cos(angle) * circleRadius / aspect, Mathf.Sin(angle) * circleRadius);
        return new Vector2(Mathf.Clamp01(point.x), Mathf.Clamp01(point.y));
    }

    /// <summary>Sets this run's spawn limits from <paramref name="difficulty"/>. Easy spawns far fewer asteroids.</summary>
    void ApplyDifficulty(Difficulty difficulty)
    {
        if (!savedSpawnerSettings)
        {
            baseMaxLive = spawner.maxLiveAsteroids;
            baseBigEveryN = spawner.bigEveryN;
            baseTurboEveryN = spawner.turboEveryN;
            savedSpawnerSettings = true;
        }

        bool easy = difficulty == Difficulty.Easy;
        bool hard = difficulty == Difficulty.Difficult;
        gapScale = easy ? easyGapMultiplier : hard ? hardGapMultiplier : 1f;
        circleScale = easy ? easyCircleSpacingMultiplier : hard ? hardCircleSpacingMultiplier : 1f;
        peakScale = hard ? hardPeakRatioMultiplier : 1f;
        minSpawnInterval = easy ? easyMinSpawnInterval : 0f;
        runBurstCount = easy ? easyBurstCount : hard ? hardBurstCount : burstCount;
        spawner.maxLiveAsteroids = easy ? easyMaxLiveAsteroids : hard ? hardMaxLiveAsteroids : baseMaxLive;
        spawner.bigEveryN = easy && easyNoBigAsteroids ? 0 : hard && hardBigEveryN > 0 ? hardBigEveryN : baseBigEveryN;
        spawner.turboEveryN = hard && hardTurboEveryN > 0 ? hardTurboEveryN : baseTurboEveryN;
        lastAnySpawn = float.NegativeInfinity;
    }

    /// <summary>Spawns unless the last asteroid was less than the run's minimum interval ago.</summary>
    bool TrySpawn(float time, Rect area, bool centered)
    {
        if (time - lastAnySpawn < minSpawnInterval) return false;
        if (!Emit(stepNoteTime, time, area, centered, false)) return false;
        lastAnySpawn = time;
        return true;
    }

    void DrainChart(float now)
    {
        while (nextChart < chart.Count && chart[nextChart].spawnAt <= now + 0.0005f)
        {
            ScheduledSpawn spawn = chart[nextChart++];
            spawner.SpawnInArea(spawn.hitTime, spawn.area, spawn.centered, spawn.ignoreCap);
        }
    }

    bool Emit(float spawnAt, float hitTime, Rect area, bool centered, bool ignoreCap)
    {
        if (recording)
        {
            chart.Add(new ScheduledSpawn
            {
                spawnAt = spawnAt,
                hitTime = hitTime,
                area = area,
                centered = centered,
                ignoreCap = ignoreCap
            });
            return true;
        }
        return spawner.SpawnInArea(hitTime, area, centered, ignoreCap);
    }

    float EnergyOf(Stem stem, float time)
    {
        if (stem.energyTrack == null) return EnergyAt(stem.clip, time);
        if (time < 0f) return 0f;
        int i = Mathf.FloorToInt(time / BakeStep);
        if (i < 0 || i >= stem.energyTrack.Length) return 0f;
        return stem.energyTrack[i];
    }

    float[] BuildTrack(AudioClip clip, float length)
    {
        if (!TryReadTrack(clip, length, Window, out float[] track, out float soundUntil))
        {
            Debug.LogWarning($"AsteroidChoreography: couldn't read {clip.name}; that stem stays live.", this);
            return null;
        }
        // A stem that goes quiet long before its end most likely didn't survive the build intact.
        if (clip != null && clip.samples > 0 && soundUntil < clip.length * 0.9f - 2f)
            Debug.LogWarning($"AsteroidChoreography: {clip.name} is silent after {soundUntil:0.0} s of {clip.length:0.0} s; nothing is planned past that from this stem.", this);
        if (clip != null) clip.UnloadAudioData();
        return track;
    }

    /// <summary>
    /// Loudness (RMS over <paramref name="window"/> samples) of <paramref name="clip"/> every
    /// <see cref="BakeStep"/> seconds for <paramref name="length"/> seconds, and when its last sound is.
    /// The Editor bake uses this too, so baked and live tracks match. False if the audio can't be read.
    /// </summary>
    public static bool TryReadTrack(AudioClip clip, float length, int window, out float[] track, out float soundUntil)
    {
        int count = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(0f, length) / BakeStep) + 1);
        track = new float[count];
        soundUntil = 0f;
        if (clip == null || clip.samples <= 0) return true;

        int channels = Mathf.Max(1, clip.channels);
        int frames = clip.samples;
        var pcm = new float[frames * channels];
        if (!clip.GetData(pcm, 0))
        {
            track = null;
            return false;
        }

        int rate = Mathf.Max(1, clip.frequency);
        for (int i = 0; i < count; i++)
            track[i] = Rms(pcm, rate, channels, frames, i * BakeStep, window);
        for (int s = pcm.Length - 1; s >= 0; s--)
        {
            if (Mathf.Abs(pcm[s]) <= 0.0001f) continue;
            soundUntil = s / channels / (float)rate;
            break;
        }
        return true;
    }

    static float Rms(float[] pcm, int rate, int channels, int totalFrames, float time, int window)
    {
        if (time < 0f) return 0f;
        int start = Mathf.FloorToInt(time * rate);
        if (start >= totalFrames) return 0f;
        int frames = Mathf.Min(window, totalFrames - start);
        int samples = frames * channels;
        int offset = start * channels;
        double sum = 0.0;
        for (int i = 0; i < samples; i++)
        {
            float sample = pcm[offset + i];
            sum += sample * sample;
        }
        return (float)System.Math.Sqrt(sum / samples);
    }

    /// <summary>
    /// RMS energy of <paramref name="clip"/> around <paramref name="time"/> seconds.
    /// Reads PCM directly so CornerMute (listener volume 0) does not zero out detection.
    /// </summary>
    float EnergyAt(AudioClip clip, float time)
    {
        if (clip == null || time < 0f || time >= clip.length) return 0f;
        int channels = Mathf.Max(1, clip.channels);
        int rate = Mathf.Max(1, clip.frequency);
        int start = Mathf.FloorToInt(time * rate);
        if (start >= clip.samples) return 0f;
        int frames = Mathf.Min(Mathf.Max(64, spectrumSize), clip.samples - start);
        int samples = frames * channels;
        if (sampleBuf == null || sampleBuf.Length < samples) sampleBuf = new float[samples];
        if (!clip.GetData(sampleBuf, start)) return 0f;
        double sum = 0.0;
        for (int i = 0; i < samples; i++) sum += sampleBuf[i] * sampleBuf[i];
        return (float)System.Math.Sqrt(sum / samples);
    }

    /// <summary>True when the stem's energy this frame is loud and jumps above its recent average.</summary>
    bool IsHit(Stem stem) =>
        stem.energy > 0f && stem.energy >= stem.peak * minRelativeEnergy && stem.energy > stem.average * peakRatio * peakScale;

    static float LastHit(Stem stem)
    {
        float last = float.NegativeInfinity;
        foreach (float t in stem.hits) last = t;
        return last;
    }

    /// <summary>Viewport rectangle (0-1) of a cell in the 3 x 2 grid.</summary>
    public Rect Section(Vector2Int cell)
    {
        const int columns = 3, rows = 2;
        int column = Mathf.Clamp(cell.x, 0, columns - 1);
        int row = Mathf.Clamp(cell.y, 0, rows - 1);
        float width = 1f / columns;
        float height = 1f / rows;
        return Rect.MinMaxRect(
            column * width + sectionMargin,
            row * height + sectionMargin,
            (column + 1) * width - sectionMargin,
            (row + 1) * height - sectionMargin);
    }
}
