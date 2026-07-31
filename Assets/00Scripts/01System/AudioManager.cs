using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
public sealed class AudioManager : MonoBehaviour
{
    private const string MusicVolumePreferenceKey = "DiggingDeeper.Audio.MusicVolume";
    private const string SoundEffectsVolumePreferenceKey = "DiggingDeeper.Audio.SoundEffectsVolume";

    public static AudioManager Instance { get; private set; }

    [Header("Audio Catalog")]
    [SerializeField] private GameAudioCatalog audioCatalog;

    [Header("Scene Music")]
    [SerializeField] private SceneMusicCue[] sceneMusicCues =
    {
        new SceneMusicCue("MainMenu", AudioCue.MainMenuMusic),
        new SceneMusicCue("MainGame", AudioCue.MainGameMusic),
        new SceneMusicCue("Garden", AudioCue.GardenMusic)
    };
    [SerializeField] private AudioSource musicSource;

    [Header("Sound Effects")]
    [SerializeField] private AudioSource[] soundEffectSources = new AudioSource[0];
    [SerializeField] private AudioSource loopingSoundEffectSource;
    [SerializeField] private AudioSource interruptibleSoundEffectSource;
    [SerializeField, Min(1)] private int fallbackSoundEffectSourceCount = 8;

    [Header("UI Interaction Sounds")]
    [SerializeField] private bool playUiInteractionSounds = true;
    [SerializeField, Min(0.05f)] private float uiListenerRefreshInterval = 0.5f;

    [Header("Default Volumes")]
    [SerializeField, Range(0f, 1f)] private float defaultMusicVolume = 1f;
    [SerializeField, Range(0f, 1f)] private float defaultSoundEffectsVolume = 1f;

    private readonly HashSet<Button> buttonsWithUiSound = new HashSet<Button>();
    private readonly HashSet<Toggle> togglesWithUiSound = new HashSet<Toggle>();
    private float musicVolume;
    private float soundEffectsVolume;
    private int nextSoundEffectSourceIndex;
    private float nextUiListenerRefreshTime;
    private AudioCue activeMusicCue = AudioCue.None;
    private AudioCue activeLoopingCue = AudioCue.None;
    private AudioCue activeInterruptibleCue = AudioCue.None;

    public float MusicVolume => musicVolume;
    public float SoundEffectsVolume => soundEffectsVolume;

    public static void PlaySound(AudioCue cue)
    {
        Instance?.PlaySoundEffect(cue);
    }

    public static void SetLoopingSound(AudioCue cue, bool shouldPlay)
    {
        Instance?.SetLoopingSoundInternal(cue, shouldPlay);
    }

    public static void StopLoopingSound(AudioCue cue)
    {
        Instance?.StopLoopingSoundInternal(cue);
    }

    public static void PlayInterruptibleSound(AudioCue cue)
    {
        Instance?.PlayInterruptibleSoundInternal(cue);
    }

    public static void StopInterruptibleSound(AudioCue cue)
    {
        Instance?.StopInterruptibleSoundInternal(cue);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        EnsureAudioSources();
        LoadVolumes();
        RefreshUiSoundListeners();
    }

    private void OnEnable()
    {
        SceneManager.activeSceneChanged += HandleActiveSceneChanged;
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void Start()
    {
        PlaySceneMusic(SceneManager.GetActiveScene());
        RefreshUiSoundListeners();
    }

    private void OnDisable()
    {
        SceneManager.activeSceneChanged -= HandleActiveSceneChanged;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        UnbindUiSoundListeners();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        if (Time.unscaledTime < nextUiListenerRefreshTime)
        {
            return;
        }

        nextUiListenerRefreshTime = Time.unscaledTime + uiListenerRefreshInterval;
        RefreshUiSoundListeners();
    }

    public void SetMusicVolume(float value)
    {
        musicVolume = Mathf.Clamp01(value);
        ApplyVolumeSettings();
        PlayerPrefs.SetFloat(MusicVolumePreferenceKey, musicVolume);
        PlayerPrefs.Save();
    }

    public void SetSoundEffectsVolume(float value)
    {
        soundEffectsVolume = Mathf.Clamp01(value);
        ApplyVolumeSettings();
        PlayerPrefs.SetFloat(SoundEffectsVolumePreferenceKey, soundEffectsVolume);
        PlayerPrefs.Save();
    }

    public void PlayMusic(AudioCue cue)
    {
        PlayMusicInternal(cue);
    }

    public void StopMusic()
    {
        if (musicSource == null)
        {
            return;
        }

        musicSource.Stop();
        musicSource.clip = null;
        activeMusicCue = AudioCue.None;
    }

    public void PlaySoundEffect(AudioCue cue)
    {
        if (!TryGetCue(cue, out AudioCueEntry entry) || entry.Clip == null)
        {
            return;
        }

        AudioSource source = GetSoundEffectSource();

        if (source == null)
        {
            return;
        }

        source.volume = soundEffectsVolume;
        source.pitch = 1f + Random.Range(-entry.PitchVariation, entry.PitchVariation);
        source.PlayOneShot(entry.Clip, entry.Volume);
    }

    private void HandleActiveSceneChanged(Scene previousScene, Scene activeScene)
    {
        PlaySceneMusic(activeScene);
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode loadSceneMode)
    {
        RefreshUiSoundListeners();
    }

    private void PlaySceneMusic(Scene activeScene)
    {
        if (sceneMusicCues != null)
        {
            foreach (SceneMusicCue sceneMusicCue in sceneMusicCues)
            {
                if (sceneMusicCue.SceneName == activeScene.name)
                {
                    PlayMusicInternal(sceneMusicCue.MusicCue);
                    return;
                }
            }
        }

        StopMusic();
    }

    private void PlayMusicInternal(AudioCue cue)
    {
        if (!TryGetCue(cue, out AudioCueEntry entry) || entry.Clip == null || musicSource == null)
        {
            StopMusic();
            return;
        }

        if (musicSource.isPlaying && musicSource.clip == entry.Clip)
        {
            activeMusicCue = cue;
            musicSource.volume = musicVolume * entry.Volume;
            return;
        }

        musicSource.Stop();
        musicSource.clip = entry.Clip;
        musicSource.loop = true;
        musicSource.pitch = 1f;
        musicSource.volume = musicVolume * entry.Volume;
        musicSource.Play();
        activeMusicCue = cue;
    }

    private void SetLoopingSoundInternal(AudioCue cue, bool shouldPlay)
    {
        if (!shouldPlay)
        {
            StopLoopingSoundInternal(cue);
            return;
        }

        if (!TryGetCue(cue, out AudioCueEntry entry) || entry.Clip == null ||
            loopingSoundEffectSource == null)
        {
            return;
        }

        if (activeLoopingCue == cue && loopingSoundEffectSource.isPlaying)
        {
            loopingSoundEffectSource.volume = soundEffectsVolume * entry.Volume;
            return;
        }

        loopingSoundEffectSource.Stop();
        loopingSoundEffectSource.clip = entry.Clip;
        loopingSoundEffectSource.loop = true;
        loopingSoundEffectSource.pitch = 1f;
        loopingSoundEffectSource.volume = soundEffectsVolume * entry.Volume;
        loopingSoundEffectSource.Play();
        activeLoopingCue = cue;
    }

    private void StopLoopingSoundInternal(AudioCue cue)
    {
        if (loopingSoundEffectSource == null || activeLoopingCue != cue)
        {
            return;
        }

        loopingSoundEffectSource.Stop();
        loopingSoundEffectSource.clip = null;
        activeLoopingCue = AudioCue.None;
    }

    private void PlayInterruptibleSoundInternal(AudioCue cue)
    {
        if (!TryGetCue(cue, out AudioCueEntry entry) || entry.Clip == null ||
            interruptibleSoundEffectSource == null)
        {
            return;
        }

        interruptibleSoundEffectSource.Stop();
        interruptibleSoundEffectSource.clip = entry.Clip;
        interruptibleSoundEffectSource.loop = false;
        interruptibleSoundEffectSource.pitch =
            1f + Random.Range(-entry.PitchVariation, entry.PitchVariation);
        interruptibleSoundEffectSource.volume = soundEffectsVolume * entry.Volume;
        interruptibleSoundEffectSource.Play();
        activeInterruptibleCue = cue;
    }

    private void StopInterruptibleSoundInternal(AudioCue cue)
    {
        if (interruptibleSoundEffectSource == null || activeInterruptibleCue != cue)
        {
            return;
        }

        interruptibleSoundEffectSource.Stop();
        interruptibleSoundEffectSource.clip = null;
        activeInterruptibleCue = AudioCue.None;
    }

    private void EnsureAudioSources()
    {
        if (musicSource == null)
        {
            musicSource = CreateAudioSource("Music Source");
        }

        if (loopingSoundEffectSource == null)
        {
            loopingSoundEffectSource = CreateAudioSource("Looping Sound Effect Source");
        }

        if (interruptibleSoundEffectSource == null ||
            interruptibleSoundEffectSource == musicSource ||
            interruptibleSoundEffectSource == loopingSoundEffectSource)
        {
            interruptibleSoundEffectSource =
                CreateAudioSource("Interruptible Sound Effect Source");
        }

        List<AudioSource> validSoundEffectSources = new List<AudioSource>();

        if (soundEffectSources != null)
        {
            foreach (AudioSource source in soundEffectSources)
            {
                if (source != null && source != musicSource && source != loopingSoundEffectSource &&
                    source != interruptibleSoundEffectSource)
                {
                    validSoundEffectSources.Add(source);
                }
            }
        }

        int desiredSourceCount = Mathf.Max(1, fallbackSoundEffectSourceCount);

        while (validSoundEffectSources.Count < desiredSourceCount)
        {
            validSoundEffectSources.Add(
                CreateAudioSource($"Sound Effect Source {validSoundEffectSources.Count + 1}"));
        }

        soundEffectSources = validSoundEffectSources.ToArray();

        ConfigureSource(musicSource);
        ConfigureSource(loopingSoundEffectSource);
    ConfigureSource(interruptibleSoundEffectSource);

        foreach (AudioSource source in soundEffectSources)
        {
            ConfigureSource(source);
        }
    }

    private AudioSource GetSoundEffectSource()
    {
        if (soundEffectSources == null || soundEffectSources.Length == 0)
        {
            return null;
        }

        for (int offset = 0; offset < soundEffectSources.Length; offset++)
        {
            int sourceIndex = (nextSoundEffectSourceIndex + offset) % soundEffectSources.Length;
            AudioSource source = soundEffectSources[sourceIndex];

            if (source != null && !source.isPlaying)
            {
                nextSoundEffectSourceIndex = (sourceIndex + 1) % soundEffectSources.Length;
                return source;
            }
        }

        AudioSource fallbackSource = soundEffectSources[nextSoundEffectSourceIndex];
        nextSoundEffectSourceIndex =
            (nextSoundEffectSourceIndex + 1) % soundEffectSources.Length;
        return fallbackSource;
    }

    private AudioSource CreateAudioSource(string sourceName)
    {
        GameObject sourceObject = new GameObject(sourceName);
        sourceObject.transform.SetParent(transform, false);
        return sourceObject.AddComponent<AudioSource>();
    }

    private static void ConfigureSource(AudioSource source)
    {
        source.playOnAwake = false;
        source.spatialBlend = 0f;
    }

    private bool TryGetCue(AudioCue cue, out AudioCueEntry entry)
    {
        entry = null;
        return cue != AudioCue.None && audioCatalog != null && audioCatalog.TryGetCue(cue, out entry);
    }

    private void LoadVolumes()
    {
        musicVolume = PlayerPrefs.GetFloat(
            MusicVolumePreferenceKey,
            Mathf.Clamp01(defaultMusicVolume));
        soundEffectsVolume = PlayerPrefs.GetFloat(
            SoundEffectsVolumePreferenceKey,
            Mathf.Clamp01(defaultSoundEffectsVolume));
        ApplyVolumeSettings();
    }

    private void ApplyVolumeSettings()
    {
        if (musicSource != null)
        {
            musicSource.volume = musicVolume * GetCueVolume(activeMusicCue);
        }

        if (loopingSoundEffectSource != null)
        {
            loopingSoundEffectSource.volume =
                soundEffectsVolume * GetCueVolume(activeLoopingCue);
        }

        if (interruptibleSoundEffectSource != null)
        {
            interruptibleSoundEffectSource.volume =
                soundEffectsVolume * GetCueVolume(activeInterruptibleCue);
        }

        if (soundEffectSources == null)
        {
            return;
        }

        foreach (AudioSource source in soundEffectSources)
        {
            if (source != null)
            {
                source.volume = soundEffectsVolume;
            }
        }
    }

    private float GetCueVolume(AudioCue cue)
    {
        return TryGetCue(cue, out AudioCueEntry entry) ? entry.Volume : 1f;
    }

    private void RefreshUiSoundListeners()
    {
        if (!playUiInteractionSounds)
        {
            UnbindUiSoundListeners();
            return;
        }

        buttonsWithUiSound.RemoveWhere(button => button == null);
        togglesWithUiSound.RemoveWhere(toggle => toggle == null);

        foreach (Button button in FindObjectsByType<Button>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (button != null && buttonsWithUiSound.Add(button))
            {
                button.onClick.AddListener(PlayUiButtonClickSound);
            }
        }

        foreach (Toggle toggle in FindObjectsByType<Toggle>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (toggle != null && togglesWithUiSound.Add(toggle))
            {
                toggle.onValueChanged.AddListener(PlayUiToggleSound);
            }
        }
    }

    private void UnbindUiSoundListeners()
    {
        foreach (Button button in buttonsWithUiSound)
        {
            if (button != null)
            {
                button.onClick.RemoveListener(PlayUiButtonClickSound);
            }
        }

        foreach (Toggle toggle in togglesWithUiSound)
        {
            if (toggle != null)
            {
                toggle.onValueChanged.RemoveListener(PlayUiToggleSound);
            }
        }

        buttonsWithUiSound.Clear();
        togglesWithUiSound.Clear();
    }

    private void PlayUiButtonClickSound()
    {
        PlaySoundEffect(AudioCue.UiButtonClick);
    }

    private void PlayUiToggleSound(bool isOn)
    {
        PlaySoundEffect(AudioCue.UiToggle);
    }
}