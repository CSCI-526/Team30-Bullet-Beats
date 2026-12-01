using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// Minimal Type-0/1 MIDI reader for a single usable note track.
/// Drum files: pitch 36 → Left, 38 → Right. Melodic files: C/D/F/G → four
/// columns left→right (FarLeft, Left, Right, FarRight); other pitches snap to the nearest of those.
/// </summary>
public static class MidiChartReader
{
    public const int PitchLeft = 36;  // kick
    public const int PitchRight = 38; // snare
    /// <summary>Melodic chart pitches left→right: C, D, F, G.</summary>
    public static readonly int[] MelodicPitches = { 60, 62, 65, 67 };
    static readonly NoteLane[] MelodicLanes =
    {
        NoteLane.FarLeft, NoteLane.Left, NoteLane.Right, NoteLane.FarRight
    };

    public static bool TryLoadStreamingChart(string fileName, out List<ChartNote> notes, out float bpm)
    {
        notes = new List<ChartNote>();
        bpm = 100f;
        string resourcePath = "Charts/" + Path.GetFileNameWithoutExtension(fileName);
        TextAsset chart = Resources.Load<TextAsset>(resourcePath);
        if (chart == null)
        {
            Debug.LogError($"MIDI chart not found: Resources/{resourcePath}.bytes");
            return false;
        }
        return TryParse(chart.bytes, notes, out bpm);
    }

    public static bool TryParse(byte[] data, List<ChartNote> notes, out float bpm)
    {
        notes.Clear();
        bpm = 100f;
        if (data == null || data.Length < 14 || data[0] != 'M' || data[1] != 'T' || data[2] != 'h' || data[3] != 'd')
        {
            Debug.LogError("Not a MIDI file.");
            return false;
        }

        int i = 8;
        int format = ReadU16(data, ref i);
        int trackCount = ReadU16(data, ref i);
        int division = ReadU16(data, ref i);
        if ((division & 0x8000) != 0)
        {
            Debug.LogError("SMPTE MIDI timing is not supported.");
            return false;
        }

        var tempoMap = new List<(long tick, int usPerQuarter)>();
        var rawNotes = new List<(long tick, int pitch)>();

        for (int t = 0; t < trackCount; t++)
        {
            if (i + 8 > data.Length || data[i] != 'M' || data[i + 1] != 'T' || data[i + 2] != 'r' || data[i + 3] != 'k')
            {
                Debug.LogError($"Bad MIDI track header at {i}");
                return false;
            }
            i += 4;
            int length = ReadU32(data, ref i);
            int end = i + length;
            long tick = 0;
            int? running = null;

            while (i < end)
            {
                tick += ReadVar(data, ref i);
                int status = data[i];
                if ((status & 0x80) != 0)
                {
                    running = status;
                    i++;
                }
                else
                {
                    if (running == null) return false;
                    status = running.Value;
                }

                if (status == 0xFF)
                {
                    int type = data[i++];
                    int len = ReadVar(data, ref i);
                    if (type == 0x51 && len == 3)
                    {
                        int us = (data[i] << 16) | (data[i + 1] << 8) | data[i + 2];
                        tempoMap.Add((tick, us));
                    }
                    i += len;
                    if (type == 0x2F) break;
                }
                else if (status == 0xF0 || status == 0xF7)
                {
                    int len = ReadVar(data, ref i);
                    i += len;
                }
                else
                {
                    int eventType = status & 0xF0;
                    if (eventType == 0xC0 || eventType == 0xD0)
                    {
                        i += 1;
                    }
                    else
                    {
                        int a = data[i++];
                        int b = data[i++];
                        if (eventType == 0x90 && b > 0)
                            rawNotes.Add((tick, a));
                    }
                }
            }
            i = end;
        }

        if (tempoMap.Count == 0)
            tempoMap.Add((0, 750_000)); // 80 BPM, matches DrumOnly
        tempoMap.Sort((x, y) => x.tick.CompareTo(y.tick));
        bpm = 60_000_000f / tempoMap[0].usPerQuarter;

        bool hasDrums = false;
        foreach (var (_, pitch) in rawNotes)
            if (TryMapLane(pitch, out _)) { hasDrums = true; break; }

        var seen = new HashSet<(long, NoteLane)>();
        foreach (var (tick, pitch) in rawNotes)
        {
            NoteLane lane;
            if (hasDrums)
            {
                if (!TryMapLane(pitch, out lane)) continue;
            }
            else
            {
                // Melodic file: four pitches → four spawn columns left→right.
                lane = LaneForMelodicPitch(pitch);
            }
            if (!seen.Add((tick, lane))) continue;
            notes.Add(new ChartNote(TicksToSeconds(tick, division, tempoMap), pitch, lane));
        }

        notes.Sort((a, b) => a.time.CompareTo(b.time));
        Debug.Log($"MIDI parsed ({format}): {notes.Count} chart notes @ {bpm:0.##} BPM ({(hasDrums ? "drums 36/38" : "melodic C/D/F/G → 4 lanes")}).");
        return notes.Count > 0;
    }

    public static bool TryMapLane(int pitch, out NoteLane lane)
    {
        if (pitch == PitchLeft)
        {
            lane = NoteLane.Left;
            return true;
        }
        if (pitch == PitchRight)
        {
            lane = NoteLane.Right;
            return true;
        }
        lane = default;
        return false;
    }

    /// <summary>
    /// Maps a melodic MIDI pitch to a column: C→FarLeft, D→Left, F→Right, G→FarRight.
    /// Off-scale pitches (and other octaves) snap to the nearest of those four.
    /// </summary>
    public static NoteLane LaneForMelodicPitch(int pitch)
    {
        int pc = ((pitch % 12) + 12) % 12;
        int best = 0;
        int bestDist = int.MaxValue;
        for (int i = 0; i < MelodicPitches.Length; i++)
        {
            int target = MelodicPitches[i] % 12;
            int d = System.Math.Abs(pc - target);
            d = System.Math.Min(d, 12 - d);
            if (d < bestDist)
            {
                bestDist = d;
                best = i;
            }
        }
        return MelodicLanes[best];
    }

    static float TicksToSeconds(long tick, int division, List<(long tick, int usPerQuarter)> tempoMap)
    {
        double seconds = 0;
        long prev = 0;
        int us = tempoMap[0].usPerQuarter;
        int mapIndex = 0;

        while (mapIndex + 1 < tempoMap.Count && tempoMap[mapIndex + 1].tick <= tick)
        {
            long next = tempoMap[mapIndex + 1].tick;
            seconds += (next - prev) * (us / 1_000_000.0) / division;
            prev = next;
            mapIndex++;
            us = tempoMap[mapIndex].usPerQuarter;
        }

        seconds += (tick - prev) * (us / 1_000_000.0) / division;
        return (float)seconds;
    }

    static int ReadU16(byte[] data, ref int i)
    {
        int v = (data[i] << 8) | data[i + 1];
        i += 2;
        return v;
    }

    static int ReadU32(byte[] data, ref int i)
    {
        int v = (data[i] << 24) | (data[i + 1] << 16) | (data[i + 2] << 8) | data[i + 3];
        i += 4;
        return v;
    }

    static int ReadVar(byte[] data, ref int i)
    {
        int v = 0;
        while (true)
        {
            byte c = data[i++];
            v = (v << 7) | (c & 0x7F);
            if ((c & 0x80) == 0) return v;
        }
    }
}
