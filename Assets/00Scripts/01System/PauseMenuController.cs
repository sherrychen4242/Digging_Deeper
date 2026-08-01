using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class PauseMenuController : MonoBehaviour
{
    private static int openMenuCount;

    [Header("Panel")]
    [SerializeField] private GameObject pauseMenuPanel;
    [SerializeField] private Button openButton;
    [SerializeField] private Button closeButton;

    [Header("Volume Controls")]
    [SerializeField] private Slider musicVolumeSlider;
    [SerializeField] private Slider soundEffectsVolumeSlider;

    [Header("Behavior")]
    [SerializeField] private bool pauseGameplayWhenOpen = true;
    [SerializeField] private bool allowKeyboardToggle = true;
    [SerializeField] private KeyCode toggleKey = KeyCode.Escape;
    [SerializeField] private bool allowGamepadToggle = true;

    private bool isMenuOpen;
    private bool listenersBound;
    private float timeScaleBeforeOpening = 1f;
    private CursorLockMode cursorLockModeBeforeOpening;
    private bool cursorVisibleBeforeOpening;

    public bool IsMenuOpen => isMenuOpen;
    public static bool IsAnyMenuOpen => openMenuCount > 0;

    private void Awake()
    {
        ConfigureSlider(musicVolumeSlider);
        ConfigureSlider(soundEffectsVolumeSlider);

        if (pauseMenuPanel != null)
        {
            pauseMenuPanel.SetActive(false);
        }
    }

    private void OnEnable()
    {
        BindUi();
        RefreshVolumeControls();
    }

    private void OnDisable()
    {
        UnbindUi();

        if (isMenuOpen)
        {
            RestoreGameplayState();
            isMenuOpen = false;
            openMenuCount = Mathf.Max(0, openMenuCount - 1);
        }
    }

    private void Update()
    {
        if (isMenuOpen)
        {
            EnsureMenuCursorVisible();
        }

        bool requestedKeyboardToggle = allowKeyboardToggle && Input.GetKeyDown(toggleKey);
        bool requestedGamepadToggle = allowGamepadToggle &&
            Gamepad.current?.startButton.wasPressedThisFrame == true;

        if (!requestedKeyboardToggle && !requestedGamepadToggle)
        {
            return;
        }

        if (isMenuOpen)
        {
            CloseMenu();
            return;
        }

        if (!MatchSummaryOverlay.IsSummaryVisible)
        {
            OpenMenu();
        }
    }

    public void OpenMenu()
    {
        if (isMenuOpen || pauseMenuPanel == null || MatchSummaryOverlay.IsSummaryVisible)
        {
            return;
        }

        isMenuOpen = true;
    openMenuCount++;
        timeScaleBeforeOpening = Time.timeScale;
        cursorLockModeBeforeOpening = Cursor.lockState;
        cursorVisibleBeforeOpening = Cursor.visible;

        if (pauseGameplayWhenOpen)
        {
            Time.timeScale = 0f;
        }

        pauseMenuPanel.SetActive(true);
        pauseMenuPanel.transform.SetAsLastSibling();
        EnsureMenuCursorVisible();
        RefreshVolumeControls();
    }

    public void CloseMenu()
    {
        if (!isMenuOpen)
        {
            return;
        }

        if (pauseMenuPanel != null)
        {
            pauseMenuPanel.SetActive(false);
        }

        RestoreGameplayState();
        isMenuOpen = false;
        openMenuCount = Mathf.Max(0, openMenuCount - 1);
    }

    public void ToggleMenu()
    {
        if (isMenuOpen)
        {
            CloseMenu();
        }
        else
        {
            OpenMenu();
        }
    }

    private void BindUi()
    {
        if (listenersBound)
        {
            return;
        }

        if (openButton != null)
        {
            openButton.onClick.AddListener(OpenMenu);
        }

        if (closeButton != null)
        {
            closeButton.onClick.AddListener(CloseMenu);
        }

        if (musicVolumeSlider != null)
        {
            musicVolumeSlider.onValueChanged.AddListener(SetMusicVolume);
        }

        if (soundEffectsVolumeSlider != null)
        {
            soundEffectsVolumeSlider.onValueChanged.AddListener(SetSoundEffectsVolume);
        }

        listenersBound = true;
    }

    private void UnbindUi()
    {
        if (!listenersBound)
        {
            return;
        }

        if (openButton != null)
        {
            openButton.onClick.RemoveListener(OpenMenu);
        }

        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(CloseMenu);
        }

        if (musicVolumeSlider != null)
        {
            musicVolumeSlider.onValueChanged.RemoveListener(SetMusicVolume);
        }

        if (soundEffectsVolumeSlider != null)
        {
            soundEffectsVolumeSlider.onValueChanged.RemoveListener(SetSoundEffectsVolume);
        }

        listenersBound = false;
    }

    private void RefreshVolumeControls()
    {
        AudioManager audioManager = AudioManager.Instance;

        if (audioManager == null)
        {
            return;
        }

        if (musicVolumeSlider != null)
        {
            musicVolumeSlider.SetValueWithoutNotify(audioManager.MusicVolume);
        }

        if (soundEffectsVolumeSlider != null)
        {
            soundEffectsVolumeSlider.SetValueWithoutNotify(audioManager.SoundEffectsVolume);
        }
    }

    private static void ConfigureSlider(Slider slider)
    {
        if (slider == null)
        {
            return;
        }

        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.wholeNumbers = false;
    }

    private static void SetMusicVolume(float value)
    {
        AudioManager.Instance?.SetMusicVolume(value);
    }

    private static void SetSoundEffectsVolume(float value)
    {
        AudioManager.Instance?.SetSoundEffectsVolume(value);
    }

    private void RestoreGameplayState()
    {
        if (pauseGameplayWhenOpen)
        {
            Time.timeScale = timeScaleBeforeOpening;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            return;
        }

        Cursor.lockState = cursorLockModeBeforeOpening;
        Cursor.visible = cursorVisibleBeforeOpening;
    }

    private static void EnsureMenuCursorVisible()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }
}