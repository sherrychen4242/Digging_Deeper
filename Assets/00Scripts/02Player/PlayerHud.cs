using TMPro;
using UnityEngine;

public sealed class PlayerHud : MonoBehaviour
{
    [SerializeField] private GameObject hudRoot;
    [SerializeField] private TMP_Text healthText;
    [SerializeField] private TMP_Text energyText;
    [SerializeField] private TMP_Text diamondsText;
    [SerializeField] private TMP_Text potionsText;

    private PlayerStats playerStats;

    private void Awake()
    {
        CreatePotionTextWhenNeeded();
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

        if (diamondsText != null)
        {
            diamondsText.text = $"Diamonds: {stats.Diamonds}";
        }

        if (potionsText != null)
        {
            potionsText.text = $"Potions: {stats.Potions}";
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
        SetTextVisible(diamondsText, isVisible);
        SetTextVisible(potionsText, isVisible);
    }

    private void CreatePotionTextWhenNeeded()
    {
        if (potionsText != null || diamondsText == null || diamondsText.transform.parent == null)
        {
            return;
        }

        GameObject potionTextObject = Instantiate(
            diamondsText.gameObject,
            diamondsText.transform.parent);
        potionTextObject.name = "PotionsText";
        potionsText = potionTextObject.GetComponent<TMP_Text>();

        if (potionsText == null)
        {
            Destroy(potionTextObject);
            return;
        }

        RectTransform diamondsRectTransform = diamondsText.rectTransform;
        RectTransform potionsRectTransform = potionsText.rectTransform;
        float verticalOffset = Mathf.Max(40f, diamondsRectTransform.rect.height + 8f);
        potionsRectTransform.anchoredPosition =
            diamondsRectTransform.anchoredPosition + (Vector2.down * verticalOffset);
        potionsText.raycastTarget = false;
    }

    private static void SetTextVisible(TMP_Text text, bool isVisible)
    {
        if (text != null && text.gameObject.activeSelf != isVisible)
        {
            text.gameObject.SetActive(isVisible);
        }
    }
}