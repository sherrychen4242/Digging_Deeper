using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

public sealed class PlayerHud : MonoBehaviour
{
    [SerializeField] private GameObject hudRoot;
    [SerializeField] private TMP_Text healthText;
    [SerializeField] private TMP_Text energyText;
    [SerializeField, FormerlySerializedAs("diamondsText")] private TMP_Text crystalsText;
    [SerializeField, FormerlySerializedAs("potionsText")] private TMP_Text waterText;

    private PlayerStats playerStats;

    private void Awake()
    {
        CreateWaterTextWhenNeeded();
    }

    private void Update()
    {
        if (playerStats == PlayerStats.LocalPlayer)
        {
            return;
        }

        BindToLocalPlayer();
    }

    private void OnDestroy()
    {
        UnbindFromPlayer();
    }

    private void BindToLocalPlayer()
    {
        UnbindFromPlayer();
        playerStats = PlayerStats.LocalPlayer;

        if (playerStats != null)
        {
            playerStats.StatsChanged += Refresh;
            Refresh(playerStats);
        }
    }

    private void UnbindFromPlayer()
    {
        if (playerStats != null)
        {
            playerStats.StatsChanged -= Refresh;
            playerStats = null;
        }
    }

    private void Refresh(PlayerStats stats)
    {
        SetHudVisible(!stats.HasUnlimitedResources);

        if (stats.HasUnlimitedResources)
        {
            return;
        }

        if (healthText != null)
        {
            healthText.text = $"HP: {stats.Health}";
        }

        if (energyText != null)
        {
            energyText.text = $"Energy: {stats.Energy}";
        }

        if (crystalsText != null)
        {
            crystalsText.text = $"Crystals: {stats.Crystals}";
        }

        if (waterText != null)
        {
            waterText.text = $"Water: {stats.Water}";
        }
    }

    private void SetHudVisible(bool isVisible)
    {
        if (hudRoot != null)
        {
            if (hudRoot.activeSelf != isVisible)
            {
                hudRoot.SetActive(isVisible);
            }

            return;
        }

        SetTextVisible(healthText, isVisible);
        SetTextVisible(energyText, isVisible);
        SetTextVisible(crystalsText, isVisible);
        SetTextVisible(waterText, isVisible);
    }

    private void CreateWaterTextWhenNeeded()
    {
        if (waterText != null || crystalsText == null || crystalsText.transform.parent == null)
        {
            return;
        }

        GameObject waterTextObject = Instantiate(
            crystalsText.gameObject,
            crystalsText.transform.parent);
        waterTextObject.name = "WaterText";
        waterText = waterTextObject.GetComponent<TMP_Text>();

        if (waterText == null)
        {
            Destroy(waterTextObject);
            return;
        }

        RectTransform crystalsRectTransform = crystalsText.rectTransform;
        RectTransform waterRectTransform = waterText.rectTransform;
        float verticalOffset = Mathf.Max(40f, crystalsRectTransform.rect.height + 8f);
        waterRectTransform.anchoredPosition =
            crystalsRectTransform.anchoredPosition + (Vector2.down * verticalOffset);
        waterText.raycastTarget = false;
    }

    private static void SetTextVisible(TMP_Text text, bool isVisible)
    {
        if (text != null && text.gameObject.activeSelf != isVisible)
        {
            text.gameObject.SetActive(isVisible);
        }
    }
}