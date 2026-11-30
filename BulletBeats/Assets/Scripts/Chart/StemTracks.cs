using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// The loudness tracks <see cref="AsteroidChoreography"/> plans a stem level from, worked out in the
/// Editor (Bullet Beats > Bake Stem Tracks) and saved as Resources/StemTracks/&lt;level id&gt;.bytes.
/// With these the game never reads the stems' audio itself: in the web build made on CI the stems read
/// as silent after a point (Flames from about 46 s of 87), so nothing was planned for the rest of the
/// song and the asteroids stopped. Re-bake after changing a level's stems.
/// </summary>
public static class StemTracks
{
    public const string Folder = "StemTracks";
    const int Magic = 0x4B545342; // "BSTK"
    const int Version = 1;

    public class Data
    {
        /// <summary>Seconds between two values of a track.</summary>
        public float step;
        /// <summary>Samples per loudness window (<see cref="AsteroidChoreography.spectrumSize"/>).</summary>
        public int window;
        /// <summary>Loudness per stem name ("drums", "other", "vocals", "bass").</summary>
        public readonly Dictionary<string, float[]> tracks = new Dictionary<string, float[]>();
    }

    /// <summary>The baked tracks for <paramref name="levelId"/>, if there are any.</summary>
    public static bool TryLoad(string levelId, out Data data)
    {
        data = null;
        if (string.IsNullOrEmpty(levelId)) return false;
        TextAsset file = Resources.Load<TextAsset>(Folder + "/" + levelId);
        if (file == null) return false;
        try
        {
            using var reader = new BinaryReader(new MemoryStream(file.bytes));
            if (reader.ReadInt32() != Magic || reader.ReadInt32() != Version) return false;
            data = new Data { step = reader.ReadSingle(), window = reader.ReadInt32() };
            int stems = reader.ReadInt32();
            for (int s = 0; s < stems; s++)
            {
                string name = reader.ReadString();
                var track = new float[reader.ReadInt32()];
                for (int i = 0; i < track.Length; i++) track[i] = reader.ReadSingle();
                data.tracks[name] = track;
            }
            return true;
        }
        catch (EndOfStreamException)
        {
            Debug.LogWarning($"StemTracks: {Folder}/{levelId}.bytes is cut short; the stems are read live instead.");
            data = null;
            return false;
        }
    }

    /// <summary>The file <see cref="TryLoad"/> reads.</summary>
    public static byte[] Encode(float step, int window, IReadOnlyList<(string name, float[] track)> tracks)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write(Magic);
            writer.Write(Version);
            writer.Write(step);
            writer.Write(window);
            writer.Write(tracks.Count);
            foreach (var (name, track) in tracks)
            {
                writer.Write(name);
                writer.Write(track.Length);
                foreach (float value in track) writer.Write(value);
            }
        }
        return stream.ToArray();
    }
}
