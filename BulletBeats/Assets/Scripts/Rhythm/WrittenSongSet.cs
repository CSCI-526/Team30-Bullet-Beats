using UnityEngine;

/// <summary>
/// The 起承转合 clips in Assets/Audio/WrittenSong. Referenced from Resources so a build keeps them.
/// </summary>
[CreateAssetMenu(fileName = "WrittenSongSet", menuName = "Bullet Beats/Written Song Set")]
public class WrittenSongSet : ScriptableObject
{
    public AudioClip[] clips;
    public WormholePortal portalPrefab;
}
