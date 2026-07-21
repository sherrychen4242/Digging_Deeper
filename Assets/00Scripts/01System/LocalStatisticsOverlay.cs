using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class LocalStatisticsOverlay : MonoBehaviour
{
    [Header("Panel")]
    [SerializeField] private GameObject statisticsPanel;
    [SerializeField] private Button closeButton;

    [Header("Statistics Text")]
    [SerializeField] private TMP_Text diamondsText;
    [SerializeField] private TMP_Text potionsText;
    [SerializeField] private TMP_Text cubesDestroyedText;
    [SerializeField] private TMP_Text diamondsFoundText;
    [SerializeField] private TMP_Text monstersDestroyedText;

    private void Awake()
    {
        if (closeButton != null)
        {
            closeButton.onClick.AddListener(HideStatistics);
        }

        HideStatistics();
    }

    private void OnDestroy()
    {
        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(HideStatistics);
        }
    }

    public void ShowStatistics()
    {
        if (statisticsPanel == null)
        {
            Debug.LogWarning(
                "LocalStatisticsOverlay requires a Statistics Panel reference.",
                this);
            return;
        }

        RefreshStatistics();
        statisticsPanel.SetActive(true);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void HideStatistics()
    {
        if (statisticsPanel != null)
        {
            statisticsPanel.SetActive(false);
        }
    }

    public void RefreshStatistics()
    {
        LocalPlayerProgressSnapshot progress = LocalPlayerProgress.GetSnapshot();
        SetText(diamondsText, $"Diamonds: {progress.Diamonds}");
        SetText(potionsText, $"Potions: {progress.Potions}");
        SetText(cubesDestroyedText, $"Cubes Destroyed: {progress.CubesDestroyed}");
        SetText(diamondsFoundText, $"Diamonds Found: {progress.DiamondsFound}");
        SetText(monstersDestroyedText, $"Monsters Destroyed: {progress.MonstersDestroyed}");
    }

    private static void SetText(TMP_Text text, string value)
    {
        if (text != null)
        {
            text.text = value;
        }
    }
}