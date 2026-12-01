using System;
using UnityEngine;

/// <summary>
/// Graybox beat clock. Counts beats at a fixed BPM from when the scene starts, or follows
/// <see cref="music"/>'s playback time while that is set and playing. The audio work can drive
/// or replace this later; gameplay only needs <see cref="BeatPosition"/>, <see cref="Judge"/>
/// and <see cref="Beat"/>.
/// </summary>
[DefaultExecutionOrder(-100)]
public class BeatClock : MonoBehaviour
{
    public static BeatClock Instance { get; private set; }

    [Tooltip("Beats per minute.")]
    public float bpm = 100f;
    [Tooltip("Seconds from the start of the song (or scene) to the first beat.")]
    public float firstBeatOffset = 0f;
    [Tooltip("Optional. While this has a clip, SongTime follows its playback timeline.")]
    public AudioSource music;
    [Tooltip("If music is assigned, do not advance the clock until playback actually starts.")]
    public bool holdUntilMusicPlays = true;

    [Header("Timing windows (seconds either side of a beat)")]
    public float perfectWindow = 0.12f;
    public float goodWindow = 0.25f;

    /// <summary>Raised once per beat with the beat's index (0 = first beat).</summary>
    public event Action<int> Beat;

    public float SecondsPerBeat => 60f / Mathf.Max(1f, bpm);

    public bool HasMusic => music != null && music.clip != null;

    [Tooltip("Song length in seconds. 0 = the music clip's length. Longer keeps the clock running after the clip ends.")]
    public float songLength = 0f;

    public float SongLength => external ? externalLength : Mathf.Max(songLength, HasMusic ? music.clip.length : 0f);

    bool musicStarted;
    float clipEndedAt = -1f;
    float lastPlaybackTime;
    bool external;
    float externalTime;
    float externalLength;

    /// <summary>Song time is the stitched timeline from <see cref="PlayExternal"/>, not one clip.</summary>
    public bool TimelineIsExternal => external;

    /// <summary>
    /// Song time is driven by the caller instead of one clip. Used when several clips are
    /// stitched onto a single timeline. <see cref="HasMusic"/> still needs a clip on <see cref="music"/>.
    /// </summary>
    public void PlayExternal(float length)
    {
        external = true;
        externalLength = Mathf.Max(0.01f, length);
        externalTime = 0f;
        musicStarted = true;
        clipEndedAt = -1f;
    }

    public void SetExternal(float time, float length)
    {
        externalTime = Mathf.Max(0f, time);
        externalLength = Mathf.Max(0.01f, length);
    }

    // While the music's pitch is changed (slow motion), the web build reports the playback position
    // wrong: too slow, then a jump forward once the pitch is back to 1. So from the first pitch change
    // the clock counts time itself at the pitch's speed, for the rest of the song.
    bool counting;
    float countedTime;

    public bool IsMusicPlaying => external
        ? externalTime < externalLength - 0.02f
        : HasMusic && (music.isPlaying || (musicStarted && SongTime < SongLength));

    /// <summary>
    /// Song timeline in seconds. Follows <see cref="music"/> once it has a clip; otherwise
    /// falls back to time since this clock awoke.
    /// </summary>
    public float SongTime
    {
        get
        {
            if (external) return externalTime;
            if (HasMusic)
            {
                if (clipEndedAt >= 0f)
                    return music.clip.length + (Time.time - clipEndedAt);
                if (holdUntilMusicPlays && !music.isPlaying && music.timeSamples == 0)
                    return 0f;
                return counting ? countedTime : PlaybackTime;
            }
            return Time.time - startTime;
        }
    }

    float PlaybackTime => (float)music.timeSamples / Mathf.Max(1, music.clip.frequency);

    /// <summary>Beats since the first beat; 12.25 is a quarter beat after beat 12.</summary>
    public float BeatPosition => (SongTime - firstBeatOffset) / SecondsPerBeat;

    float startTime;
    int lastBeat = int.MinValue;

    void Awake()
    {
        if (Instance != null && Instance != this)
            Debug.LogWarning("More than one BeatClock in the scene; using the newest one.", this);
        Instance = this;
        startTime = Time.time;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (HasMusic && music.isPlaying)
        {
            musicStarted = true;
            lastPlaybackTime = counting ? countedTime : PlaybackTime;
        }
        // Only treat the clip as finished if it actually reached the end. The web build also stops
        // the source when the page loses focus, and that must not count as the song ending.
        if (HasMusic && musicStarted && clipEndedAt < 0f && !music.isPlaying && !AudioListener.pause
            && lastPlaybackTime >= music.clip.length - 1f)
            clipEndedAt = Time.time;
        if (HasMusic) CountWhilePitched();

        if (HasMusic && holdUntilMusicPlays && !musicStarted)
            return;

        int beat = Mathf.FloorToInt(BeatPosition);
        if (beat == lastBeat) return;
        lastBeat = beat;
        if (beat >= 0) Beat?.Invoke(beat);
    }

    void CountWhilePitched()
    {
        bool pitched = musicStarted && clipEndedAt < 0f && !Mathf.Approximately(music.pitch, 1f);
        if (!counting)
        {
            if (!pitched) return;
            counting = true;
            countedTime = PlaybackTime;
            return;
        }

        if (music.isPlaying && !AudioListener.pause && Time.timeScale > 0f)
            countedTime += Time.unscaledDeltaTime * music.pitch;
    }

    /// <summary>Call when music is (re)started so beat events resync from the song timeline.</summary>
    public void ResetBeatTracking()
    {
        lastBeat = int.MinValue;
        startTime = Time.time;
        musicStarted = false;
        clipEndedAt = -1f;
        lastPlaybackTime = 0f;
        counting = false;
    }

    /// <summary>Judges an input made this frame against the nearest beat.</summary>
    public BeatJudgment Judge(out int beat, out float offset)
    {
        float position = BeatPosition;
        beat = Mathf.RoundToInt(position);
        offset = (position - beat) * SecondsPerBeat;

        float error = Mathf.Abs(offset);
        if (error <= perfectWindow) return BeatJudgment.Perfect;
        if (error <= goodWindow) return BeatJudgment.Good;
        return BeatJudgment.Miss;
    }

    /// <summary>Judges an input against a chart note time on the song clock.</summary>
    public BeatJudgment JudgeAtSongTime(float noteTime, out float offset)
    {
        offset = SongTime - noteTime;
        float error = Mathf.Abs(offset);
        if (error <= perfectWindow) return BeatJudgment.Perfect;
        if (error <= goodWindow) return BeatJudgment.Good;
        return BeatJudgment.Miss;
    }
}
