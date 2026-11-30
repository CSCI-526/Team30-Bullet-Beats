using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Bakes the loudness tracks of every stem level in the LevelCatalog (Flames, Far Out) into
/// Resources/StemTracks/&lt;level id&gt;.bytes (see <see cref="StemTracks"/>), so the game plans those
/// levels without reading the stems' audio. Run it again after changing a level's stems.
/// </summary>
public static class StemTrackBaker
{
    const string OutputFolder = "Assets/Resources/" + StemTracks.Folder;
    /// <summary>Seconds of silence kept past the end of each stem (the live tracks run a little past it too).</summary>
    const float Tail = 2f;

    [MenuItem("Bullet Beats/Bake Stem Tracks")]
    public static void BakeAll()
    {
        LevelCatalog catalog = Resources.Load<LevelCatalog>("LevelCatalog");
        if (catalog == null)
        {
            Debug.LogError("StemTrackBaker: no Resources/LevelCatalog.");
            return;
        }
        Directory.CreateDirectory(OutputFolder);
        int baked = 0;
        foreach (GameFlow.Level level in catalog.levels)
            if (AsteroidChoreography.HasStems(level) && Bake(level)) baked++;
        AssetDatabase.Refresh();
        Debug.Log($"StemTrackBaker: baked the stem tracks of {baked} level(s) into {OutputFolder}.");
    }

    static bool Bake(GameFlow.Level level)
    {
        int window = Mathf.Max(64, AsteroidChoreography.DefaultSpectrumSize);
        var tracks = new List<(string name, float[] track)>();
        var stems = new[] { ("drums", level.drumsStem), ("other", level.otherStem), ("vocals", level.vocalsStem), ("bass", level.bassStem) };
        foreach (var (name, clip) in stems)
        {
            if (clip == null) continue;
            if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
            if (!AsteroidChoreography.TryReadTrack(clip, clip.length + Tail, window, out float[] track, out float soundUntil))
            {
                Debug.LogError($"StemTrackBaker: couldn't read {clip.name} ({level.id}); nothing written for it.");
                return false;
            }
            tracks.Add((name, track));
            Debug.Log($"StemTrackBaker: {level.id} {name}: {clip.name}, {clip.length:0.0} s, {clip.frequency} Hz x {clip.channels}, " +
                      $"sound until {soundUntil:0.0} s, {track.Length} values.");
        }
        File.WriteAllBytes($"{OutputFolder}/{level.id}.bytes", StemTracks.Encode(AsteroidChoreography.BakeStep, window, tracks));
        return true;
    }
}
