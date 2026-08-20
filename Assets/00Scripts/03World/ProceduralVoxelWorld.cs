using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.Serialization;
using EventData = ExitGames.Client.Photon.EventData;
using Hashtable = ExitGames.Client.Photon.Hashtable;
using SendOptions = ExitGames.Client.Photon.SendOptions;

public enum VoxelContent : byte
{
    Plain = 0,
    Monster = 1,
    Water = 2,
    Crystals = 3,
    MagicOrb = 4,
    EarthDebris = 5,
    Energy = 6
}

public static class GameplayEventCodes
{
    public const byte DestroyVoxelRequest = 101;
    public const byte VoxelDestroyed = 102;
    public const byte SpawnReward = 103;
    public const byte CollectRewardRequest = 104;
    public const byte RewardCollected = 105;
    public const byte SpawnMonster = 106;
    public const byte MonsterState = 107;
    public const byte QuestionBankRequest = 108;
    public const byte QuestionBankChunk = 109;
    public const byte PresentQuestion = 110;
    public const byte SubmitQuestionAnswer = 111;
    public const byte QuestionAnswerResult = 112;
    public const byte MatchFinished = 113;
    public const byte RequestDeveloperMagicOrbAtOrigin = 114;
    public const byte FireEarthDebrisRequest = 115;
    public const byte SpawnEarthDebrisProjectile = 116;
    public const byte RemoveEarthDebrisProjectile = 117;
    public const byte MonsterDestroyed = 118;
    public const byte PlayWorldSound = 119;
    public const byte QuestionPresentationFinished = 120;
}

public sealed class ProceduralVoxelWorld : MonoBehaviourPunCallbacks, IOnEventCallback
{
    public const string WorldSeedPropertyKey = "WorldSeed";
    public const string WorldSizePropertyKey = "WorldSize";

    private const int VoxelDestructionEnergyCost = 20;
    private const int MinimumWorldSize = 8;
    private const int MaximumWorldSize = 20;
    private const int PlayerCountAtMaximumWorldSize = 20;
    private const float SurfacePointBias = 0.01f;
    private const int MagicOrbRegionSize = 5;
    private const int MagicOrbSeedSalt = 417;
    private const int DeveloperMagicOrbRewardId = -1;
    private const int EnergyRewardAmount = 20;

    public static ProceduralVoxelWorld Instance { get; private set; }

    [Header("World Shape")]
    [SerializeField] private int worldSize = MinimumWorldSize;
    [SerializeField] private int chunkSize = 10;
    [SerializeField] private Vector3 worldOrigin = new Vector3(-25f, 0f, -25f);
    [SerializeField] private GameObject earthCubePrefab;

    [Header("Prefabs & Effects")]
    [SerializeField] private GameObject monsterPrefab;
    [SerializeField] private GameObject[] enemyPrefabs;
    [SerializeField, FormerlySerializedAs("potionPrefab")] private GameObject waterPrefab;
    [SerializeField, FormerlySerializedAs("diamondPrefab")] private GameObject crystalPrefab;
    [SerializeField] private GameObject magicOrbPrefab;
    [SerializeField] private GameObject earthDebrisPrefab;
    [SerializeField] private GameObject energyPrefab;
    [SerializeField] private GameObject earthDebrisWaterParticleEffectPrefab;
    [SerializeField] private GameObject earthDestroyParticleEffectPrefab;
    [SerializeField] private float earthDestroyEffectFallbackLifetime = 4f;

    [Header("Cube Contents")]
    [SerializeField, Range(0, 100)] private int monsterChancePercent = 2;
    [SerializeField, Range(0, 100), FormerlySerializedAs("potionChancePercent")]
    private int waterChancePercent = 3;
    [SerializeField, Range(0, 100), FormerlySerializedAs("diamondChancePercent")]
    private int crystalChancePercent = 10;

    [Header("Interaction")]
    [SerializeField] private float maximumDestroyDistance = 5f;
    [SerializeField] private float pickupDistance = 2f;
    [SerializeField] private float pickupMagnetDistance = 3f;
    [SerializeField] private float pickupMagnetMoveSpeed = 11f;
    [SerializeField] private float spawnHeightAboveGround = 2.5f;

    [Header("Energy Drops")]
    [SerializeField, Min(0.1f)] private float minimumEnergySpawnInterval = 12f;
    [SerializeField, Min(0.1f)] private float maximumEnergySpawnInterval = 20f;
    [SerializeField, Min(0.1f)] private float energyFallHeight = 12f;
    [SerializeField, Min(0.1f)] private float energyFallSpeed = 8f;
    [SerializeField, Min(0f)] private float energyLandingHeightAboveGround = 0.55f;

    [Header("Earth Debris")]
    [SerializeField, Min(1)] private int earthDebrisPerDestroyedVoxel = 10;
    [SerializeField, Min(1)] private int earthDebrisCostPerShot = 5;
    [SerializeField, Min(1)] private int earthDebrisDamage = 20;
    [SerializeField, Min(0.01f)] private float earthDebrisShotCooldown = 0.35f;
    [SerializeField, Min(0.1f)] private float earthDebrisProjectileSpeed = 20f;
    [SerializeField, Min(0.1f)] private float earthDebrisProjectileLifetime = 3f;
    [SerializeField, Min(0.1f)] private float maximumEarthDebrisShotOriginDistance = 3f;
    [SerializeField, Min(0f)] private float earthDebrisWaterParticleEffectForwardOffset = 0.25f;
    [SerializeField] private Vector3 earthDebrisWaterParticleEffectLocalRotationOffset;
    [SerializeField] private GameObject earthDebrisTrailParticleEffectPrefab;

    [Header("Spider Surface Navigation")]
    [SerializeField, FormerlySerializedAs("navMeshRebuildDelay"), Min(0f)]
    private float surfaceGraphRebuildDelay = 0.2f;

    [Header("Fallback Enemy Settings")]
    [SerializeField] private float monsterMoveSpeed = 2f;
    [SerializeField] private float monsterAttackDistance = 1.25f;
    [SerializeField] private float monsterAttackInterval = 1f;
    [SerializeField] private int monsterDamage = 10;

    [Header("Developer Shortcuts")]
    [SerializeField] private bool enableResetSavedProgressShortcut;
    [SerializeField] private bool enableMagicOrbAtOriginShortcut;

    public int WorldSize => worldSize;
    public int VoxelDestructionCost => VoxelDestructionEnergyCost;
    public float PickupDistance => pickupDistance;
    public float PickupMagnetDistance => pickupMagnetDistance;
    public float PickupMagnetMoveSpeed => pickupMagnetMoveSpeed;
    public float EnergyFallHeight => energyFallHeight;
    public float EnergyFallSpeed => energyFallSpeed;
    public int EarthDebrisDamage => earthDebrisDamage;
    public float EarthDebrisProjectileSpeed => earthDebrisProjectileSpeed;
    public float EarthDebrisProjectileLifetime => earthDebrisProjectileLifetime;
    public int SpiderSurfaceNavigationVersion => surfaceNavigationVersion;
    public float MonsterMoveSpeed => monsterMoveSpeed;
    public float MonsterAttackDistance => monsterAttackDistance;
    public float MonsterAttackInterval => monsterAttackInterval;
    public int MonsterDamage => monsterDamage;
    public bool IsGenerated { get; private set; }
    public bool ResourceGrantShortcutsEnabled => resourceGrantShortcutsEnabled;

    public bool TryGetMagicOrbGuidePosition(out Vector3 position)
    {
        position = default;

        if (!IsGenerated || isMatchFinished)
        {
            return false;
        }

        foreach (RewardState reward in rewards.Values)
        {
            if (reward.Content == VoxelContent.MagicOrb)
            {
                position = reward.Position;
                return true;
            }
        }

        if (!hasMagicOrbVoxel)
        {
            return false;
        }

        position = GetVoxelCenter(magicOrbVoxelPosition);
        return true;
    }

    private GameObject[] earthVoxelObjects;
    private readonly HashSet<int> destroyedVoxelIds = new HashSet<int>();
    private readonly Dictionary<int, RewardState> rewards = new Dictionary<int, RewardState>();
    private readonly Dictionary<int, WorldRewardPickup> rewardObjects = new Dictionary<int, WorldRewardPickup>();
    private readonly Dictionary<int, WorldMonster> monsters = new Dictionary<int, WorldMonster>();
    private readonly Dictionary<int, EarthDebrisProjectile> earthDebrisProjectiles =
        new Dictionary<int, EarthDebrisProjectile>();
    private readonly Dictionary<int, double> nextEarthDebrisShotTimeByActor =
        new Dictionary<int, double>();

    private Coroutine generationRoutine;
    private Coroutine surfaceGraphRebuildRoutine;
    private Coroutine energySpawnRoutine;
    private VoxelSurfaceNavigator surfaceNavigator;
    private int worldSeed;
    private int generatedWorldSize;
    private int nextDynamicRewardId;
    private int nextEarthDebrisProjectileId;
    private bool hasWorldSeed;
    private Vector3Int magicOrbVoxelPosition;
    private bool hasMagicOrbVoxel;
    private bool isMatchFinished;

    public bool IsMatchFinished => isMatchFinished;
    private bool isSpiderSurfaceNavigationReady;
    private int surfaceNavigationVersion;
    private bool resourceGrantShortcutsEnabled;

    private struct RewardState
    {
        public VoxelContent Content;
        public int Amount;
        public Vector3 Position;
        public int FinderActorNumber;
        public bool IsPublic;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        surfaceNavigator = new VoxelSurfaceNavigator();
        ApplyWorldSize(worldSize);
    }

    private void Start()
    {
        InitializeForCurrentRoom();
    }

    public void SetResourceGrantShortcutsEnabled(bool isEnabled)
    {
        resourceGrantShortcutsEnabled = isEnabled;
    }

    private void Update()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (enableResetSavedProgressShortcut && Input.GetKeyDown(KeyCode.R))
        {
            ResetSavedProgressForTesting();
        }

        if (enableMagicOrbAtOriginShortcut &&
            (Input.GetKeyDown(KeyCode.Alpha0) || Input.GetKeyDown(KeyCode.Keypad0)))
        {
            RequestMagicOrbAtWorldOrigin();
        }
#endif

        if (resourceGrantShortcutsEnabled && Input.GetKeyDown(KeyCode.N))
        {
            PlayerStats.LocalPlayer?.RequestResourceGrantForTesting(100, 0, 0);
        }

        if (resourceGrantShortcutsEnabled && Input.GetKeyDown(KeyCode.M))
        {
            PlayerStats.LocalPlayer?.RequestResourceGrantForTesting(0, 10, 0);
        }

        if (resourceGrantShortcutsEnabled && Input.GetKeyDown(KeyCode.B))
        {
            PlayerStats.LocalPlayer?.RequestResourceGrantForTesting(0, 0, 500);
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        if (newMasterClient.IsLocal)
        {
            EnsureWorldConfiguration();
            RequestSurfaceGraphRebuild();
            StartEnergySpawnRoutine();
        }
    }

    public override void OnRoomPropertiesUpdate(Hashtable propertiesThatChanged)
    {
        if (!propertiesThatChanged.ContainsKey(WorldSeedPropertyKey) &&
            !propertiesThatChanged.ContainsKey(WorldSizePropertyKey))
        {
            return;
        }

        TryBeginGenerationFromRoomProperties();
    }

    public void InitializeForCurrentRoom()
    {
        if (!PhotonNetwork.InRoom)
        {
            return;
        }

        EnsureWorldConfiguration();
        TryBeginGenerationFromRoomProperties();
    }

    public void RequestDestroyVoxel(Vector3Int voxelPosition)
    {
        if (isMatchFinished || !IsGenerated || !IsVoxelPresent(voxelPosition))
        {
            return;
        }

        if (PhotonNetwork.IsMasterClient)
        {
            TryDestroyVoxelOnMaster(PhotonNetwork.LocalPlayer.ActorNumber, voxelPosition);
            return;
        }

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.DestroyVoxelRequest,
            new object[] { voxelPosition.x, voxelPosition.y, voxelPosition.z },
            new RaiseEventOptions { Receivers = ReceiverGroup.MasterClient },
            SendOptions.SendReliable);
    }

    public bool TryGetVoxelFromHit(RaycastHit hit, out Vector3Int voxelPosition)
    {
        voxelPosition = default;

        if (hit.collider == null)
        {
            return false;
        }

        EarthVoxel earthVoxel = hit.collider.GetComponentInParent<EarthVoxel>();

        if (earthVoxel == null)
        {
            return false;
        }

        voxelPosition = earthVoxel.VoxelPosition;
        return IsVoxelPresent(voxelPosition);
    }

    public Vector3 GetVoxelCenter(Vector3Int voxelPosition)
    {
        return transform.TransformPoint((Vector3)voxelPosition + (Vector3.one * 0.5f));
    }

    public Vector3 GetSafeSpawnPosition(Vector3 suggestedPosition)
    {
        return GetSpawnPositionAboveGround(suggestedPosition, spawnHeightAboveGround);
    }

    private Vector3 GetSpawnPositionAboveGround(
        Vector3 suggestedPosition,
        float heightAboveGround)
    {
        Vector3 localPosition = transform.InverseTransformPoint(suggestedPosition);
        localPosition.x = Mathf.Clamp(localPosition.x, 0.5f, worldSize - 0.5f);
        localPosition.z = Mathf.Clamp(localPosition.z, 0.5f, worldSize - 0.5f);

        Physics.SyncTransforms();

        // Spawn above the targeted column and raycast down to find the topmost earth voxel.
        Vector3 rayOrigin = transform.TransformPoint(
            new Vector3(localPosition.x, worldSize + 4f, localPosition.z));

        if (Physics.Raycast(
            rayOrigin,
            Vector3.down,
            out RaycastHit hit,
            worldSize + 16f,
            ~0,
            QueryTriggerInteraction.Ignore) &&
            hit.collider != null &&
            hit.collider.GetComponentInParent<EarthVoxel>() != null)
        {
            return hit.point + (Vector3.up * heightAboveGround);
        }

        // Fallback when no voxel is hit: stay close to the expected surface
        // so the controller does not tunnel through colliders after a long fall.
        localPosition.y = (worldSize - 0.5f) + heightAboveGround;
        return transform.TransformPoint(localPosition);
    }

    public VoxelContent GetVoxelContent(Vector3Int voxelPosition)
    {
        if (hasMagicOrbVoxel && voxelPosition == magicOrbVoxelPosition)
        {
            return VoxelContent.MagicOrb;
        }

        int contentRoll = GetDeterministicValue(voxelPosition, 0) % 100;

        if (contentRoll < monsterChancePercent)
        {
            return VoxelContent.Monster;
        }

        if (contentRoll < monsterChancePercent + waterChancePercent)
        {
            return VoxelContent.Water;
        }

        if (contentRoll < monsterChancePercent + waterChancePercent + crystalChancePercent)
        {
            return VoxelContent.Crystals;
        }

        return VoxelContent.Plain;
    }

    public void RequestCollectReward(int rewardId)
    {
        if (isMatchFinished)
        {
            return;
        }

        if (PhotonNetwork.IsMasterClient)
        {
            TryCollectRewardOnMaster(PhotonNetwork.LocalPlayer.ActorNumber, rewardId);
            return;
        }

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.CollectRewardRequest,
            rewardId,
            new RaiseEventOptions { Receivers = ReceiverGroup.MasterClient },
            SendOptions.SendReliable);
    }

    public void RequestFireEarthDebris(Vector3 origin, Vector3 direction)
    {
        if (isMatchFinished || !IsGenerated || direction.sqrMagnitude <= Mathf.Epsilon ||
            PhotonNetwork.LocalPlayer == null)
        {
            return;
        }

        if (PhotonNetwork.IsMasterClient)
        {
            TryFireEarthDebrisOnMaster(PhotonNetwork.LocalPlayer.ActorNumber, origin, direction);
            return;
        }

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.FireEarthDebrisRequest,
            new object[] { origin, direction.normalized },
            new RaiseEventOptions { Receivers = ReceiverGroup.MasterClient },
            SendOptions.SendReliable);
    }

    public void PlayWorldSoundOnMaster(AudioCue cue)
    {
        if (!PhotonNetwork.IsMasterClient || cue == AudioCue.None)
        {
            return;
        }

        AudioManager.PlaySound(cue);

        if (PhotonNetwork.InRoom)
        {
            PhotonNetwork.RaiseEvent(
                GameplayEventCodes.PlayWorldSound,
                (int)cue,
                new RaiseEventOptions { Receivers = ReceiverGroup.Others },
                SendOptions.SendReliable);
        }
    }

    public void SendMonsterState(
        int monsterId,
        Vector3 position,
        int currentHealth,
        bool isRunning,
        int attackSequence,
        int hitSequence,
        Vector3 surfaceNormal,
        bool reliable = false)
    {
        if (!PhotonNetwork.IsMasterClient)
        {
            return;
        }

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.MonsterState,
            new object[]
            {
                monsterId,
                position,
                currentHealth,
                isRunning,
                attackSequence,
                hitSequence,
                surfaceNormal
            },
            new RaiseEventOptions { Receivers = ReceiverGroup.Others },
            reliable ? SendOptions.SendReliable : SendOptions.SendUnreliable);
    }

    public bool TryBuildSpiderSurfacePath(
        Vector3 startPosition,
        Vector3 targetPosition,
        int preferredStartFaceId,
        float surfaceOffset,
        List<SpiderSurfaceWaypoint> waypoints,
        out int resolvedStartFaceId,
        out SpiderSurfaceWaypoint targetSurface)
    {
        resolvedStartFaceId = -1;
        targetSurface = default;

        if (!isSpiderSurfaceNavigationReady || surfaceNavigator == null)
        {
            return false;
        }

        int targetFaceId = TryGetPlayerStandingFaceId(targetPosition, out int standingFaceId)
            ? standingFaceId
            : -1;

        return surfaceNavigator.TryBuildPath(
            startPosition,
            targetPosition,
            preferredStartFaceId,
            targetFaceId,
            surfaceOffset,
            waypoints,
            out resolvedStartFaceId,
            out targetSurface);
    }

    public bool TryGetSpiderSurfaceWaypoint(
        Vector3 position,
        float surfaceOffset,
        out SpiderSurfaceWaypoint surfaceWaypoint)
    {
        surfaceWaypoint = default;

        return isSpiderSurfaceNavigationReady && surfaceNavigator != null &&
            surfaceNavigator.TryGetClosestFace(position, out int faceId) &&
            surfaceNavigator.TryGetWaypoint(faceId, surfaceOffset, out surfaceWaypoint);
    }

    public bool TryGetSpiderPlayerSurfaceWaypoint(
        Vector3 playerPosition,
        float surfaceOffset,
        out SpiderSurfaceWaypoint playerSurface)
    {
        playerSurface = default;

        return isSpiderSurfaceNavigationReady && surfaceNavigator != null &&
            TryGetPlayerStandingFaceId(playerPosition, out int standingFaceId) &&
            surfaceNavigator.TryGetWaypoint(standingFaceId, surfaceOffset, out playerSurface);
    }

    public bool TryGetSpiderJumpLanding(
        Vector3 playerPosition,
        float surfaceOffset,
        out SpiderSurfaceWaypoint landingSurface)
    {
        landingSurface = default;

        return TryGetSpiderPlayerSurfaceWaypoint(
                playerPosition,
                surfaceOffset,
                out landingSurface) &&
            landingSurface.SurfaceNormal.y > 0.99f;
    }

    public bool IsSpiderJumpArcClear(
        Vector3 startPosition,
        Vector3 landingPosition,
        float arcHeight,
        float clearanceRadius)
    {
        float travelDistance = Vector3.Distance(startPosition, landingPosition);
        int sampleCount = Mathf.Clamp(Mathf.CeilToInt(travelDistance / 0.2f), 8, 48);
        float radius = Mathf.Max(0.01f, clearanceRadius);

        for (int sampleIndex = 1; sampleIndex < sampleCount; sampleIndex++)
        {
            float progress = (float)sampleIndex / sampleCount;
            Vector3 samplePosition = Vector3.Lerp(startPosition, landingPosition, progress) +
                (Vector3.up * (4f * Mathf.Max(0f, arcHeight) * progress * (1f - progress)));

            foreach (Collider collider in Physics.OverlapSphere(
                         samplePosition,
                         radius,
                         ~0,
                         QueryTriggerInteraction.Ignore))
            {
                if (collider != null && collider.GetComponentInParent<EarthVoxel>() != null)
                {
                    return false;
                }
            }
        }

        return true;
    }

    public bool IsVoxelPresent(Vector3Int voxelPosition)
    {
        return IsInBounds(voxelPosition) && !destroyedVoxelIds.Contains(GetVoxelId(voxelPosition));
    }

    public void OnEvent(EventData photonEvent)
    {
        switch (photonEvent.Code)
        {
            case GameplayEventCodes.DestroyVoxelRequest:
                HandleDestroyVoxelRequest(photonEvent);
                break;
            case GameplayEventCodes.VoxelDestroyed:
                ApplyDestroyedVoxel(GetVoxelPosition(photonEvent.CustomData));
                break;
            case GameplayEventCodes.SpawnReward:
                HandleSpawnReward(photonEvent.CustomData);
                break;
            case GameplayEventCodes.CollectRewardRequest:
                HandleCollectRewardRequest(photonEvent);
                break;
            case GameplayEventCodes.RewardCollected:
                RemoveReward((int)photonEvent.CustomData);
                break;
            case GameplayEventCodes.SpawnMonster:
                HandleSpawnMonster(photonEvent.CustomData);
                break;
            case GameplayEventCodes.MonsterState:
                HandleMonsterState(photonEvent.CustomData);
                break;
            case GameplayEventCodes.FireEarthDebrisRequest:
                HandleFireEarthDebrisRequest(photonEvent);
                break;
            case GameplayEventCodes.SpawnEarthDebrisProjectile:
                HandleSpawnEarthDebrisProjectile(photonEvent.CustomData);
                break;
            case GameplayEventCodes.RemoveEarthDebrisProjectile:
                RemoveEarthDebrisProjectile((int)photonEvent.CustomData);
                break;
            case GameplayEventCodes.MonsterDestroyed:
                HandleMonsterDestroyed(photonEvent.CustomData);
                break;
            case GameplayEventCodes.PlayWorldSound:
                if (photonEvent.CustomData is int cueValue)
                {
                    AudioManager.PlaySound((AudioCue)cueValue);
                }

                break;
            case GameplayEventCodes.MatchFinished:
                HandleMatchFinished(photonEvent.CustomData);
                break;
            case GameplayEventCodes.RequestDeveloperMagicOrbAtOrigin:
                HandleDeveloperMagicOrbRequest();
                break;
        }
    }

    private void EnsureWorldConfiguration()
    {
        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient)
        {
            return;
        }

        Hashtable roomProperties = PhotonNetwork.CurrentRoom.CustomProperties;
        bool hasSeed = roomProperties.TryGetValue(WorldSeedPropertyKey, out object seedValue);
        bool hasSize = roomProperties.TryGetValue(WorldSizePropertyKey, out object sizeValue);

        if (hasSeed && hasSize)
        {
            return;
        }

        int seed = hasSeed ? (int)seedValue : Random.Range(1, int.MaxValue);
        int size = hasSize
            ? Mathf.Clamp((int)sizeValue, MinimumWorldSize, MaximumWorldSize)
            : CalculateWorldSizeForPlayerCount(PhotonNetwork.CurrentRoom.PlayerCount);
        PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable
        {
            { WorldSeedPropertyKey, seed },
            { WorldSizePropertyKey, size }
        });
        ApplyWorldSize(size);
        BeginGeneration(seed);
    }

    private void TryBeginGenerationFromRoomProperties()
    {
        if (!PhotonNetwork.InRoom ||
            !PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(
                WorldSeedPropertyKey,
                out object seedValue) ||
            !PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(
                WorldSizePropertyKey,
                out object sizeValue))
        {
            return;
        }

        ApplyWorldSize((int)sizeValue);
        BeginGeneration((int)seedValue);
    }

    private void ApplyWorldSize(int requestedWorldSize)
    {
        worldSize = Mathf.Clamp(requestedWorldSize, MinimumWorldSize, MaximumWorldSize);
        chunkSize = Mathf.Clamp(chunkSize, 1, worldSize);
        worldOrigin = new Vector3(-worldSize * 0.5f, worldOrigin.y, -worldSize * 0.5f);
        transform.position = worldOrigin;
    }

    private void RequestSurfaceGraphRebuild()
    {
        if (!PhotonNetwork.IsMasterClient || !IsGenerated || surfaceGraphRebuildRoutine != null)
        {
            return;
        }

        isSpiderSurfaceNavigationReady = false;
        surfaceNavigator?.Clear();
        surfaceNavigationVersion = surfaceNavigator != null ? surfaceNavigator.Version : 0;
        surfaceGraphRebuildRoutine = StartCoroutine(RebuildSpiderSurfaceGraph());
    }

    private IEnumerator RebuildSpiderSurfaceGraph()
    {
        yield return new WaitForEndOfFrame();

        if (surfaceGraphRebuildDelay > 0f)
        {
            yield return new WaitForSeconds(surfaceGraphRebuildDelay);
        }

        surfaceGraphRebuildRoutine = null;

        if (!PhotonNetwork.IsMasterClient || !IsGenerated)
        {
            yield break;
        }

        Physics.SyncTransforms();
        surfaceNavigator ??= new VoxelSurfaceNavigator();
        surfaceNavigator.Rebuild(worldSize, transform, IsVoxelPresent);
        isSpiderSurfaceNavigationReady = surfaceNavigator.IsReady;
        surfaceNavigationVersion = surfaceNavigator.Version;
    }

    private void ResetSessionEarthDebrisOnMaster()
    {
        if (!PhotonNetwork.IsMasterClient)
        {
            return;
        }

        foreach (PlayerStats playerStats in FindObjectsByType<PlayerStats>(FindObjectsSortMode.None))
        {
            playerStats.ClearEarthDebrisOnMaster();
        }
    }

    private static int CalculateWorldSizeForPlayerCount(int playerCount)
    {
        int cappedPlayerCount = Mathf.Clamp(playerCount, 1, PlayerCountAtMaximumWorldSize);
        float progress = (cappedPlayerCount - 1f) /
            (PlayerCountAtMaximumWorldSize - 1f);
        return Mathf.Clamp(
            Mathf.CeilToInt(Mathf.Lerp(MinimumWorldSize, MaximumWorldSize, progress)),
            MinimumWorldSize,
            MaximumWorldSize);
    }

    private void BeginGeneration(int seed)
    {
        if (hasWorldSeed && worldSeed == seed && generatedWorldSize == worldSize &&
            (IsGenerated || generationRoutine != null))
        {
            return;
        }

        if (generationRoutine != null)
        {
            StopCoroutine(generationRoutine);
        }

        ClearWorld();
        worldSeed = seed;
        generatedWorldSize = worldSize;
        hasWorldSeed = true;
        SelectMagicOrbVoxel();
        generationRoutine = StartCoroutine(GenerateWorld());
    }

    private IEnumerator GenerateWorld()
    {
        int voxelsBuiltThisFrame = 0;
        int maxVoxelCount = worldSize * worldSize * worldSize;

        earthVoxelObjects = new GameObject[maxVoxelCount];

        for (int x = 0; x < worldSize; x++)
        {
            for (int y = 0; y < worldSize; y++)
            {
                for (int z = 0; z < worldSize; z++)
                {
                    Vector3Int voxelPosition = new Vector3Int(x, y, z);
                    CreateEarthVoxel(voxelPosition);
                    voxelsBuiltThisFrame++;

                    if (voxelsBuiltThisFrame >= 256)
                    {
                        voxelsBuiltThisFrame = 0;
                        yield return null;
                    }
                }
            }
        }

        IsGenerated = true;
        generationRoutine = null;
        ResetSessionEarthDebrisOnMaster();
        RequestSurfaceGraphRebuild();
        StartEnergySpawnRoutine();
    }

    private void StartEnergySpawnRoutine()
    {
        if (!PhotonNetwork.IsMasterClient || !IsGenerated || isMatchFinished ||
            energySpawnRoutine != null)
        {
            return;
        }

        energySpawnRoutine = StartCoroutine(SpawnEnergyRoutine());
    }

    private IEnumerator SpawnEnergyRoutine()
    {
        while (PhotonNetwork.IsMasterClient && IsGenerated && !isMatchFinished)
        {
            float minimumInterval = Mathf.Min(
                minimumEnergySpawnInterval,
                maximumEnergySpawnInterval);
            float maximumInterval = Mathf.Max(
                minimumEnergySpawnInterval,
                maximumEnergySpawnInterval);

            yield return new WaitForSeconds(Random.Range(minimumInterval, maximumInterval));

            if (!PhotonNetwork.IsMasterClient || !IsGenerated || isMatchFinished)
            {
                continue;
            }

            SpawnEnergyOnMaster();
        }

        energySpawnRoutine = null;
    }

    private void SpawnEnergyOnMaster()
    {
        if (!PhotonNetwork.IsMasterClient || !IsGenerated || isMatchFinished)
        {
            return;
        }

        float minimumCoordinate = 0.5f;
        float maximumCoordinate = worldSize - 0.5f;
        Vector3 suggestedPosition = transform.TransformPoint(new Vector3(
            Random.Range(minimumCoordinate, maximumCoordinate),
            0f,
            Random.Range(minimumCoordinate, maximumCoordinate)));

        SpawnReward(
            GetNextDynamicRewardId(),
            VoxelContent.Energy,
            EnergyRewardAmount,
            GetSpawnPositionAboveGround(suggestedPosition, energyLandingHeightAboveGround),
            0,
            true);
    }

    private void CreateEarthVoxel(Vector3Int voxelPosition)
    {
        GameObject voxelObject;

        if (earthCubePrefab != null)
        {
            voxelObject = Instantiate(earthCubePrefab, transform);
        }
        else
        {
            voxelObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            voxelObject.transform.SetParent(transform, false);
        }

        voxelObject.name = $"EarthVoxel_{voxelPosition.x}_{voxelPosition.y}_{voxelPosition.z}";
        voxelObject.layer = gameObject.layer;
        voxelObject.transform.localPosition = (Vector3)voxelPosition + (Vector3.one * 0.5f);
        voxelObject.transform.localRotation = Quaternion.identity;
        voxelObject.transform.localScale = Vector3.one;

        if (voxelObject.GetComponent<Collider>() == null)
        {
            voxelObject.AddComponent<BoxCollider>();
        }

        EarthVoxel earthVoxel = voxelObject.GetComponent<EarthVoxel>();

        if (earthVoxel == null)
        {
            earthVoxel = voxelObject.AddComponent<EarthVoxel>();
        }

        earthVoxel.Initialize(voxelPosition);
        earthVoxelObjects[GetVoxelId(voxelPosition)] = voxelObject;
    }

    private void TryDestroyVoxelOnMaster(int actorNumber, Vector3Int voxelPosition)
    {
        if (!PhotonNetwork.IsMasterClient || !IsVoxelPresent(voxelPosition))
        {
            return;
        }

        PlayerStats playerStats = PlayerStats.FindForActorNumber(actorNumber);

        if (playerStats == null || !playerStats.IsAlive)
        {
            return;
        }

        if (Vector3.Distance(playerStats.transform.position, GetVoxelCenter(voxelPosition)) > maximumDestroyDistance)
        {
            return;
        }

        if (!playerStats.TrySpendEnergyOnMaster(VoxelDestructionEnergyCost))
        {
            return;
        }

        ApplyDestroyedVoxel(voxelPosition);
        playerStats.RecordCubeDestroyedOnMaster();
        playerStats.PlayDiggingAnimationOnMaster();
        playerStats.PlaySoundForOwnerOnMaster(AudioCue.WormDigging);

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.VoxelDestroyed,
            new object[] { voxelPosition.x, voxelPosition.y, voxelPosition.z },
            new RaiseEventOptions { Receivers = ReceiverGroup.Others },
            SendOptions.SendReliable);

        SpawnVoxelContent(
            voxelPosition,
            actorNumber,
            playerStats.HasUnlimitedResources);
    }

    private void ApplyDestroyedVoxel(Vector3Int voxelPosition)
    {
        if (!IsInBounds(voxelPosition) || !destroyedVoxelIds.Add(GetVoxelId(voxelPosition)))
        {
            return;
        }

        DestroyEarthVoxel(voxelPosition);
        SpawnEarthDestroyEffect(GetVoxelCenter(voxelPosition));
        RequestSurfaceGraphRebuild();
    }

    private void SpawnVoxelContent(
        Vector3Int voxelPosition,
        int finderActorNumber,
        bool isPublicReward)
    {
        VoxelContent content = GetVoxelContent(voxelPosition);

        SpawnReward(
            GetEarthDebrisRewardId(voxelPosition),
            VoxelContent.EarthDebris,
            earthDebrisPerDestroyedVoxel,
            GetVoxelCenter(voxelPosition),
            finderActorNumber,
            isPublicReward);

        switch (content)
        {
            case VoxelContent.Monster:
                SpawnMonster(
                    GetVoxelId(voxelPosition),
                    GetVoxelCenter(voxelPosition),
                    finderActorNumber);
                break;
            case VoxelContent.Water:
                SpawnReward(
                    GetVoxelId(voxelPosition),
                    VoxelContent.Water,
                    1,
                    GetVoxelCenter(voxelPosition),
                    finderActorNumber,
                    isPublicReward);
                break;
            case VoxelContent.Crystals:
                SpawnReward(
                    GetVoxelId(voxelPosition),
                    VoxelContent.Crystals,
                    GetCrystalAmount(voxelPosition),
                    GetVoxelCenter(voxelPosition),
                    finderActorNumber,
                    isPublicReward);
                break;
            case VoxelContent.MagicOrb:
                SpawnReward(
                    GetVoxelId(voxelPosition),
                    VoxelContent.MagicOrb,
                    1,
                    GetVoxelCenter(voxelPosition),
                    finderActorNumber,
                    isPublicReward);
                break;
        }
    }

    private void SpawnReward(
        int rewardId,
        VoxelContent content,
        int amount,
        Vector3 position,
        int finderActorNumber,
        bool isPublic)
    {
        RewardState reward = new RewardState
        {
            Content = content,
            Amount = amount,
            Position = position,
            FinderActorNumber = finderActorNumber,
            IsPublic = isPublic
        };

        rewards[rewardId] = reward;
        CreateRewardObject(rewardId, reward);

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.SpawnReward,
            new object[]
            {
                rewardId,
                (byte)content,
                amount,
                position,
                finderActorNumber,
                isPublic
            },
            new RaiseEventOptions { Receivers = ReceiverGroup.Others },
            SendOptions.SendReliable);
    }

    private int GetNextDynamicRewardId()
    {
        int minimumRewardId = worldSize * worldSize * worldSize;
        nextDynamicRewardId = Mathf.Max(nextDynamicRewardId, minimumRewardId);

        while (rewards.ContainsKey(nextDynamicRewardId))
        {
            nextDynamicRewardId++;
        }

        return nextDynamicRewardId++;
    }

    private void SpawnMonster(int monsterId, Vector3 position, int targetActorNumber)
    {
        int prefabIndex = GetEnemyPrefabIndex(monsterId);
        CreateMonsterObject(
            monsterId,
            position,
            GetEnemyPrefab(prefabIndex),
            targetActorNumber);

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.SpawnMonster,
            new object[] { monsterId, position, prefabIndex, targetActorNumber },
            new RaiseEventOptions { Receivers = ReceiverGroup.Others },
            SendOptions.SendReliable);
    }

    private void HandleDestroyVoxelRequest(EventData photonEvent)
    {
        if (!PhotonNetwork.IsMasterClient || photonEvent.CustomData is not object[] data || data.Length != 3)
        {
            return;
        }

        TryDestroyVoxelOnMaster(photonEvent.Sender, GetVoxelPosition(data));
    }

    private void HandleCollectRewardRequest(EventData photonEvent)
    {
        if (!PhotonNetwork.IsMasterClient || photonEvent.CustomData is not int rewardId)
        {
            return;
        }

        TryCollectRewardOnMaster(photonEvent.Sender, rewardId);
    }

    private void HandleFireEarthDebrisRequest(EventData photonEvent)
    {
        if (!PhotonNetwork.IsMasterClient || photonEvent.CustomData is not object[] data ||
            data.Length != 2 || data[0] is not Vector3 origin || data[1] is not Vector3 direction)
        {
            return;
        }

        TryFireEarthDebrisOnMaster(photonEvent.Sender, origin, direction);
    }

    private void TryFireEarthDebrisOnMaster(int actorNumber, Vector3 origin, Vector3 direction)
    {
        if (!PhotonNetwork.IsMasterClient || isMatchFinished || !IsGenerated ||
            direction.sqrMagnitude <= Mathf.Epsilon)
        {
            return;
        }

        PlayerStats playerStats = PlayerStats.FindForActorNumber(actorNumber);

        if (playerStats == null || !playerStats.IsAlive ||
            Vector3.Distance(playerStats.transform.position, origin) >
            maximumEarthDebrisShotOriginDistance)
        {
            return;
        }

        double currentTime = PhotonNetwork.Time;

        if (nextEarthDebrisShotTimeByActor.TryGetValue(actorNumber, out double nextShotTime) &&
            currentTime < nextShotTime)
        {
            return;
        }

        if (!playerStats.TrySpendEarthDebrisOnMaster(earthDebrisCostPerShot))
        {
            return;
        }

        nextEarthDebrisShotTimeByActor[actorNumber] =
            currentTime + earthDebrisShotCooldown;
        playerStats.PlayAttackingAnimationOnMaster(earthDebrisShotCooldown);
        playerStats.PlaySoundForOwnerOnMaster(AudioCue.WormShooting);

        int projectileId = ++nextEarthDebrisProjectileId;
        Vector3 normalizedDirection = direction.normalized;
        CreateEarthDebrisProjectile(projectileId, actorNumber, origin, normalizedDirection, true);

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.SpawnEarthDebrisProjectile,
            new object[] { projectileId, actorNumber, origin, normalizedDirection },
            new RaiseEventOptions { Receivers = ReceiverGroup.Others },
            SendOptions.SendReliable);
    }

    private void TryCollectRewardOnMaster(int actorNumber, int rewardId)
    {
        if (!PhotonNetwork.IsMasterClient || isMatchFinished ||
            !rewards.TryGetValue(rewardId, out RewardState reward))
        {
            return;
        }

        PlayerStats playerStats = PlayerStats.FindForActorNumber(actorNumber);

        float maximumCollectionDistance = reward.Content == VoxelContent.Energy
            ? pickupDistance
            : pickupMagnetDistance;

        if (playerStats == null || !playerStats.IsAlive ||
            (reward.Content != VoxelContent.MagicOrb &&
             Vector3.Distance(playerStats.transform.position, reward.Position) > maximumCollectionDistance))
        {
            return;
        }

        if (!reward.IsPublic && actorNumber != reward.FinderActorNumber)
        {
            return;
        }

        if (reward.Content == VoxelContent.MagicOrb)
        {
            if (playerStats.HasUnlimitedResources)
            {
                return;
            }

            RemoveReward(rewardId);

            PhotonNetwork.RaiseEvent(
                GameplayEventCodes.RewardCollected,
                rewardId,
                new RaiseEventOptions { Receivers = ReceiverGroup.Others },
                SendOptions.SendReliable);

            FinishMatchOnMaster(playerStats);
            return;
        }

        if (reward.Content == VoxelContent.Water)
        {
            playerStats.AddWaterOnMaster(reward.Amount);
            playerStats.PlaySoundForOwnerOnMaster(AudioCue.WormPickupWater);
        }
        else if (reward.Content == VoxelContent.Crystals)
        {
            playerStats.AddCrystalsOnMaster(reward.Amount);
            playerStats.PlaySoundForOwnerOnMaster(AudioCue.WormPickupCrystal);
        }
        else if (reward.Content == VoxelContent.EarthDebris)
        {
            playerStats.AddEarthDebrisOnMaster(reward.Amount);
            playerStats.PlaySoundForOwnerOnMaster(AudioCue.WormPickupEarthDebris);
        }
        else if (reward.Content == VoxelContent.Energy)
        {
            playerStats.AddEnergyOnMaster(reward.Amount);
            playerStats.PlaySoundForOwnerOnMaster(AudioCue.WormPickupEnergy);
        }

        RemoveReward(rewardId);

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.RewardCollected,
            rewardId,
            new RaiseEventOptions { Receivers = ReceiverGroup.Others },
            SendOptions.SendReliable);
    }

    private void HandleSpawnReward(object eventData)
    {
        if (eventData is not object[] data || data.Length != 6)
        {
            return;
        }

        int rewardId = (int)data[0];
        RewardState reward = new RewardState
        {
            Content = (VoxelContent)(byte)data[1],
            Amount = (int)data[2],
            Position = (Vector3)data[3],
            FinderActorNumber = (int)data[4],
            IsPublic = (bool)data[5]
        };

        rewards[rewardId] = reward;

        if (reward.Content == VoxelContent.Energy)
        {
            nextDynamicRewardId = Mathf.Max(nextDynamicRewardId, rewardId + 1);
        }

        CreateRewardObject(rewardId, reward);
    }

    private void HandleSpawnMonster(object eventData)
    {
        if (eventData is not object[] data || data.Length < 2)
        {
            return;
        }

        int prefabIndex = data.Length >= 3 ? (int)data[2] : -1;
        int targetActorNumber = data.Length >= 4 ? (int)data[3] : 0;
        CreateMonsterObject(
            (int)data[0],
            (Vector3)data[1],
            GetEnemyPrefab(prefabIndex),
            targetActorNumber);
    }

    private void HandleMonsterState(object eventData)
    {
        if (eventData is not object[] data || data.Length != 7)
        {
            return;
        }

        int monsterId = (int)data[0];

        if (monsters.TryGetValue(monsterId, out WorldMonster monster))
        {
            monster.ApplyNetworkState(
                (Vector3)data[1],
                (int)data[2],
                (bool)data[3],
                (int)data[4],
                (int)data[5],
                (Vector3)data[6]);
        }
    }

    private void HandleSpawnEarthDebrisProjectile(object eventData)
    {
        if (eventData is not object[] data || data.Length != 4)
        {
            return;
        }

        CreateEarthDebrisProjectile(
            (int)data[0],
            (int)data[1],
            (Vector3)data[2],
            (Vector3)data[3],
            false);
    }

    private void HandleMonsterDestroyed(object eventData)
    {
        if (eventData is not object[] data || data.Length != 2 || data[0] is not int monsterId ||
            data[1] is not float deathBodyDestroyDelay ||
            !monsters.TryGetValue(monsterId, out WorldMonster monster) || monster == null)
        {
            return;
        }

        monster.BeginDeath(deathBodyDestroyDelay);
    }

    private void HandleDeveloperMagicOrbRequest()
    {
        if (!PhotonNetwork.IsMasterClient)
        {
            return;
        }

        SpawnMagicOrbAtWorldOriginOnMaster();
    }

    private void HandleMatchFinished(object eventData)
    {
        if (eventData is not object[] data || data.Length != 3 ||
            data[0] is not int winnerActorNumber || data[1] is not string winnerName ||
            data[2] is not object[] serializedResults)
        {
            return;
        }

        List<MatchResultEntry> results = new List<MatchResultEntry>(serializedResults.Length);

        foreach (object serializedResult in serializedResults)
        {
            if (serializedResult is not object[] entry || entry.Length != 5 ||
                entry[0] is not int actorNumber || entry[1] is not string playerName ||
                entry[2] is not int crystalsFound || entry[3] is not int cubesDestroyed ||
                entry[4] is not int monstersDestroyed)
            {
                continue;
            }

            results.Add(new MatchResultEntry(
                actorNumber,
                playerName,
                crystalsFound,
                cubesDestroyed,
                monstersDestroyed));
        }

        StartMatchSummary(new MatchSummaryData(winnerName, results.ToArray()), winnerActorNumber);
    }

    private void CreateRewardObject(int rewardId, RewardState reward)
    {
        if (rewardObjects.ContainsKey(rewardId))
        {
            return;
        }

        GameObject rewardObject = new GameObject($"{reward.Content}Reward_{rewardId}");
        WorldRewardPickup pickup = rewardObject.AddComponent<WorldRewardPickup>();
        pickup.Initialize(
            this,
            rewardId,
            reward.Content,
            reward.Position,
            GetRewardPrefab(reward.Content),
            reward.FinderActorNumber,
            reward.IsPublic);
        rewardObjects.Add(rewardId, pickup);
    }

    private void CreateMonsterObject(
        int monsterId,
        Vector3 position,
        GameObject enemyPrefab,
        int targetActorNumber)
    {
        if (monsters.ContainsKey(monsterId))
        {
            return;
        }

        GameObject monsterObject = new GameObject($"Monster_{monsterId}");
        monsterObject.transform.SetParent(transform, true);
        WorldMonster monster = monsterObject.AddComponent<WorldMonster>();
        monster.Initialize(this, monsterId, position, enemyPrefab, targetActorNumber);
        monsters.Add(monsterId, monster);
    }

    private GameObject GetRewardPrefab(VoxelContent content)
    {
        return content switch
        {
            VoxelContent.Water => waterPrefab,
            VoxelContent.Crystals => crystalPrefab,
            VoxelContent.MagicOrb => magicOrbPrefab,
            VoxelContent.EarthDebris => earthDebrisPrefab,
            VoxelContent.Energy => energyPrefab,
            _ => null
        };
    }

    private int GetEnemyPrefabIndex(int monsterId)
    {
        if (enemyPrefabs == null || enemyPrefabs.Length == 0)
        {
            return -1;
        }

        int firstValidIndex = -1;
        int validPrefabCount = 0;

        for (int index = 0; index < enemyPrefabs.Length; index++)
        {
            if (enemyPrefabs[index] == null)
            {
                continue;
            }

            if (firstValidIndex < 0)
            {
                firstValidIndex = index;
            }

            validPrefabCount++;
        }

        if (validPrefabCount == 0)
        {
            return -1;
        }

        int selectedValidIndex = Mathf.Abs(monsterId) % validPrefabCount;

        for (int index = 0; index < enemyPrefabs.Length; index++)
        {
            if (enemyPrefabs[index] == null)
            {
                continue;
            }

            if (selectedValidIndex-- == 0)
            {
                return index;
            }
        }

        return firstValidIndex;
    }

    private GameObject GetEnemyPrefab(int prefabIndex)
    {
        if (enemyPrefabs != null && prefabIndex >= 0 && prefabIndex < enemyPrefabs.Length &&
            enemyPrefabs[prefabIndex] != null)
        {
            return enemyPrefabs[prefabIndex];
        }

        return monsterPrefab;
    }

    private void CreateEarthDebrisProjectile(
        int projectileId,
        int ownerActorNumber,
        Vector3 position,
        Vector3 direction,
        bool isAuthoritative)
    {
        if (earthDebrisProjectiles.ContainsKey(projectileId))
        {
            return;
        }

        SpawnEarthDebrisWaterEffect(position, direction);

        GameObject projectileObject = new GameObject($"EarthDebrisProjectile_{projectileId}");
        projectileObject.transform.SetParent(transform, true);
        EarthDebrisProjectile projectile = projectileObject.AddComponent<EarthDebrisProjectile>();
        projectile.Initialize(
            this,
            projectileId,
            ownerActorNumber,
            position,
            direction,
            earthDebrisPrefab,
            earthDebrisTrailParticleEffectPrefab,
            isAuthoritative);
        earthDebrisProjectiles.Add(projectileId, projectile);
    }

    public bool TryGetEarthDebrisProjectileImpact(
        Vector3 start,
        Vector3 end,
        out WorldMonster hitMonster)
    {
        hitMonster = null;
        Vector3 segment = end - start;
        float segmentLength = segment.magnitude;

        if (segmentLength <= Mathf.Epsilon)
        {
            return false;
        }

        float closestEarthDistance = float.PositiveInfinity;
        RaycastHit[] hits = Physics.RaycastAll(
            start,
            segment / segmentLength,
            segmentLength,
            ~0,
            QueryTriggerInteraction.Ignore);

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider != null && hit.collider.GetComponentInParent<EarthVoxel>() != null)
            {
                closestEarthDistance = Mathf.Min(closestEarthDistance, hit.distance);
            }
        }

        float closestMonsterDistance = float.PositiveInfinity;

        foreach (WorldMonster monster in monsters.Values)
        {
            if (monster != null && monster.IsAlive &&
                monster.TryGetProjectileHitDistance(start, end, out float hitDistance) &&
                hitDistance < closestMonsterDistance)
            {
                closestMonsterDistance = hitDistance;
                hitMonster = monster;
            }
        }

        if (hitMonster != null && closestMonsterDistance <= closestEarthDistance)
        {
            return true;
        }

        hitMonster = null;
        return !float.IsPositiveInfinity(closestEarthDistance);
    }

    public void ResolveEarthDebrisProjectileImpactOnMaster(
        int projectileId,
        int ownerActorNumber,
        WorldMonster hitMonster)
    {
        if (!PhotonNetwork.IsMasterClient)
        {
            return;
        }

        if (hitMonster != null)
        {
            hitMonster.TakeDamageOnMaster(earthDebrisDamage, ownerActorNumber);
        }

        RemoveEarthDebrisProjectile(projectileId);

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.RemoveEarthDebrisProjectile,
            projectileId,
            new RaiseEventOptions { Receivers = ReceiverGroup.Others },
            SendOptions.SendReliable);
    }

    public void DestroyMonsterOnMaster(int monsterId, int defeatingActorNumber)
    {
        if (!PhotonNetwork.IsMasterClient || !monsters.TryGetValue(monsterId, out WorldMonster monster) ||
            monster == null || monster.IsDying)
        {
            return;
        }

        PlayerStats defeatingPlayer = PlayerStats.FindForActorNumber(defeatingActorNumber);

        if (defeatingPlayer != null)
        {
            defeatingPlayer.RecordMonsterDestroyedOnMaster();
        }

        float deathBodyDestroyDelay = monster.DeathBodyDestroyDelay;
        monster.BeginDeath(deathBodyDestroyDelay);

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.MonsterDestroyed,
            new object[] { monsterId, deathBodyDestroyDelay },
            new RaiseEventOptions { Receivers = ReceiverGroup.Others },
            SendOptions.SendReliable);
    }

    private void RemoveEarthDebrisProjectile(int projectileId)
    {
        if (earthDebrisProjectiles.Remove(projectileId, out EarthDebrisProjectile projectile) &&
            projectile != null)
        {
            projectile.ReleaseTrailParticleEffect();
            Destroy(projectile.gameObject);
        }
    }

    public void NotifyMonsterBodyDestroyed(int monsterId, WorldMonster monster)
    {
        if (monsters.TryGetValue(monsterId, out WorldMonster registeredMonster) &&
            registeredMonster == monster)
        {
            monsters.Remove(monsterId);
        }
    }

    private void RemoveReward(int rewardId)
    {
        rewards.Remove(rewardId);

        if (rewardObjects.Remove(rewardId, out WorldRewardPickup pickup) && pickup != null)
        {
            Destroy(pickup.gameObject);
        }
    }

    private void DestroyEarthVoxel(Vector3Int voxelPosition)
    {
        if (earthVoxelObjects == null)
        {
            return;
        }

        int voxelId = GetVoxelId(voxelPosition);

        if (voxelId < 0 || voxelId >= earthVoxelObjects.Length)
        {
            return;
        }

        GameObject voxelObject = earthVoxelObjects[voxelId];
        earthVoxelObjects[voxelId] = null;

        if (voxelObject != null)
        {
            Destroy(voxelObject);
        }
    }

    private int GetVoxelId(Vector3Int voxelPosition)
    {
        return voxelPosition.x +
            (voxelPosition.y * worldSize) +
            (voxelPosition.z * worldSize * worldSize);
    }

    private int GetEarthDebrisRewardId(Vector3Int voxelPosition)
    {
        return -2 - GetVoxelId(voxelPosition);
    }

    private int GetDeterministicValue(Vector3Int voxelPosition, int salt)
    {
        unchecked
        {
            int hash = worldSeed;
            hash = (hash * 486187739) + voxelPosition.x;
            hash = (hash * 486187739) + voxelPosition.y;
            hash = (hash * 486187739) + voxelPosition.z;
            hash = (hash * 486187739) + salt;
            hash ^= hash >> 13;
            hash *= 1274126177;
            hash ^= hash >> 16;
            return hash & int.MaxValue;
        }
    }

    private int GetCrystalAmount(Vector3Int voxelPosition)
    {
        return 10 + (GetDeterministicValue(voxelPosition, 1) % 90);
    }

    private void SelectMagicOrbVoxel()
    {
        int regionSize = Mathf.Min(MagicOrbRegionSize, worldSize);
        int minimumCoordinate = (worldSize - regionSize) / 2;
        int regionVoxelCount = regionSize * regionSize * regionSize;
        int selectedVoxelIndex = GetDeterministicValue(Vector3Int.zero, MagicOrbSeedSalt) %
            regionVoxelCount;

        int x = minimumCoordinate + (selectedVoxelIndex % regionSize);
        int y = minimumCoordinate + ((selectedVoxelIndex / regionSize) % regionSize);
        int z = minimumCoordinate + (selectedVoxelIndex / (regionSize * regionSize));
        magicOrbVoxelPosition = new Vector3Int(x, y, z);
        hasMagicOrbVoxel = true;
    }

    private void ResetSavedProgressForTesting()
    {
        if (PlayerStats.LocalPlayer != null)
        {
            PlayerStats.LocalPlayer.ResetSavedProgressForTesting();
        }
        else
        {
            LocalPlayerProgress.Reset();
        }

        Debug.Log("Reset locally saved player progress.", this);
    }

    private void RequestMagicOrbAtWorldOrigin()
    {
        if (!IsGenerated || isMatchFinished || !PhotonNetwork.InRoom)
        {
            return;
        }

        if (PhotonNetwork.IsMasterClient)
        {
            SpawnMagicOrbAtWorldOriginOnMaster();
            return;
        }

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.RequestDeveloperMagicOrbAtOrigin,
            null,
            new RaiseEventOptions { Receivers = ReceiverGroup.MasterClient },
            SendOptions.SendReliable);
    }

    private void SpawnMagicOrbAtWorldOriginOnMaster()
    {
        if (!PhotonNetwork.IsMasterClient || !IsGenerated || isMatchFinished)
        {
            return;
        }

        List<int> existingOrbRewardIds = new List<int>();

        foreach (KeyValuePair<int, RewardState> rewardPair in rewards)
        {
            if (rewardPair.Value.Content == VoxelContent.MagicOrb)
            {
                existingOrbRewardIds.Add(rewardPair.Key);
            }
        }

        foreach (int rewardId in existingOrbRewardIds)
        {
            RemoveReward(rewardId);

            PhotonNetwork.RaiseEvent(
                GameplayEventCodes.RewardCollected,
                rewardId,
                new RaiseEventOptions { Receivers = ReceiverGroup.Others },
                SendOptions.SendReliable);
        }

        hasMagicOrbVoxel = false;
        SpawnReward(
            DeveloperMagicOrbRewardId,
            VoxelContent.MagicOrb,
            1,
            GetMagicOrbOriginSpawnPosition(),
            PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0,
            true);
    }

    private Vector3 GetMagicOrbOriginSpawnPosition()
    {
        Vector3 safeSpawnPosition = GetSafeSpawnPosition(Vector3.zero);
        return new Vector3(0f, safeSpawnPosition.y, 0f);
    }

    private void FinishMatchOnMaster(PlayerStats winner)
    {
        if (!PhotonNetwork.IsMasterClient || isMatchFinished || winner == null ||
            winner.photonView.Owner == null)
        {
            return;
        }

        List<MatchResultEntry> results = new List<MatchResultEntry>();

        foreach (PlayerStats playerStats in FindObjectsByType<PlayerStats>(FindObjectsSortMode.None))
        {
            playerStats.ClearEarthDebrisOnMaster();
            Player player = playerStats.photonView.Owner;

            if (player == null)
            {
                continue;
            }

            results.Add(new MatchResultEntry(
                player.ActorNumber,
                player.NickName,
                playerStats.CrystalsFoundThisMatch,
                playerStats.CubesDestroyedThisMatch,
                playerStats.MonstersDestroyedThisMatch));
        }

        Player winnerPlayer = winner.photonView.Owner;
        MatchSummaryData summary = new MatchSummaryData(winnerPlayer.NickName, results.ToArray());
        object[] serializedResults = new object[summary.Players.Length];

        for (int index = 0; index < summary.Players.Length; index++)
        {
            MatchResultEntry entry = summary.Players[index];
            serializedResults[index] = new object[]
            {
                entry.ActorNumber,
                entry.PlayerName,
                entry.CrystalsFound,
                entry.CubesDestroyed,
                entry.MonstersDestroyed
            };
        }

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.MatchFinished,
            new object[] { winnerPlayer.ActorNumber, summary.WinnerName, serializedResults },
            new RaiseEventOptions { Receivers = ReceiverGroup.Others },
            SendOptions.SendReliable);

        StartMatchSummary(summary, winnerPlayer.ActorNumber);
    }

    private void StartMatchSummary(MatchSummaryData summary, int winnerActorNumber)
    {
        if (isMatchFinished)
        {
            return;
        }

        isMatchFinished = true;
    AudioManager.PlaySound(AudioCue.GameFinished);
        MatchSummaryOverlay.Show(summary);
    }

    private bool TryGetPlayerStandingFaceId(Vector3 playerPosition, out int faceId)
    {
        faceId = -1;

        if (!isSpiderSurfaceNavigationReady || surfaceNavigator == null)
        {
            return false;
        }

        RaycastHit[] hits = Physics.RaycastAll(
            playerPosition + (Vector3.up * 2.5f),
            Vector3.down,
            6f,
            ~0,
            QueryTriggerInteraction.Ignore);
        float closestEarthHitDistance = float.PositiveInfinity;

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null || hit.distance >= closestEarthHitDistance)
            {
                continue;
            }

            EarthVoxel earthVoxel = hit.collider.GetComponentInParent<EarthVoxel>();

            if (earthVoxel == null || !surfaceNavigator.TryGetFaceId(
                    earthVoxel.VoxelPosition,
                    transform.InverseTransformDirection(hit.normal),
                    out int candidateFaceId))
            {
                continue;
            }

            closestEarthHitDistance = hit.distance;
            faceId = candidateFaceId;
        }

        return faceId >= 0;
    }

    private bool IsInBounds(Vector3Int voxelPosition)
    {
        return voxelPosition.x >= 0 && voxelPosition.x < worldSize &&
            voxelPosition.y >= 0 && voxelPosition.y < worldSize &&
            voxelPosition.z >= 0 && voxelPosition.z < worldSize;
    }

    private void SpawnEarthDestroyEffect(Vector3 position)
    {
        if (earthDestroyParticleEffectPrefab == null)
        {
            return;
        }

        GameObject effect = Instantiate(
            earthDestroyParticleEffectPrefab,
            position,
            Quaternion.identity,
            transform);

        float destroyAfterSeconds = CalculateEffectLifetime(effect);
        Destroy(effect, destroyAfterSeconds);
    }

    private void SpawnEarthDebrisWaterEffect(Vector3 position, Vector3 direction)
    {
        if (earthDebrisWaterParticleEffectPrefab == null)
        {
            return;
        }

        Vector3 normalizedDirection = direction.sqrMagnitude > Mathf.Epsilon
            ? direction.normalized
            : Vector3.forward;
        Vector3 referenceUp = Mathf.Abs(Vector3.Dot(normalizedDirection, Vector3.up)) > 0.99f
            ? Vector3.forward
            : Vector3.up;
        Quaternion rotation = Quaternion.LookRotation(normalizedDirection, referenceUp) *
            Quaternion.Euler(earthDebrisWaterParticleEffectLocalRotationOffset);
        Vector3 effectPosition = position + normalizedDirection *
            earthDebrisWaterParticleEffectForwardOffset;
        GameObject effect = Instantiate(
            earthDebrisWaterParticleEffectPrefab,
            effectPosition,
            rotation,
            transform);

        Destroy(effect, CalculateEffectLifetime(effect));
    }

    public void ReleaseEarthDebrisTrailParticleEffect(GameObject effect)
    {
        if (effect == null)
        {
            return;
        }

        effect.transform.SetParent(transform, true);

        foreach (ParticleSystem particleSystem in effect.GetComponentsInChildren<ParticleSystem>(true))
        {
            particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        Destroy(effect, CalculateEffectLifetime(effect));
    }

    private float CalculateEffectLifetime(GameObject effect)
    {
        float lifetime = earthDestroyEffectFallbackLifetime;
        ParticleSystem[] particleSystems = effect.GetComponentsInChildren<ParticleSystem>();

        foreach (ParticleSystem particleSystem in particleSystems)
        {
            ParticleSystem.MainModule main = particleSystem.main;
            float particleLifetime = main.duration + main.startLifetime.constantMax;

            if (particleLifetime > lifetime)
            {
                lifetime = particleLifetime;
            }
        }

        return Mathf.Max(0.1f, lifetime);
    }

    private void ClearWorld()
    {
        IsGenerated = false;
        isMatchFinished = false;
        hasMagicOrbVoxel = false;
        nextDynamicRewardId = 0;
        destroyedVoxelIds.Clear();
        rewards.Clear();
        nextEarthDebrisShotTimeByActor.Clear();
        isSpiderSurfaceNavigationReady = false;

        if (energySpawnRoutine != null)
        {
            StopCoroutine(energySpawnRoutine);
            energySpawnRoutine = null;
        }

        if (surfaceGraphRebuildRoutine != null)
        {
            StopCoroutine(surfaceGraphRebuildRoutine);
            surfaceGraphRebuildRoutine = null;
        }

        surfaceNavigator?.Clear();
        surfaceNavigationVersion = surfaceNavigator != null ? surfaceNavigator.Version : 0;

        if (earthVoxelObjects != null)
        {
            foreach (GameObject voxelObject in earthVoxelObjects)
            {
                if (voxelObject != null)
                {
                    Destroy(voxelObject);
                }
            }
        }

        foreach (WorldRewardPickup pickup in rewardObjects.Values)
        {
            if (pickup != null)
            {
                Destroy(pickup.gameObject);
            }
        }

        foreach (WorldMonster monster in monsters.Values)
        {
            if (monster != null)
            {
                Destroy(monster.gameObject);
            }
        }

        foreach (EarthDebrisProjectile projectile in earthDebrisProjectiles.Values)
        {
            if (projectile != null)
            {
                Destroy(projectile.gameObject);
            }
        }

        rewardObjects.Clear();
        monsters.Clear();
        earthDebrisProjectiles.Clear();
        earthVoxelObjects = null;
    }

    private static Vector3Int GetVoxelPosition(object eventData)
    {
        if (eventData is not object[] data || data.Length != 3)
        {
            return default;
        }

        return GetVoxelPosition(data);
    }

    private static Vector3Int GetVoxelPosition(object[] data)
    {
        return new Vector3Int((int)data[0], (int)data[1], (int)data[2]);
    }
}

[DisallowMultipleComponent]
public sealed class EarthVoxel : MonoBehaviour
{
    public Vector3Int VoxelPosition { get; private set; }

    public void Initialize(Vector3Int voxelPosition)
    {
        VoxelPosition = voxelPosition;
    }
}

public sealed class WorldRewardPickup : MonoBehaviour
{
    private const float VisualScale = 0.35f;
    private const float CollectionRequestRetryInterval = 0.25f;

    private ProceduralVoxelWorld world;
    private int rewardId;
    private VoxelContent content;
    private int finderActorNumber;
    private bool isPublic;
    private bool isFalling;
    private Vector3 landingPosition;
    private float nextCollectionRequestTime;

    public void Initialize(
        ProceduralVoxelWorld owningWorld,
        int id,
        VoxelContent content,
        Vector3 position,
        GameObject visualPrefab,
        int finderActorNumber,
        bool isPublic)
    {
        world = owningWorld;
        rewardId = id;
        this.content = content;
        this.finderActorNumber = finderActorNumber;
        this.isPublic = isPublic;
        landingPosition = position;
        isFalling = content == VoxelContent.Energy;
        transform.position = isFalling
            ? landingPosition + (owningWorld.transform.up * owningWorld.EnergyFallHeight)
            : landingPosition;

        if (visualPrefab != null)
        {
            GameObject visualInstance = Instantiate(visualPrefab, transform);
            visualInstance.transform.localPosition = Vector3.zero;
            visualInstance.transform.localRotation = Quaternion.identity;

            ParticleSystem[] particleSystems = visualInstance.GetComponentsInChildren<ParticleSystem>(true);

            foreach (ParticleSystem particleSystem in particleSystems)
            {
                particleSystem.Play(true);
            }

            Collider[] colliders = visualInstance.GetComponentsInChildren<Collider>();

            foreach (Collider collider in colliders)
            {
                collider.enabled = false;
            }

            Rigidbody[] rigidbodies = visualInstance.GetComponentsInChildren<Rigidbody>();

            foreach (Rigidbody rigidbody in rigidbodies)
            {
                rigidbody.isKinematic = true;
                rigidbody.useGravity = false;
            }
        }
        else
        {
            GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            visual.name = "Visual";
            visual.transform.SetParent(transform, false);
            visual.transform.localScale = Vector3.one * VisualScale;
            Destroy(visual.GetComponent<Collider>());

            Renderer visualRenderer = visual.GetComponent<Renderer>();
            visualRenderer.material.color =
                content == VoxelContent.Water ? new Color(0.2f, 0.9f, 0.3f) : new Color(0.1f, 0.8f, 1f);
        }
    }

    private void Update()
    {
        UpdateFallPosition();

        if (isFalling)
        {
            return;
        }

        if (PlayerStats.LocalPlayer == null || !PlayerStats.LocalPlayer.IsAlive)
        {
            return;
        }

        if (content == VoxelContent.MagicOrb && PlayerStats.LocalPlayer.HasUnlimitedResources)
        {
            return;
        }

        if (!CanLocalPlayerCollect())
        {
            return;
        }

        Transform localPlayerTransform = PlayerStats.LocalPlayer.transform;
        float distanceToPlayer = Vector3.Distance(transform.position, localPlayerTransform.position);

        if (content != VoxelContent.Energy &&
            distanceToPlayer <= world.PickupMagnetDistance)
        {
            transform.position = Vector3.MoveTowards(
                transform.position,
                localPlayerTransform.position,
                world.PickupMagnetMoveSpeed * Time.deltaTime);
        }

        if (Vector3.Distance(transform.position, localPlayerTransform.position) > world.PickupDistance)
        {
            return;
        }

        if (Time.time < nextCollectionRequestTime)
        {
            return;
        }

        nextCollectionRequestTime = Time.time + CollectionRequestRetryInterval;
        world.RequestCollectReward(rewardId);
    }

    private void UpdateFallPosition()
    {
        if (!isFalling)
        {
            return;
        }

        transform.position = Vector3.MoveTowards(
            transform.position,
            landingPosition,
            world.EnergyFallSpeed * Time.deltaTime);

        if (transform.position == landingPosition)
        {
            isFalling = false;
        }
    }

    private bool CanLocalPlayerCollect()
    {
        return isPublic || (PhotonNetwork.LocalPlayer != null &&
            PhotonNetwork.LocalPlayer.ActorNumber == finderActorNumber);
    }
}

public sealed class EarthDebrisProjectile : MonoBehaviour
{
    private const float FallbackVisualScale = 0.16f;

    private ProceduralVoxelWorld world;
    private int projectileId;
    private int ownerActorNumber;
    private Vector3 direction;
    private float remainingLifetime;
    private bool isAuthoritative;
    private GameObject trailParticleEffect;

    public void Initialize(
        ProceduralVoxelWorld owningWorld,
        int id,
        int owner,
        Vector3 position,
        Vector3 shotDirection,
        GameObject visualPrefab,
        GameObject trailParticleEffectPrefab,
        bool authoritative)
    {
        world = owningWorld;
        projectileId = id;
        ownerActorNumber = owner;
        direction = shotDirection.normalized;
        remainingLifetime = owningWorld.EarthDebrisProjectileLifetime;
        isAuthoritative = authoritative;
        transform.position = position;
        transform.rotation = Quaternion.LookRotation(direction);

        if (visualPrefab != null)
        {
            GameObject visualInstance = Instantiate(visualPrefab, transform);
            visualInstance.transform.localPosition = Vector3.zero;
            visualInstance.transform.localRotation = Quaternion.identity;

            foreach (Collider collider in visualInstance.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = false;
            }
        }
        else
        {
            GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            visual.name = "Visual";
            visual.transform.SetParent(transform, false);
            visual.transform.localScale = Vector3.one * FallbackVisualScale;
            Destroy(visual.GetComponent<Collider>());
            visual.GetComponent<Renderer>().material.color = new Color(0.45f, 0.26f, 0.1f);
        }

        if (trailParticleEffectPrefab != null)
        {
            trailParticleEffect = Instantiate(trailParticleEffectPrefab, transform);
            trailParticleEffect.transform.localPosition = Vector3.zero;
            trailParticleEffect.transform.localRotation = Quaternion.identity;

            foreach (ParticleSystem particleSystem in
                trailParticleEffect.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = particleSystem.main;
                main.simulationSpace = ParticleSystemSimulationSpace.World;

                ParticleSystem.CollisionModule collision = particleSystem.collision;

                if (collision.enabled)
                {
                    collision.type = ParticleSystemCollisionType.World;
                }

                particleSystem.Play(true);
            }
        }
    }

    public void ReleaseTrailParticleEffect()
    {
        if (trailParticleEffect == null)
        {
            return;
        }

        GameObject effect = trailParticleEffect;
        trailParticleEffect = null;

        if (world != null)
        {
            world.ReleaseEarthDebrisTrailParticleEffect(effect);
        }
        else
        {
            Destroy(effect);
        }
    }

    private void Update()
    {
        if (world == null)
        {
            Destroy(gameObject);
            return;
        }

        float travelDistance = world.EarthDebrisProjectileSpeed * Time.deltaTime;
        Vector3 nextPosition = transform.position + (direction * travelDistance);

        if (isAuthoritative && world.TryGetEarthDebrisProjectileImpact(
                transform.position,
                nextPosition,
                out WorldMonster hitMonster))
        {
            transform.position = nextPosition;
            world.ResolveEarthDebrisProjectileImpactOnMaster(
                projectileId,
                ownerActorNumber,
                hitMonster);
            return;
        }

        transform.position = nextPosition;
        remainingLifetime -= Time.deltaTime;

        if (remainingLifetime > 0f)
        {
            return;
        }

        if (isAuthoritative)
        {
            world.ResolveEarthDebrisProjectileImpactOnMaster(
                projectileId,
                ownerActorNumber,
                null);
        }
        else
        {
            ReleaseTrailParticleEffect();
            Destroy(gameObject);
        }
    }
}

public sealed class WorldMonsterHealthBar : MonoBehaviour
{
    private const float Width = 0.9f;
    private const float Height = 0.12f;

    private LineRenderer backgroundLine;
    private LineRenderer fillLine;
    private Material material;

    public void Initialize(Transform anchor, Vector3 localOffset)
    {
        transform.SetParent(anchor, false);
        transform.localPosition = localOffset;
        backgroundLine = CreateLine("Background", new Color(0.18f, 0.03f, 0.03f), 10);
        fillLine = CreateLine("Fill", new Color(0.2f, 0.9f, 0.25f), 11);
        SetNormalizedHealth(1f);
    }

    public void SetNormalizedHealth(float normalizedHealth)
    {
        if (fillLine == null)
        {
            return;
        }

        float clampedHealth = Mathf.Clamp01(normalizedHealth);
        fillLine.SetPosition(0, new Vector3(-Width * 0.5f, 0f, -0.002f));
        fillLine.SetPosition(
            1,
            new Vector3((-Width * 0.5f) + (Width * clampedHealth), 0f, -0.002f));
    }

    private void LateUpdate()
    {
        Camera viewerCamera = GetViewerCamera();

        if (viewerCamera == null)
        {
            return;
        }

        Vector3 directionToCamera = viewerCamera.transform.position - transform.position;

        if (directionToCamera.sqrMagnitude > Mathf.Epsilon)
        {
            transform.rotation = Quaternion.LookRotation(directionToCamera.normalized, Vector3.up);
        }
    }

    private LineRenderer CreateLine(string lineName, Color color, int sortingOrder)
    {
        if (material == null)
        {
            Shader shader = Shader.Find("Sprites/Default");

            if (shader == null)
            {
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            }

            if (shader != null)
            {
                material = new Material(shader);
            }
        }

        GameObject lineObject = new GameObject(lineName);
        lineObject.transform.SetParent(transform, false);
        LineRenderer line = lineObject.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.positionCount = 2;
        line.startWidth = Height;
        line.endWidth = Height;
        line.startColor = color;
        line.endColor = color;
        line.alignment = LineAlignment.TransformZ;
        line.sortingOrder = sortingOrder;

        if (material != null)
        {
            line.material = material;
        }

        line.SetPosition(0, new Vector3(-Width * 0.5f, 0f, 0f));
        line.SetPosition(1, new Vector3(Width * 0.5f, 0f, 0f));
        return line;
    }

    private static Camera GetViewerCamera()
    {
        if (PlayerStats.LocalPlayer != null)
        {
            NetworkPlayerController localController =
                PlayerStats.LocalPlayer.GetComponent<NetworkPlayerController>();

            if (localController != null && localController.LocalPlayerCamera != null)
            {
                return localController.LocalPlayerCamera;
            }
        }

        return Camera.main;
    }

    private void OnDestroy()
    {
        if (material != null)
        {
            Destroy(material);
        }
    }
}

public sealed class WorldMonster : MonoBehaviour
{
    private const float PositionSyncInterval = 0.1f;
    private const float RemotePositionLerpSpeed = 12f;
    private const float WaypointArrivalDistance = 0.025f;

    private ProceduralVoxelWorld world;
    private EnemyDefinition definition;
    private Animator animator;
    private WorldMonsterHealthBar healthBar;
    private readonly List<SpiderSurfaceWaypoint> surfacePath =
        new List<SpiderSurfaceWaypoint>();
    private int monsterId;
    private int targetActorNumber;
    private int currentHealth;
    private int attackSequence;
    private int receivedAttackSequence;
    private int hitSequence;
    private int receivedHitSequence;
    private int surfacePathWaypointIndex;
    private int surfacePathNavigationVersion = -1;
    private int currentSurfaceFaceId = -1;
    private int surfacePathTargetFaceId = -1;
    private int jumpLandingSurfaceFaceId = -1;
    private Vector3 networkPosition;
    private Vector3 currentSurfaceNormal = Vector3.up;
    private Vector3 networkSurfaceNormal = Vector3.up;
    private Vector3 jumpStartPosition;
    private Vector3 jumpLandingPosition;
    private Vector3 jumpLandingSurfaceNormal;
    private float nextPositionSyncTime;
    private float nextAttackTime;
    private float nextSurfacePathReplanTime;
    private float nextJumpTime;
    private float jumpStartTime;
    private bool isRunning;
    private bool isJumping;
    private bool isDying;
    private bool hasRunningParameter;
    private bool hasAttackTrigger;
    private bool hasHitTrigger;
    private bool hasDeathTrigger;

    public bool IsAlive => currentHealth > 0;
    public bool IsDying => isDying;
    public float DeathBodyDestroyDelay => definition != null
        ? definition.DeathBodyDestroyDelay
        : 2f;

    public void Initialize(
        ProceduralVoxelWorld owningWorld,
        int id,
        Vector3 position,
        GameObject visualPrefab,
        int discoveringActorNumber)
    {
        world = owningWorld;
        monsterId = id;
        targetActorNumber = discoveringActorNumber;
        transform.position = position;
        networkPosition = position;

        GameObject visualInstance = CreateVisual(visualPrefab);
        definition = visualInstance.GetComponentInChildren<EnemyDefinition>(true);

        if (definition == null)
        {
            definition = visualInstance.AddComponent<EnemyDefinition>();
        }

        animator = definition.ResolveAnimator();
        CacheAnimationParameters();
        currentHealth = definition.MaximumHealth;

        GameObject healthBarObject = new GameObject("HealthBar");
        healthBar = healthBarObject.AddComponent<WorldMonsterHealthBar>();
        healthBar.Initialize(
            definition.ResolveHealthBarAnchor(),
            definition.HealthBarLocalOffset);
        healthBar.SetNormalizedHealth(1f);
        SetRunningAnimation(true);
    }

    public void ApplyNetworkState(
        Vector3 position,
        int health,
        bool running,
        int synchronizedAttackSequence,
        int synchronizedHitSequence,
        Vector3 synchronizedSurfaceNormal)
    {
        if (isDying)
        {
            return;
        }

        networkPosition = position;
        networkSurfaceNormal = NormalizeSurfaceNormal(synchronizedSurfaceNormal);
        currentHealth = Mathf.Max(0, health);
        UpdateHealthBar();
        SetRunningAnimation(running);

        if (synchronizedAttackSequence > receivedAttackSequence)
        {
            TriggerAttackAnimation();
            receivedAttackSequence = synchronizedAttackSequence;
        }

        if (synchronizedHitSequence > receivedHitSequence)
        {
            TriggerHitAnimation();
            receivedHitSequence = synchronizedHitSequence;
        }
    }

    public bool TryGetProjectileHitDistance(
        Vector3 start,
        Vector3 end,
        out float hitDistance)
    {
        hitDistance = 0f;

        if (!IsAlive || definition == null)
        {
            return false;
        }

        Vector3 segment = end - start;
        float segmentLength = segment.magnitude;

        if (segmentLength <= Mathf.Epsilon)
        {
            return false;
        }

        Vector3 center = transform.position +
            (currentSurfaceNormal * (definition.AgentHeight * 0.5f));
        float fraction = Mathf.Clamp01(
            Vector3.Dot(center - start, segment) / segment.sqrMagnitude);
        Vector3 closestPoint = start + (segment * fraction);

        if ((center - closestPoint).sqrMagnitude >
            definition.ProjectileHitRadius * definition.ProjectileHitRadius)
        {
            return false;
        }

        hitDistance = segmentLength * fraction;
        return true;
    }

    public void TakeDamageOnMaster(int damage, int defeatingActorNumber)
    {
        if (!PhotonNetwork.IsMasterClient || !IsAlive || damage <= 0)
        {
            return;
        }

        currentHealth = Mathf.Max(0, currentHealth - damage);
        UpdateHealthBar();

        if (!IsAlive)
        {
            world.DestroyMonsterOnMaster(monsterId, defeatingActorNumber);
            return;
        }

        hitSequence++;
        TriggerHitAnimation();
        world.PlayWorldSoundOnMaster(AudioCue.EnemyGotHit);
        SendState(true);
    }

    public void BeginDeath(float deathBodyDestroyDelay)
    {
        if (isDying)
        {
            return;
        }

        isDying = true;
        currentHealth = 0;
        isJumping = false;
        ClearSurfacePath();

        if (PhotonNetwork.IsMasterClient)
        {
            world.PlayWorldSoundOnMaster(AudioCue.EnemyDie);
        }

        SetRunningAnimation(false);
        TriggerDeathAnimation();

        if (healthBar != null)
        {
            healthBar.gameObject.SetActive(false);
        }

        Destroy(gameObject, Mathf.Max(0f, deathBodyDestroyDelay));
    }

    private GameObject CreateVisual(GameObject visualPrefab)
    {
        if (visualPrefab != null)
        {
            GameObject visualInstance = Instantiate(visualPrefab, transform);
            visualInstance.transform.localPosition = Vector3.zero;
            visualInstance.transform.localRotation = Quaternion.identity;

            foreach (Collider collider in visualInstance.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = false;
            }

            return visualInstance;
        }

        GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        visual.name = "Visual";
        visual.transform.SetParent(transform, false);
        visual.transform.localScale = new Vector3(0.65f, 0.65f, 0.65f);
        Destroy(visual.GetComponent<Collider>());
        visual.GetComponent<Renderer>().material.color = new Color(0.85f, 0.15f, 0.15f);
        return visual;
    }

    private void Update()
    {
        if (isDying)
        {
            return;
        }

        if (!PhotonNetwork.IsMasterClient)
        {
            UpdateRemoteMonster();
            return;
        }

        UpdateAuthoritativeMonster();
    }

    private void UpdateRemoteMonster()
    {
        Vector3 movement = networkPosition - transform.position;
        transform.position = Vector3.Lerp(
            transform.position,
            networkPosition,
            Time.deltaTime * RemotePositionLerpSpeed);
        AlignToSurface(movement, networkSurfaceNormal, RemotePositionLerpSpeed);
    }

    private void UpdateAuthoritativeMonster()
    {
        if (isJumping)
        {
            UpdateJump();
            SynchronizePositionWhenDue();
            return;
        }

        PlayerStats target = FindDiscoveringPlayer();

        if (target == null)
        {
            ClearSurfacePath();
            SetRunningAnimation(false);
            SynchronizePositionWhenDue();
            return;
        }

        if (CanAttack(target))
        {
            ClearSurfacePath();
            FaceTarget(target.transform.position);
            SetRunningAnimation(false);

            if (Time.time >= nextAttackTime)
            {
                target.TakeDamageOnMaster(definition.AttackDamage);
                nextAttackTime = Time.time + definition.AttackCooldown;
                attackSequence++;
                TriggerAttackAnimation();
                world.PlayWorldSoundOnMaster(AudioCue.EnemyAttack);
                SendState(true);
            }

            SynchronizePositionWhenDue();
            return;
        }

        if (TryStartJumpToPlayer(target))
        {
            SynchronizePositionWhenDue();
            return;
        }

        MoveAcrossVoxelSurfacesToTarget(target);
        SynchronizePositionWhenDue();
    }

    private PlayerStats FindDiscoveringPlayer()
    {
        if (targetActorNumber <= 0)
        {
            return null;
        }

        PlayerStats target = PlayerStats.FindForActorNumber(targetActorNumber);
        return target != null && target.IsAlive ? target : null;
    }

    private bool CanAttack(PlayerStats target)
    {
        QuestionRoundManager roundManager = QuestionRoundManager.Instance;

        if (roundManager != null && roundManager.ShouldPauseEnemyAttacksFor(target))
        {
            return false;
        }

        Vector3 rayOrigin = transform.position + (currentSurfaceNormal * 0.1f);
        CharacterController playerController = target.GetComponent<CharacterController>();
        Vector3 targetPoint = playerController != null && playerController.enabled
            ? playerController.ClosestPoint(rayOrigin)
            : target.transform.position + (Vector3.up * 0.8f);

        if (Vector3.Distance(rayOrigin, targetPoint) > definition.AttackDistance)
        {
            return false;
        }

        Vector3 segment = targetPoint - rayOrigin;
        float segmentLength = segment.magnitude;

        if (segmentLength <= Mathf.Epsilon)
        {
            return true;
        }

        foreach (RaycastHit hit in Physics.RaycastAll(
                     rayOrigin,
                     segment / segmentLength,
                     segmentLength,
                     ~0,
                     QueryTriggerInteraction.Ignore))
        {
            if (hit.collider != null && hit.collider.GetComponentInParent<EarthVoxel>() != null)
            {
                return false;
            }
        }

        return true;
    }

    private bool TryStartJumpToPlayer(PlayerStats target)
    {
        if (Time.time < nextJumpTime || !world.TryGetSpiderSurfaceWaypoint(
                transform.position,
                definition.SurfaceOffset,
                out SpiderSurfaceWaypoint currentSurface) ||
            Vector3.Distance(transform.position, currentSurface.Position) > definition.SurfaceSnapDistance ||
            !world.TryGetSpiderJumpLanding(
                target.transform.position,
                definition.SurfaceOffset,
                out SpiderSurfaceWaypoint landingSurface))
        {
            return false;
        }

        Vector3 horizontalDifference = landingSurface.Position - transform.position;
        horizontalDifference.y = 0f;
        float horizontalDistance = horizontalDifference.magnitude;
        float verticalDistance = Mathf.Abs(landingSurface.Position.y - transform.position.y);
        float minimumJumpDistance = Mathf.Max(0.5f, definition.AttackDistance * 0.75f);

        if (horizontalDistance < minimumJumpDistance ||
            horizontalDistance > definition.MaximumJumpHorizontalDistance ||
            verticalDistance > definition.MaximumJumpVerticalDistance ||
            !world.IsSpiderJumpArcClear(
                transform.position,
                landingSurface.Position,
                definition.JumpArcHeight,
                definition.JumpClearanceRadius))
        {
            return false;
        }

        isJumping = true;
        jumpStartTime = Time.time;
        jumpStartPosition = transform.position;
        jumpLandingPosition = landingSurface.Position;
        jumpLandingSurfaceNormal = landingSurface.SurfaceNormal;
        jumpLandingSurfaceFaceId = landingSurface.FaceId;
        nextJumpTime = Time.time + definition.JumpCooldown;
        ClearSurfacePath();
        SetRunningAnimation(false);
        world.PlayWorldSoundOnMaster(AudioCue.EnemyJump);
        return true;
    }

    private void UpdateJump()
    {
        float progress = Mathf.Clamp01((Time.time - jumpStartTime) / definition.JumpDuration);
        Vector3 previousPosition = transform.position;
        transform.position = Vector3.Lerp(jumpStartPosition, jumpLandingPosition, progress) +
            (Vector3.up * (4f * definition.JumpArcHeight * progress * (1f - progress)));
        currentSurfaceNormal = progress >= 1f
            ? NormalizeSurfaceNormal(jumpLandingSurfaceNormal)
            : Vector3.up;
        AlignToSurface(
            transform.position - previousPosition,
            currentSurfaceNormal,
            definition.SurfaceRotationSpeed);

        if (progress < 1f)
        {
            return;
        }

        transform.position = jumpLandingPosition;
        currentSurfaceNormal = NormalizeSurfaceNormal(jumpLandingSurfaceNormal);
        currentSurfaceFaceId = jumpLandingSurfaceFaceId;
        isJumping = false;
        ClearSurfacePath();
    }

    private void MoveAcrossVoxelSurfacesToTarget(PlayerStats target)
    {
        if (ShouldRebuildSurfacePath(target))
        {
            if (!world.TryBuildSpiderSurfacePath(
                    transform.position,
                    target.transform.position,
                    currentSurfaceFaceId,
                    definition.SurfaceOffset,
                    surfacePath,
                    out int resolvedStartFaceId,
                    out SpiderSurfaceWaypoint targetSurface))
            {
                ClearSurfacePath();
                surfacePathNavigationVersion = world.SpiderSurfaceNavigationVersion;
                nextSurfacePathReplanTime = Time.time + definition.SurfacePathReplanInterval;
                SetRunningAnimation(false);
                return;
            }

            currentSurfaceFaceId = resolvedStartFaceId;
            surfacePathWaypointIndex = 0;
            surfacePathNavigationVersion = world.SpiderSurfaceNavigationVersion;
            surfacePathTargetFaceId = targetSurface.FaceId;
            nextSurfacePathReplanTime = Time.time + definition.SurfacePathReplanInterval;
        }

        float remainingMovementDistance = definition.MovementSpeed * Time.deltaTime;
        bool moved = false;

        while (remainingMovementDistance > Mathf.Epsilon &&
            surfacePathWaypointIndex < surfacePath.Count)
        {
            SpiderSurfaceWaypoint waypoint = surfacePath[surfacePathWaypointIndex];
            Vector3 segment = waypoint.Position - transform.position;
            float segmentDistance = segment.magnitude;

            if (segmentDistance <= WaypointArrivalDistance)
            {
                transform.position = waypoint.Position;
                currentSurfaceNormal = NormalizeSurfaceNormal(waypoint.SurfaceNormal);
                currentSurfaceFaceId = waypoint.FaceId;
                surfacePathWaypointIndex++;
                continue;
            }

            float movementDistance = Mathf.Min(remainingMovementDistance, segmentDistance);
            Vector3 movementDirection = segment / segmentDistance;
            transform.position += movementDirection * movementDistance;
            currentSurfaceNormal = NormalizeSurfaceNormal(waypoint.SurfaceNormal);
            AlignToSurface(
                movementDirection,
                currentSurfaceNormal,
                definition.SurfaceRotationSpeed);
            remainingMovementDistance -= movementDistance;
            moved = true;
        }

        if (surfacePathWaypointIndex >= surfacePath.Count)
        {
            nextSurfacePathReplanTime = Time.time + definition.SurfacePathReplanInterval;
        }

        SetRunningAnimation(moved);
    }

    private void FaceTarget(Vector3 targetPosition)
    {
        Vector3 surfaceDirection = Vector3.ProjectOnPlane(
            targetPosition - transform.position,
            currentSurfaceNormal);

        AlignToSurface(
            surfaceDirection,
            currentSurfaceNormal,
            definition.SurfaceRotationSpeed);
    }

    private bool ShouldRebuildSurfacePath(PlayerStats target)
    {
        if (surfacePathNavigationVersion != world.SpiderSurfaceNavigationVersion)
        {
            return true;
        }

        if (Time.time < nextSurfacePathReplanTime)
        {
            return false;
        }

        if (surfacePath.Count == 0 || surfacePathWaypointIndex >= surfacePath.Count)
        {
            return true;
        }

        nextSurfacePathReplanTime = Time.time + definition.SurfacePathReplanInterval;

        return !world.TryGetSpiderPlayerSurfaceWaypoint(
                   target.transform.position,
                   definition.SurfaceOffset,
                   out SpiderSurfaceWaypoint targetSurface) ||
            targetSurface.FaceId != surfacePathTargetFaceId;
    }

    private void ClearSurfacePath()
    {
        surfacePath.Clear();
        surfacePathWaypointIndex = 0;
        surfacePathNavigationVersion = -1;
        surfacePathTargetFaceId = -1;
    }

    private void AlignToSurface(Vector3 movementDirection, Vector3 surfaceNormal, float rotationSpeed)
    {
        Vector3 normalizedSurfaceNormal = NormalizeSurfaceNormal(surfaceNormal);
        Vector3 tangentDirection = Vector3.ProjectOnPlane(
            movementDirection,
            normalizedSurfaceNormal);

        if (tangentDirection.sqrMagnitude <= Mathf.Epsilon)
        {
            tangentDirection = Vector3.ProjectOnPlane(transform.forward, normalizedSurfaceNormal);
        }

        if (tangentDirection.sqrMagnitude <= Mathf.Epsilon)
        {
            return;
        }

        Quaternion targetRotation = Quaternion.LookRotation(
            tangentDirection.normalized,
            normalizedSurfaceNormal);
        transform.rotation = Quaternion.Slerp(
            transform.rotation,
            targetRotation,
            Time.deltaTime * Mathf.Max(1f, rotationSpeed));
    }

    private static Vector3 NormalizeSurfaceNormal(Vector3 surfaceNormal)
    {
        return surfaceNormal.sqrMagnitude > Mathf.Epsilon
            ? surfaceNormal.normalized
            : Vector3.up;
    }

    private void SynchronizePositionWhenDue()
    {
        if (Time.time >= nextPositionSyncTime)
        {
            SendState(false);
            nextPositionSyncTime = Time.time + PositionSyncInterval;
        }
    }

    private void SendState(bool reliable)
    {
        networkPosition = transform.position;
        world.SendMonsterState(
            monsterId,
            networkPosition,
            currentHealth,
            isRunning,
            attackSequence,
            hitSequence,
            currentSurfaceNormal,
            reliable);
    }

    private void CacheAnimationParameters()
    {
        if (animator == null)
        {
            return;
        }

        foreach (AnimatorControllerParameter parameter in animator.parameters)
        {
            hasRunningParameter |= parameter.type == AnimatorControllerParameterType.Bool &&
                parameter.name == definition.RunningBoolParameter;
            hasAttackTrigger |= parameter.type == AnimatorControllerParameterType.Trigger &&
                parameter.name == definition.AttackTriggerParameter;
            hasHitTrigger |= parameter.type == AnimatorControllerParameterType.Trigger &&
                parameter.name == definition.HitTriggerParameter;
            hasDeathTrigger |= parameter.type == AnimatorControllerParameterType.Trigger &&
                parameter.name == definition.DeathTriggerParameter;
        }
    }

    private void SetRunningAnimation(bool running)
    {
        isRunning = running;

        if (animator != null && hasRunningParameter)
        {
            animator.SetBool(definition.RunningBoolParameter, running);
        }
    }

    private void TriggerAttackAnimation()
    {
        if (animator != null && hasAttackTrigger)
        {
            animator.SetTrigger(definition.AttackTriggerParameter);
        }
    }

    private void TriggerHitAnimation()
    {
        if (animator != null && hasHitTrigger)
        {
            animator.SetTrigger(definition.HitTriggerParameter);
        }
    }

    private void TriggerDeathAnimation()
    {
        if (animator != null && hasDeathTrigger)
        {
            animator.SetTrigger(definition.DeathTriggerParameter);
        }
    }

    private void UpdateHealthBar()
    {
        if (healthBar != null && definition != null)
        {
            healthBar.SetNormalizedHealth((float)currentHealth / definition.MaximumHealth);
        }
    }

    private void OnDestroy()
    {
        if (world != null)
        {
            world.NotifyMonsterBodyDestroyed(monsterId, this);
        }
    }
}