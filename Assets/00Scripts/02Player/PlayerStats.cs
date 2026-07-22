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
    public const int RespawnDiamondPenalty = 10;
    public const int PotionHealthRestoreAmount = 10;

    public static PlayerStats LocalPlayer { get; private set; }

    public event Action<PlayerStats> StatsChanged;

    public int Health { get; private set; }
    public int Energy { get; private set; }
    public int Diamonds { get; private set; }
    public int Potions { get; private set; }
    public int CubesDestroyedThisMatch { get; private set; }
    public int DiamondsFoundThisMatch { get; private set; }
    public int MonstersDestroyedThisMatch { get; private set; }
    public bool IsAlive => HasUnlimitedResources || Health > 0;
    public bool HasUnlimitedResources =>
        photonView.Owner != null && photonView.Owner.IsMasterClient;

    private bool isInitialized;
    private bool respawnRequested;
    private int savedCubesDestroyedThisMatch;
    private int savedDiamondsFoundThisMatch;
    private int savedMonstersDestroyedThisMatch;
    private double nextGardenHealthRecoveryTime;

    private void Start()
    {
        EnsureInitialized();

        if (photonView.IsMine)
        {
            LocalPlayer = this;

            GardenSessionBuffController gardenSessionBuffs =
                GetComponent<GardenSessionBuffController>();

            if (gardenSessionBuffs == null)
            {
                gardenSessionBuffs = gameObject.AddComponent<GardenSessionBuffController>();
            }

            gardenSessionBuffs.InitializeForSession(this);

            if (!PhotonNetwork.IsMasterClient)
            {
                photonView.RPC(
                    nameof(SubmitInitialInventoryOnMaster),
                    RpcTarget.MasterClient,
                    Diamonds,
                    Potions);
            }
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
        DiamondsFoundThisMatch += amount;
        BroadcastStats();
    }

    public void AddPotionsOnMaster(int amount)
    {
        EnsureInitialized();

        if (!PhotonNetwork.IsMasterClient || amount <= 0 || HasUnlimitedResources)
        {
            return;
        }

        Potions += amount;
        BroadcastStats();
    }

    public void RecordCubeDestroyedOnMaster()
    {
        EnsureInitialized();

        if (!PhotonNetwork.IsMasterClient)
        {
            return;
        }

        CubesDestroyedThisMatch++;
        BroadcastStats();
    }

    public void RecordMonsterDestroyedOnMaster()
    {
        EnsureInitialized();

        if (!PhotonNetwork.IsMasterClient)
        {
            return;
        }

        MonstersDestroyedThisMatch++;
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

        if (Health == 0)
        {
            RespawnOnMaster(true);
            return;
        }

        BroadcastStats();
    }

    public void RequestFallRespawn()
    {
        if (!photonView.IsMine || respawnRequested || !PhotonNetwork.InRoom)
        {
            return;
        }

        respawnRequested = true;

        if (PhotonNetwork.IsMasterClient)
        {
            RespawnOnMaster(false);
            return;
        }

        photonView.RPC(nameof(RequestFallRespawnOnMaster), RpcTarget.MasterClient);
    }

    public void RequestUsePotion()
    {
        if (!photonView.IsMine || !PhotonNetwork.InRoom || !IsAlive)
        {
            return;
        }

        if (PhotonNetwork.IsMasterClient)
        {
            TryUsePotionOnMaster();
            return;
        }

        photonView.RPC(nameof(RequestUsePotionOnMaster), RpcTarget.MasterClient);
    }

    public void RequestGardenHealthRegeneration(int amount, float intervalSeconds)
    {
        if (!photonView.IsMine || !PhotonNetwork.InRoom || !IsAlive || amount <= 0 ||
            intervalSeconds <= 0f)
        {
            return;
        }

        if (PhotonNetwork.IsMasterClient)
        {
            TryRestoreGardenHealthOnMaster(amount, intervalSeconds);
            return;
        }

        photonView.RPC(
            nameof(RequestGardenHealthRegenerationOnMaster),
            RpcTarget.MasterClient,
            amount,
            intervalSeconds);
    }

    public void ResetSavedProgressForTesting()
    {
        if (!photonView.IsMine)
        {
            return;
        }

        LocalPlayerProgress.Reset();
        savedCubesDestroyedThisMatch = CubesDestroyedThisMatch;
        savedDiamondsFoundThisMatch = DiamondsFoundThisMatch;
        savedMonstersDestroyedThisMatch = MonstersDestroyedThisMatch;

        if (!PhotonNetwork.InRoom || HasUnlimitedResources)
        {
            return;
        }

        if (PhotonNetwork.IsMasterClient)
        {
            ResetPersistentInventoryOnMaster();
            return;
        }

        photonView.RPC(
            nameof(RequestResetPersistentInventoryOnMaster),
            RpcTarget.MasterClient);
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
        LocalPlayerProgressSnapshot savedProgress = photonView.IsMine && !HasUnlimitedResources
            ? LocalPlayerProgress.GetSnapshot()
            : default;
        Diamonds = savedProgress.Diamonds;
        Potions = savedProgress.Potions;
        CubesDestroyedThisMatch = 0;
        DiamondsFoundThisMatch = 0;
        MonstersDestroyedThisMatch = 0;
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
            Diamonds,
            Potions,
            CubesDestroyedThisMatch,
            DiamondsFoundThisMatch,
            MonstersDestroyedThisMatch);
    }

    [PunRPC]
    private void ApplyAuthoritativeStats(
        int health,
        int energy,
        int diamonds,
        int potions,
        int cubesDestroyedThisMatch,
        int diamondsFoundThisMatch,
        int monstersDestroyedThisMatch)
    {
        if (HasUnlimitedResources)
        {
            return;
        }

        Health = Mathf.Max(0, health);
        Energy = Mathf.Max(0, energy);
        Diamonds = Mathf.Max(0, diamonds);
        Potions = Mathf.Max(0, potions);
        CubesDestroyedThisMatch = Mathf.Max(0, cubesDestroyedThisMatch);
        DiamondsFoundThisMatch = Mathf.Max(0, diamondsFoundThisMatch);
        MonstersDestroyedThisMatch = Mathf.Max(0, monstersDestroyedThisMatch);
        isInitialized = true;
        NotifyStatsChanged();
    }

    [PunRPC]
    private void SubmitInitialInventoryOnMaster(
        int diamonds,
        int potions,
        PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient || HasUnlimitedResources ||
            photonView.Owner == null || info.Sender == null ||
            info.Sender.ActorNumber != photonView.Owner.ActorNumber)
        {
            return;
        }

        EnsureInitialized();
        Diamonds = Mathf.Max(0, diamonds);
        Potions = Mathf.Max(0, potions);
        BroadcastStats();
    }

    [PunRPC]
    private void RequestFallRespawnOnMaster(PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient || photonView.Owner == null || info.Sender == null ||
            info.Sender.ActorNumber != photonView.Owner.ActorNumber)
        {
            return;
        }

        RespawnOnMaster(false);
    }

    [PunRPC]
    private void RequestUsePotionOnMaster(PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient || photonView.Owner == null || info.Sender == null ||
            info.Sender.ActorNumber != photonView.Owner.ActorNumber)
        {
            return;
        }

        TryUsePotionOnMaster();
    }

    [PunRPC]
    private void RequestGardenHealthRegenerationOnMaster(
        int amount,
        float intervalSeconds,
        PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient || photonView.Owner == null || info.Sender == null ||
            info.Sender.ActorNumber != photonView.Owner.ActorNumber)
        {
            return;
        }

        TryRestoreGardenHealthOnMaster(amount, intervalSeconds);
    }

    [PunRPC]
    private void RequestResetPersistentInventoryOnMaster(PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient || photonView.Owner == null || info.Sender == null ||
            info.Sender.ActorNumber != photonView.Owner.ActorNumber)
        {
            return;
        }

        ResetPersistentInventoryOnMaster();
    }

    private void TryUsePotionOnMaster()
    {
        EnsureInitialized();

        if (!PhotonNetwork.IsMasterClient || HasUnlimitedResources || Potions <= 0 ||
            Health >= StartingHealth)
        {
            return;
        }

        Potions--;
        Health = Mathf.Min(StartingHealth, Health + PotionHealthRestoreAmount);
        BroadcastStats();
    }

    private void TryRestoreGardenHealthOnMaster(int amount, float intervalSeconds)
    {
        EnsureInitialized();

        if (!PhotonNetwork.IsMasterClient || HasUnlimitedResources || amount <= 0 ||
            intervalSeconds <= 0f || Health >= StartingHealth)
        {
            return;
        }

        double currentNetworkTime = PhotonNetwork.Time;

        if (currentNetworkTime < nextGardenHealthRecoveryTime)
        {
            return;
        }

        nextGardenHealthRecoveryTime = currentNetworkTime + Mathf.Clamp(intervalSeconds, 0.1f, 3600f);
        Health = Mathf.Min(StartingHealth, Health + Mathf.Clamp(amount, 1, StartingHealth));
        BroadcastStats();
    }

    private void ResetPersistentInventoryOnMaster()
    {
        EnsureInitialized();

        if (!PhotonNetwork.IsMasterClient || HasUnlimitedResources)
        {
            return;
        }

        Diamonds = 0;
        Potions = 0;
        BroadcastStats();
    }

    private void RespawnOnMaster(bool restoreHealth)
    {
        if (!PhotonNetwork.IsMasterClient)
        {
            return;
        }

        EnsureInitialized();

        if (!HasUnlimitedResources)
        {
            if (restoreHealth)
            {
                Health = StartingHealth;
            }

            Diamonds = Mathf.Max(0, Diamonds - RespawnDiamondPenalty);
            BroadcastStats();
        }

        Vector3 respawnPosition = NetworkGameManager.Instance != null
            ? NetworkGameManager.Instance.GetRandomRespawnPosition(transform.position)
            : transform.position + (Vector3.up * 2f);

        photonView.RPC(nameof(ApplyRespawn), RpcTarget.All, respawnPosition);
    }

    [PunRPC]
    private void ApplyRespawn(Vector3 respawnPosition)
    {
        NetworkPlayerController controller = GetComponent<NetworkPlayerController>();

        if (controller != null)
        {
            controller.RespawnAt(respawnPosition);
        }
        else
        {
            transform.position = respawnPosition;
        }

        respawnRequested = false;
    }

    private void NotifyStatsChanged()
    {
        PersistLocalProgress();
        StatsChanged?.Invoke(this);
    }

    private void PersistLocalProgress()
    {
        if (!photonView.IsMine || HasUnlimitedResources)
        {
            return;
        }

        LocalPlayerProgress.SaveInventory(Diamonds, Potions);
        LocalPlayerProgress.AddCubesDestroyed(
            Mathf.Max(0, CubesDestroyedThisMatch - savedCubesDestroyedThisMatch));
        LocalPlayerProgress.AddDiamondsFound(
            Mathf.Max(0, DiamondsFoundThisMatch - savedDiamondsFoundThisMatch));
        LocalPlayerProgress.AddMonstersDestroyed(
            Mathf.Max(0, MonstersDestroyedThisMatch - savedMonstersDestroyedThisMatch));

        savedCubesDestroyedThisMatch = Mathf.Max(
            savedCubesDestroyedThisMatch,
            CubesDestroyedThisMatch);
        savedDiamondsFoundThisMatch = Mathf.Max(
            savedDiamondsFoundThisMatch,
            DiamondsFoundThisMatch);
        savedMonstersDestroyedThisMatch = Mathf.Max(
            savedMonstersDestroyedThisMatch,
            MonstersDestroyedThisMatch);
    }

    private void OnDestroy()
    {
        if (LocalPlayer == this)
        {
            LocalPlayer = null;
        }
    }
}