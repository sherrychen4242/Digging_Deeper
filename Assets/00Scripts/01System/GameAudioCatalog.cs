using System;
using System.Collections.Generic;
using UnityEngine;

public enum AudioCue
{
    None = 0,

    MainMenuMusic,
    MainGameMusic,
    GardenMusic,

    UiButtonClick,
    UiToggle,

    WormMovement,
    WormJump,
    WormDigging,
    WormShooting,
    WormPickupEarthDebris,
    WormPickupWater,
    WormPickupCrystal,
    WormGotHit,
    EnemyGotHit,
    EnemyDie,
    EnemyAttack,
    EnemyJump,
    PlayerWormDie,
    PlayerWormRespawned,
    PlayerAnsweredCorrectly,
    PlayerAnsweredIncorrectly,
    QuestionAppeared,
    QuestionCountdown,
    GameFinished,

    GardenPlow,
    GardenWater,
    GardenHarvest,
    GardenPlant,

    WormPickupEnergy
}

[Serializable]
public sealed class AudioCueEntry
{
    [SerializeField] private AudioCue cue;
    [SerializeField] private AudioClip clip;
    [SerializeField, Range(0f, 1f)] private float volume = 1f;
    [SerializeField, Range(0f, 1f)] private float pitchVariation;

    public AudioCue Cue => cue;
    public AudioClip Clip => clip;
    public float Volume => volume;
    public float PitchVariation => pitchVariation;

    public AudioCueEntry(AudioCue cue)
    {
        this.cue = cue;
    }
}

[Serializable]
public struct SceneMusicCue
{
    [SerializeField] private string sceneName;
    [SerializeField] private AudioCue musicCue;

    public string SceneName => sceneName;
    public AudioCue MusicCue => musicCue;

    public SceneMusicCue(string sceneName, AudioCue musicCue)
    {
        this.sceneName = sceneName;
        this.musicCue = musicCue;
    }
}

[CreateAssetMenu(
    fileName = "GameAudioCatalog",
    menuName = "Digging Deeper/Audio/Audio Catalog")]
public sealed class GameAudioCatalog : ScriptableObject
{
    [SerializeField] private List<AudioCueEntry> audioCues = new List<AudioCueEntry>();

    private Dictionary<AudioCue, AudioCueEntry> cuesById;

    public bool TryGetCue(AudioCue cue, out AudioCueEntry entry)
    {
        if (cuesById == null)
        {
            BuildLookup();
        }

        return cuesById.TryGetValue(cue, out entry);
    }

    private void OnEnable()
    {
        cuesById = null;
    }

    private void OnValidate()
    {
        AddMissingCueEntries();
        cuesById = null;
    }

    [ContextMenu("Add Missing Audio Cues")]
    private void AddMissingCueEntries()
    {
        if (audioCues == null)
        {
            audioCues = new List<AudioCueEntry>();
        }

        HashSet<AudioCue> assignedCues = new HashSet<AudioCue>();

        foreach (AudioCueEntry entry in audioCues)
        {
            if (entry != null)
            {
                assignedCues.Add(entry.Cue);
            }
        }

        foreach (AudioCue cue in Enum.GetValues(typeof(AudioCue)))
        {
            if (cue != AudioCue.None && assignedCues.Add(cue))
            {
                audioCues.Add(new AudioCueEntry(cue));
            }
        }
    }

    private void BuildLookup()
    {
        cuesById = new Dictionary<AudioCue, AudioCueEntry>();

        if (audioCues == null)
        {
            return;
        }

        foreach (AudioCueEntry entry in audioCues)
        {
            if (entry == null || entry.Cue == AudioCue.None || cuesById.ContainsKey(entry.Cue))
            {
                continue;
            }

            cuesById.Add(entry.Cue, entry);
        }
    }
}