using TMPro;
using UnityEngine;

public sealed class PlayerHud : MonoBehaviour
{
    [SerializeField] private GameObject hudRoot;
    [SerializeField] private TMP_Text healthText;
    [SerializeField] private TMP_Text energyText;
    [SerializeField] private TMP_Text diamondsText;

    private PlayerStats playerStats;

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
    }

    private static void SetTextVisible(TMP_Text text, bool isVisible)
    {
        if (text != null && text.gameObject.activeSelf != isVisible)
        {
            text.gameObject.SetActive(isVisible);
        }
    }
}