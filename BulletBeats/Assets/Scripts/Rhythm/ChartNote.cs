/// <summary>One hittable event from a chart (usually one MIDI note-on).</summary>
[System.Serializable]
public struct ChartNote
{
    /// <summary>Seconds from song start when the target should reach the hit plane.</summary>
    public float time;
    /// <summary>MIDI pitch (e.g. 36 kick, 38 snare).</summary>
    public int pitch;
    public NoteLane lane;
    /// <summary>Spawn as a turbo (orange) asteroid; usually from a consecutive note pair.</summary>
    public bool turbo;

    public ChartNote(float time, int pitch, NoteLane lane, bool turbo = false)
    {
        this.time = time;
        this.pitch = pitch;
        this.lane = lane;
        this.turbo = turbo;
    }
}

/// <summary>Screen column a chart note flies into, across the top two thirds.</summary>
public enum NoteLane
{
    Left,
    Right,
    FarLeft,
    FarRight
}
