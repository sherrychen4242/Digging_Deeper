using System;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(PhotonView))]
public sealed class PlayerStats : MonoBehaviourPunCallbacks
{
    public const int StartingHealth = 100;
    public const int StartingEnergy = 200;

    public static PlayerStats LocalPlayer { get; private set; }

    public event Action<PlayerStats> StatsChanged;

    public int Health { get; private set; }
    public int Energy { get; private set; }
    public int Diamonds { get; private set; }
    public bool IsAlive => HasUnlimitedResources || Health > 0;
    public bool HasUnlimitedResources =>
        photonView.Owner != null && photonView.Owner.IsMasterClient;

    private bool isInitialized;

    private void Start()
    {
        EnsureInitialized();

        if (photonView.IsMine)
        {
            LocalPlayer = this;
        }
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        EnsureInitialized();

        if (HasUnlimitedResources)
        {
            Health = StartingHealth;
            Energy = StartingEnergy;
            NotifyStatsChanged();
        }
    }

    public bool TrySpendEnergyOnMaster(int amount)
    {
        EnsureInitialized();

        if (!PhotonNetwork.IsMasterClient || amount <= 0)
        {
            return false;
        }

        if (HasUnlimitedResources)
        {
            return true;
        }

        if (Energy < amount)
        {
            return false;
        }

        Energy -= amount;
        BroadcastStats();
        return true;
    }

    public void AddEnergyOnMaster(int amount)
    {
        EnsureInitialized();

        if (!PhotonNetwork.IsMasterClient || amount <= 0 || HasUnlimitedResources)
        {
            return;
        }

        Energy += amount;
        BroadcastStats();
    }

    public void RestoreHealthOnMaster(int amount)
    {
        EnsureInitialized();

        if (!PhotonNetwork.IsMasterClient || amount <= 0 || HasUnlimitedResources)
        {
            return;
        }

        Health = Mathf.Min(StartingHealth, Health + amount);
        BroadcastStats();
    }

    public void AddDiamondsOnMaster(int amount)
    {
        EnsureInitialized();

        if (!PhotonNetwork.IsMasterClient || amount <= 0 || HasUnlimitedResources)
        {
            return;
        }

        Diamonds += amount;
        BroadcastStats();
    }

    public void TakeDamageOnMaster(int amount)
    {
        EnsureInitialized();

        if (!PhotonNetwork.IsMasterClient || amount <= 0 || HasUnlimitedResources)
        {
            return;
        }

        Health = Mathf.Max(0, Health - amount);
        BroadcastStats();
    }

    public static PlayerStats FindForActorNumber(int actorNumber)
    {
        PlayerStats[] playerStats = FindObjectsByType<PlayerStats>(FindObjectsSortMode.None);

        foreach (PlayerStats stats in playerStats)
        {
            if (stats.photonView.Owner != null && stats.photonView.Owner.ActorNumber == actorNumber)
            {
                return stats;
            }
        }

        return null;
    }

    private void EnsureInitialized()
    {
        if (isInitialized)
        {
            return;
        }

        Health = StartingHealth;
        Energy = StartingEnergy;
        Diamonds = 0;
        isInitialized = true;
        NotifyStatsChanged();
    }

    private void BroadcastStats()
    {
        photonView.RPC(
            nameof(ApplyAuthoritativeStats),
            RpcTarget.All,
            Health,
            Energy,
            Diamonds);
    }

    [PunRPC]
    private void ApplyAuthoritativeStats(int health, int energy, int diamonds)
    {
        if (HasUnlimitedResources)
        {
            return;
        }

        Health = Mathf.Max(0, health);
        Energy = Mathf.Max(0, energy);
        Diamonds = Mathf.Max(0, diamonds);
        isInitialized = true;
        NotifyStatsChanged();
    }

    private void NotifyStatsChanged()
    {
        StatsChanged?.Invoke(this);
    }

    private void OnDestroy()
    {
        if (LocalPlayer == this)
        {
            LocalPlayer = null;
        }
    }
}