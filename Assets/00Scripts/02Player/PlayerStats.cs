using System;
using System.Collections;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(PhotonView))]
public sealed class PlayerStats : MonoBehaviourPunCallbacks
{
    public const int StartingHealth = 100;
    public const int StartingEnergy = 200;
    public const int RespawnCrystalPenalty = 10;
    public const int WaterHealthRestoreAmount = 10;
    public const float QuestionAnswerImmunityDurationSeconds = 2f;

    public static PlayerStats LocalPlayer { get; private set; }

    public event Action<PlayerStats> StatsChanged;

    public int Health { get; private set; }
    public int Energy { get; private set; }
    public int Crystals { get; private set; }
    public int Water { get; private set; }
    public int EarthDebris { get; private set; }
    public int CubesDestroyedThisMatch { get; private set; }
    public int CrystalsFoundThisMatch { get; private set; }
    public int MonstersDestroyedThisMatch { get; private set; }
    public bool IsAlive => !isRespawning && (HasUnlimitedResources || Health > 0);
    public bool HasUnlimitedResources =>
        photonView.Owner != null && photonView.Owner.IsMasterClient &&
        !QuestionRoundManager.IsAutomaticPresentationEnabled;

    private bool isInitialized;
    private bool respawnRequested;
    private bool isRespawning;
    private Coroutine respawnAfterDeathRoutine;
    private int savedCubesDestroyedThisMatch;
    private int savedCrystalsFoundThisMatch;
    private int savedMonstersDestroyedThisMatch;
    private double nextGardenHealthRecoveryTime;
    private double questionImmunityEndTime;
    private bool hasPendingQuestionAnswerImmunity;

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
                    Crystals,
                    Water);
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

    public void AddCrystalsOnMaster(int amount)
    {
        EnsureInitialized();

        if (!PhotonNetwork.IsMasterClient || amount <= 0 || HasUnlimitedResources)
        {
            return;
        }

        Crystals += amount;
        CrystalsFoundThisMatch += amount;
        BroadcastStats();
    }

    public void AddWaterOnMaster(int amount)
    {
        EnsureInitialized();

        if (!PhotonNetwork.IsMasterClient || amount <= 0 || HasUnlimitedResources)
        {
            return;
        }

        Water += amount;
        BroadcastStats();
    }

    public bool TrySpendEarthDebrisOnMaster(int amount)
    {
        EnsureInitialized();

        if (!PhotonNetwork.IsMasterClient || amount <= 0)
        {
            return false;
        }

        if (EarthDebris < amount)
        {
            return false;
        }

        EarthDebris -= amount;
        BroadcastStats();
        return true;
    }

    public void AddEarthDebrisOnMaster(int amount)
    {
        EnsureInitialized();

        if (!PhotonNetwork.IsMasterClient || amount <= 0)
        {
            return;
        }

        EarthDebris += amount;
        BroadcastStats();
    }

    public void ClearEarthDebrisOnMaster()
    {
        EnsureInitialized();

        if (!PhotonNetwork.IsMasterClient || EarthDebris == 0)
        {
            return;
        }

        EarthDebris = 0;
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

        if (!PhotonNetwork.IsMasterClient || !IsAlive || amount <= 0 || HasUnlimitedResources ||
            PhotonNetwork.Time < questionImmunityEndTime)
        {
            return;
        }

        Health = Mathf.Max(0, Health - amount);
        PlaySoundForOwnerOnMaster(AudioCue.WormGotHit);

        if (Health == 0)
        {
            BroadcastStats();
            BeginDeathSequenceOnMaster(true);
            return;
        }

        BroadcastStats();
        PlayHitAnimationOnMaster();
    }

    public void PlayDiggingAnimationOnMaster()
    {
        if (!PhotonNetwork.IsMasterClient || !IsAlive)
        {
            return;
        }

        NetworkPlayerController controller = GetComponent<NetworkPlayerController>();

        if (controller != null)
        {
            controller.PlayDiggingAnimationOnMaster();
        }
    }

    public void PlayAttackingAnimationOnMaster(float animationDuration)
    {
        if (!PhotonNetwork.IsMasterClient || !IsAlive)
        {
            return;
        }

        NetworkPlayerController controller = GetComponent<NetworkPlayerController>();

        if (controller != null)
        {
            controller.PlayAttackingAnimationOnMaster(animationDuration);
        }
    }

    public void PlaySoundForOwnerOnMaster(AudioCue cue)
    {
        if (!PhotonNetwork.IsMasterClient || cue == AudioCue.None)
        {
            return;
        }

        if (PhotonNetwork.InRoom)
        {
            photonView.RPC(nameof(PlaySoundForOwner), RpcTarget.All, (int)cue);
            return;
        }

        if (photonView.IsMine)
        {
            AudioManager.PlaySound(cue);
        }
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
            BeginDeathSequenceOnMaster(false);
            return;
        }

        photonView.RPC(nameof(RequestFallRespawnOnMaster), RpcTarget.MasterClient);
    }

    public void RequestUseWater()
    {
        if (!photonView.IsMine || !PhotonNetwork.InRoom || !IsAlive)
        {
            return;
        }

        if (PhotonNetwork.IsMasterClient)
        {
            TryUseWaterOnMaster();
            return;
        }

        photonView.RPC(nameof(RequestUseWaterOnMaster), RpcTarget.MasterClient);
    }

    public void RequestResourceGrantForTesting(int crystals, int water, int energy)
    {
        if (!photonView.IsMine || !PhotonNetwork.InRoom ||
            (crystals <= 0 && water <= 0 && energy <= 0))
        {
            return;
        }

        if (!AreResourceGrantShortcutsEnabled())
        {
            return;
        }

        if (PhotonNetwork.IsMasterClient)
        {
            GrantResourcesOnMaster(crystals, water, energy);
            return;
        }

        photonView.RPC(
            nameof(RequestResourceGrantForTestingOnMaster),
            RpcTarget.MasterClient,
            crystals,
            water,
            energy);
    }

    public void RecordQuestionAnsweredOnMaster()
    {
        if (!PhotonNetwork.IsMasterClient || HasUnlimitedResources)
        {
            return;
        }

        hasPendingQuestionAnswerImmunity = true;
    }

    public void RequestQuestionAnswerImmunity()
    {
        if (!photonView.IsMine || !PhotonNetwork.InRoom)
        {
            return;
        }

        if (PhotonNetwork.IsMasterClient)
        {
            ActivateQuestionAnswerImmunityOnMaster();
            return;
        }

        photonView.RPC(
            nameof(RequestQuestionAnswerImmunityOnMaster),
            RpcTarget.MasterClient);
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
        savedCrystalsFoundThisMatch = CrystalsFoundThisMatch;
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
        Crystals = savedProgress.Crystals;
        Water = savedProgress.Water;
        EarthDebris = 0;
        CubesDestroyedThisMatch = 0;
        CrystalsFoundThisMatch = 0;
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
            Crystals,
            Water,
            EarthDebris,
            CubesDestroyedThisMatch,
            CrystalsFoundThisMatch,
            MonstersDestroyedThisMatch);
    }

    [PunRPC]
    private void ApplyAuthoritativeStats(
        int health,
        int energy,
        int crystals,
        int water,
        int earthDebris,
        int cubesDestroyedThisMatch,
        int crystalsFoundThisMatch,
        int monstersDestroyedThisMatch)
    {
        if (HasUnlimitedResources)
        {
            return;
        }

        Health = Mathf.Max(0, health);
        Energy = Mathf.Max(0, energy);
        Crystals = Mathf.Max(0, crystals);
        Water = Mathf.Max(0, water);
        EarthDebris = Mathf.Max(0, earthDebris);
        CubesDestroyedThisMatch = Mathf.Max(0, cubesDestroyedThisMatch);
        CrystalsFoundThisMatch = Mathf.Max(0, crystalsFoundThisMatch);
        MonstersDestroyedThisMatch = Mathf.Max(0, monstersDestroyedThisMatch);
        isInitialized = true;
        NotifyStatsChanged();
    }

    [PunRPC]
    private void SubmitInitialInventoryOnMaster(
        int crystals,
        int water,
        PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient || HasUnlimitedResources ||
            photonView.Owner == null || info.Sender == null ||
            info.Sender.ActorNumber != photonView.Owner.ActorNumber)
        {
            return;
        }

        EnsureInitialized();
        Crystals = Mathf.Max(0, crystals);
        Water = Mathf.Max(0, water);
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

        BeginDeathSequenceOnMaster(false);
    }

    [PunRPC]
    private void RequestUseWaterOnMaster(PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient || photonView.Owner == null || info.Sender == null ||
            info.Sender.ActorNumber != photonView.Owner.ActorNumber)
        {
            return;
        }

        TryUseWaterOnMaster();
    }

    [PunRPC]
    private void RequestResourceGrantForTestingOnMaster(
        int crystals,
        int water,
        int energy,
        PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient || photonView.Owner == null || info.Sender == null ||
            info.Sender.ActorNumber != photonView.Owner.ActorNumber)
        {
            return;
        }

        if (!AreResourceGrantShortcutsEnabled())
        {
            return;
        }

        GrantResourcesOnMaster(crystals, water, energy);
    }

    [PunRPC]
    private void RequestQuestionAnswerImmunityOnMaster(PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient || photonView.Owner == null || info.Sender == null ||
            info.Sender.ActorNumber != photonView.Owner.ActorNumber)
        {
            return;
        }

        ActivateQuestionAnswerImmunityOnMaster();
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

    private void TryUseWaterOnMaster()
    {
        EnsureInitialized();

        if (!PhotonNetwork.IsMasterClient || HasUnlimitedResources || Water <= 0 ||
            Health >= StartingHealth)
        {
            return;
        }

        Water--;
        Health = Mathf.Min(StartingHealth, Health + WaterHealthRestoreAmount);
        BroadcastStats();
    }

    private void GrantResourcesOnMaster(int crystals, int water, int energy)
    {
        EnsureInitialized();

        if (!PhotonNetwork.IsMasterClient || (crystals <= 0 && water <= 0 && energy <= 0))
        {
            return;
        }

        Crystals += Mathf.Max(0, crystals);
        Water += Mathf.Max(0, water);
        Energy += Mathf.Max(0, energy);
        BroadcastStats();
    }

    private static bool AreResourceGrantShortcutsEnabled()
    {
        return ProceduralVoxelWorld.Instance != null &&
            ProceduralVoxelWorld.Instance.ResourceGrantShortcutsEnabled;
    }

    private void ActivateQuestionAnswerImmunityOnMaster()
    {
        if (!PhotonNetwork.IsMasterClient || HasUnlimitedResources ||
            !hasPendingQuestionAnswerImmunity)
        {
            return;
        }

        hasPendingQuestionAnswerImmunity = false;
        questionImmunityEndTime = Mathf.Max(
            (float)questionImmunityEndTime,
            (float)(PhotonNetwork.Time + QuestionAnswerImmunityDurationSeconds));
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

        Crystals = 0;
        Water = 0;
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

            Crystals = Mathf.Max(0, Crystals - RespawnCrystalPenalty);
            BroadcastStats();
        }

        Vector3 respawnPosition = NetworkGameManager.Instance != null
            ? NetworkGameManager.Instance.GetRandomRespawnPosition(transform.position)
            : transform.position + (Vector3.up * 2f);

        photonView.RPC(nameof(ApplyRespawn), RpcTarget.All, respawnPosition);
    }

    private void BeginDeathSequenceOnMaster(bool restoreHealth)
    {
        if (!PhotonNetwork.IsMasterClient || isRespawning)
        {
            return;
        }

        isRespawning = true;
        respawnRequested = true;
    PlaySoundForOwnerOnMaster(AudioCue.PlayerWormDie);
        photonView.RPC(nameof(ApplyDeathState), RpcTarget.All, true);

        NetworkPlayerController controller = GetComponent<NetworkPlayerController>();
        float deathAnimationDuration = controller != null
            ? controller.DeathAnimationDuration
            : 0.01f;

        if (respawnAfterDeathRoutine != null)
        {
            StopCoroutine(respawnAfterDeathRoutine);
        }

        respawnAfterDeathRoutine = StartCoroutine(
            RespawnAfterDeath(Mathf.Max(0.01f, deathAnimationDuration), restoreHealth));
    }

    private IEnumerator RespawnAfterDeath(float delay, bool restoreHealth)
    {
        yield return new WaitForSeconds(delay);
        respawnAfterDeathRoutine = null;

        if (PhotonNetwork.IsMasterClient && isRespawning)
        {
            RespawnOnMaster(restoreHealth);
        }
    }

    private void PlayHitAnimationOnMaster()
    {
        NetworkPlayerController controller = GetComponent<NetworkPlayerController>();

        if (controller != null)
        {
            controller.PlayHitAnimationOnMaster();
        }
    }

    [PunRPC]
    private void ApplyDeathState(bool isDead)
    {
        isRespawning = isDead;
        NetworkPlayerController controller = GetComponent<NetworkPlayerController>();

        if (controller != null)
        {
            controller.SetDeadAnimation(isDead);
        }

        NotifyStatsChanged();
    }

    [PunRPC]
    private void ApplyRespawn(Vector3 respawnPosition)
    {
        isRespawning = false;
        respawnAfterDeathRoutine = null;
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

        if (photonView.IsMine)
        {
            AudioManager.PlaySound(AudioCue.PlayerWormRespawned);
        }

        NotifyStatsChanged();
    }

    [PunRPC]
    private void PlaySoundForOwner(int cueValue)
    {
        if (photonView.IsMine)
        {
            AudioManager.PlaySound((AudioCue)cueValue);
        }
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

        LocalPlayerProgress.SaveInventory(Crystals, Water);
        LocalPlayerProgress.AddCubesDestroyed(
            Mathf.Max(0, CubesDestroyedThisMatch - savedCubesDestroyedThisMatch));
        LocalPlayerProgress.AddCrystalsFound(
            Mathf.Max(0, CrystalsFoundThisMatch - savedCrystalsFoundThisMatch));
        LocalPlayerProgress.AddMonstersDestroyed(
            Mathf.Max(0, MonstersDestroyedThisMatch - savedMonstersDestroyedThisMatch));

        savedCubesDestroyedThisMatch = Mathf.Max(
            savedCubesDestroyedThisMatch,
            CubesDestroyedThisMatch);
        savedCrystalsFoundThisMatch = Mathf.Max(
            savedCrystalsFoundThisMatch,
            CrystalsFoundThisMatch);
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