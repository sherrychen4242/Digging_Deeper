using TMPro;
using UnityEngine;

public sealed class PlayerHud : MonoBehaviour
{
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
        if (healthText != null)
        {
            healthText.text = stats.HasUnlimitedResources ? "HP: Infinite" : $"HP: {stats.Health}";
        }

        if (energyText != null)
        {
            energyText.text = stats.HasUnlimitedResources ? "Energy: Infinite" : $"Energy: {stats.Energy}";
        }

        if (diamondsText != null)
        {
            diamondsText.text = $"Diamonds: {stats.Diamonds}";
        }
    }
}