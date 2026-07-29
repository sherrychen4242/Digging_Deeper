using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

public sealed class PlayerHud : MonoBehaviour
{
    [SerializeField] private GameObject hudRoot;
    [SerializeField] private TMP_Text healthText;
    [SerializeField] private Slider healthSlider;
    [SerializeField] private TMP_Text energyText;
    [SerializeField, FormerlySerializedAs("diamondsText")] private TMP_Text crystalsText;
    [SerializeField, FormerlySerializedAs("potionsText")] private TMP_Text waterText;
    [SerializeField] private TMP_Text earthDebrisText;

    private PlayerStats playerStats;

    private void Awake()
    {
        CreateWaterTextWhenNeeded();
        CreateEarthDebrisTextWhenNeeded();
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
            healthText.text = $"HP: {stats.Health}/{PlayerStats.StartingHealth}";
        }

        if (healthSlider != null)
        {
            healthSlider.minValue = 0f;
            healthSlider.maxValue = PlayerStats.StartingHealth;
            healthSlider.value = Mathf.Clamp(stats.Health, 0, PlayerStats.StartingHealth);
        }

        if (energyText != null)
        {
            energyText.text = stats.Energy.ToString();
        }

        if (crystalsText != null)
        {
            crystalsText.text = stats.Crystals.ToString();
        }

        if (waterText != null)
        {
            waterText.text = stats.Water.ToString();
        }

        if (earthDebrisText != null)
        {
            earthDebrisText.text = stats.EarthDebris.ToString();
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
        SetSliderVisible(healthSlider, isVisible);
        SetTextVisible(energyText, isVisible);
        SetTextVisible(crystalsText, isVisible);
        SetTextVisible(waterText, isVisible);
        SetTextVisible(earthDebrisText, isVisible);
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

    private void CreateEarthDebrisTextWhenNeeded()
    {
        if (earthDebrisText != null || waterText == null || waterText.transform.parent == null)
        {
            return;
        }

        GameObject earthDebrisTextObject = Instantiate(
            waterText.gameObject,
            waterText.transform.parent);
        earthDebrisTextObject.name = "EarthDebrisText";
        earthDebrisText = earthDebrisTextObject.GetComponent<TMP_Text>();

        if (earthDebrisText == null)
        {
            Destroy(earthDebrisTextObject);
            return;
        }

        RectTransform waterRectTransform = waterText.rectTransform;
        RectTransform earthDebrisRectTransform = earthDebrisText.rectTransform;
        float verticalOffset = Mathf.Max(40f, waterRectTransform.rect.height + 8f);
        earthDebrisRectTransform.anchoredPosition =
            waterRectTransform.anchoredPosition + (Vector2.down * verticalOffset);
        earthDebrisText.raycastTarget = false;
    }

    private static void SetTextVisible(TMP_Text text, bool isVisible)
    {
        if (text != null && text.gameObject.activeSelf != isVisible)
        {
            text.gameObject.SetActive(isVisible);
        }
    }

    private static void SetSliderVisible(Slider slider, bool isVisible)
    {
        if (slider != null && slider.gameObject.activeSelf != isVisible)
        {
            slider.gameObject.SetActive(isVisible);
        }
    }
}