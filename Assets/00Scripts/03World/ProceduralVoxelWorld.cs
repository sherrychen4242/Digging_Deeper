using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using EventData = ExitGames.Client.Photon.EventData;
using Hashtable = ExitGames.Client.Photon.Hashtable;
using SendOptions = ExitGames.Client.Photon.SendOptions;

public enum VoxelContent : byte
{
    Plain = 0,
    Monster = 1,
    Potion = 2,
    Diamonds = 3,
    MagicOrb = 4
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
}

public sealed class ProceduralVoxelWorld : MonoBehaviourPunCallbacks, IOnEventCallback
{
    public const string WorldSeedPropertyKey = "WorldSeed";

    private const int VoxelDestructionEnergyCost = 20;
    private const float SurfacePointBias = 0.01f;
    private const int MagicOrbRegionSize = 5;
    private const int MagicOrbSeedSalt = 417;
    private const int DeveloperMagicOrbRewardId = -1;

    public static ProceduralVoxelWorld Instance { get; private set; }

    [Header("World Shape")]
    [SerializeField] private int worldSize = 50;
    [SerializeField] private int chunkSize = 10;
    [SerializeField] private Vector3 worldOrigin = new Vector3(-25f, 0f, -25f);
    [SerializeField] private GameObject earthCubePrefab;

    [Header("Prefabs & Effects")]
    [SerializeField] private GameObject monsterPrefab;
    [SerializeField] private GameObject potionPrefab;
    [SerializeField] private GameObject diamondPrefab;
    [SerializeField] private GameObject magicOrbPrefab;
    [SerializeField] private GameObject earthDestroyParticleEffectPrefab;
    [SerializeField] private float earthDestroyEffectFallbackLifetime = 4f;

    [Header("Cube Contents")]
    [SerializeField, Range(0, 100)] private int monsterChancePercent = 2;
    [SerializeField, Range(0, 100)] private int potionChancePercent = 3;
    [SerializeField, Range(0, 100)] private int diamondChancePercent = 10;

    [Header("Interaction")]
    [SerializeField] private float maximumDestroyDistance = 5f;
    [SerializeField] private float pickupDistance = 2f;
    [SerializeField] private float pickupMagnetDistance = 3f;
    [SerializeField] private float pickupMagnetMoveSpeed = 11f;
    [SerializeField] private float spawnHeightAboveGround = 2.5f;

    [Header("Monster")]
    [SerializeField] private float monsterMoveSpeed = 2f;
    [SerializeField] private float monsterAttackDistance = 1.25f;
    [SerializeField] private float monsterAttackInterval = 1f;
    [SerializeField] private int monsterDamage = 10;

    [Header("Match End")]
    [SerializeField, Min(1f)] private float matchSummaryDuration = 10f;

    [Header("Developer Shortcuts")]
    [SerializeField] private bool enableResetSavedProgressShortcut;
    [SerializeField] private bool enableMagicOrbAtOriginShortcut;

    public int WorldSize => worldSize;
    public int VoxelDestructionCost => VoxelDestructionEnergyCost;
    public float PickupDistance => pickupDistance;
    public float PickupMagnetDistance => pickupMagnetDistance;
    public float PickupMagnetMoveSpeed => pickupMagnetMoveSpeed;
    public float MonsterMoveSpeed => monsterMoveSpeed;
    public float MonsterAttackDistance => monsterAttackDistance;
    public float MonsterAttackInterval => monsterAttackInterval;
    public int MonsterDamage => monsterDamage;
    public bool IsGenerated { get; private set; }

    private GameObject[] earthVoxelObjects;
    private readonly HashSet<int> destroyedVoxelIds = new HashSet<int>();
    private readonly Dictionary<int, RewardState> rewards = new Dictionary<int, RewardState>();
    private readonly Dictionary<int, WorldRewardPickup> rewardObjects = new Dictionary<int, WorldRewardPickup>();
    private readonly Dictionary<int, WorldMonster> monsters = new Dictionary<int, WorldMonster>();

    private Coroutine generationRoutine;
    private Coroutine matchEndRoutine;
    private int worldSeed;
    private bool hasWorldSeed;
    private Vector3Int magicOrbVoxelPosition;
    private bool hasMagicOrbVoxel;
    private bool isMatchFinished;

    private struct RewardState
    {
        public VoxelContent Content;
        public int Amount;
        public Vector3 Position;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        transform.position = worldOrigin;
        worldSize = Mathf.Max(1, worldSize);
        chunkSize = Mathf.Clamp(chunkSize, 1, worldSize);
    }

    private void Start()
    {
        InitializeForCurrentRoom();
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
            EnsureWorldSeed();
        }
    }

    public override void OnRoomPropertiesUpdate(Hashtable propertiesThatChanged)
    {
        if (!propertiesThatChanged.TryGetValue(WorldSeedPropertyKey, out object seedValue))
        {
            return;
        }

        BeginGeneration((int)seedValue);
    }

    public void InitializeForCurrentRoom()
    {
        if (!PhotonNetwork.InRoom)
        {
            return;
        }

        EnsureWorldSeed();

        if (PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(WorldSeedPropertyKey, out object seedValue))
        {
            BeginGeneration((int)seedValue);
        }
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
            return hit.point + (Vector3.up * spawnHeightAboveGround);
        }

        // Fallback when no voxel is hit: stay close to the expected surface
        // so the controller does not tunnel through colliders after a long fall.
        localPosition.y = (worldSize - 0.5f) + spawnHeightAboveGround;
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

        if (contentRoll < monsterChancePercent + potionChancePercent)
        {
            return VoxelContent.Potion;
        }

        if (contentRoll < monsterChancePercent + potionChancePercent + diamondChancePercent)
        {
            return VoxelContent.Diamonds;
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

    public void SendMonsterState(int monsterId, Vector3 position)
    {
        if (!PhotonNetwork.IsMasterClient)
        {
            return;
        }

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.MonsterState,
            new object[] { monsterId, position },
            new RaiseEventOptions { Receivers = ReceiverGroup.Others },
            SendOptions.SendUnreliable);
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
            case GameplayEventCodes.MatchFinished:
                HandleMatchFinished(photonEvent.CustomData);
                break;
            case GameplayEventCodes.RequestDeveloperMagicOrbAtOrigin:
                HandleDeveloperMagicOrbRequest();
                break;
        }
    }

    private void EnsureWorldSeed()
    {
        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient)
        {
            return;
        }

        if (PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(WorldSeedPropertyKey, out object seedValue))
        {
            BeginGeneration((int)seedValue);
            return;
        }

        int seed = Random.Range(1, int.MaxValue);
        PhotonNetwork.CurrentRoom.SetCustomProperties(
            new Hashtable { { WorldSeedPropertyKey, seed } });
        BeginGeneration(seed);
    }

    private void BeginGeneration(int seed)
    {
        if (hasWorldSeed && worldSeed == seed &&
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

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.VoxelDestroyed,
            new object[] { voxelPosition.x, voxelPosition.y, voxelPosition.z },
            new RaiseEventOptions { Receivers = ReceiverGroup.Others },
            SendOptions.SendReliable);

        SpawnVoxelContent(voxelPosition);
    }

    private void ApplyDestroyedVoxel(Vector3Int voxelPosition)
    {
        if (!IsInBounds(voxelPosition) || !destroyedVoxelIds.Add(GetVoxelId(voxelPosition)))
        {
            return;
        }

        DestroyEarthVoxel(voxelPosition);
        SpawnEarthDestroyEffect(GetVoxelCenter(voxelPosition));
    }

    private void SpawnVoxelContent(Vector3Int voxelPosition)
    {
        VoxelContent content = GetVoxelContent(voxelPosition);

        switch (content)
        {
            case VoxelContent.Monster:
                SpawnMonster(GetVoxelId(voxelPosition), GetVoxelCenter(voxelPosition));
                break;
            case VoxelContent.Potion:
                SpawnReward(
                    GetVoxelId(voxelPosition),
                    VoxelContent.Potion,
                    1,
                    GetVoxelCenter(voxelPosition));
                break;
            case VoxelContent.Diamonds:
                SpawnReward(
                    GetVoxelId(voxelPosition),
                    VoxelContent.Diamonds,
                    GetDiamondAmount(voxelPosition),
                    GetVoxelCenter(voxelPosition));
                break;
            case VoxelContent.MagicOrb:
                SpawnReward(
                    GetVoxelId(voxelPosition),
                    VoxelContent.MagicOrb,
                    1,
                    GetVoxelCenter(voxelPosition));
                break;
        }
    }

    private void SpawnReward(int rewardId, VoxelContent content, int amount, Vector3 position)
    {
        RewardState reward = new RewardState
        {
            Content = content,
            Amount = amount,
            Position = position
        };

        rewards[rewardId] = reward;
        CreateRewardObject(rewardId, reward);

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.SpawnReward,
            new object[] { rewardId, (byte)content, amount, position },
            new RaiseEventOptions { Receivers = ReceiverGroup.Others },
            SendOptions.SendReliable);
    }

    private void SpawnMonster(int monsterId, Vector3 position)
    {
        CreateMonsterObject(monsterId, position);

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.SpawnMonster,
            new object[] { monsterId, position },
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

    private void TryCollectRewardOnMaster(int actorNumber, int rewardId)
    {
        if (!PhotonNetwork.IsMasterClient || isMatchFinished ||
            !rewards.TryGetValue(rewardId, out RewardState reward))
        {
            return;
        }

        PlayerStats playerStats = PlayerStats.FindForActorNumber(actorNumber);

        if (playerStats == null || !playerStats.IsAlive ||
            Vector3.Distance(playerStats.transform.position, reward.Position) > pickupMagnetDistance)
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

        if (reward.Content == VoxelContent.Potion)
        {
            playerStats.AddPotionsOnMaster(reward.Amount);
        }
        else if (reward.Content == VoxelContent.Diamonds)
        {
            playerStats.AddDiamondsOnMaster(reward.Amount);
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
        if (eventData is not object[] data || data.Length != 4)
        {
            return;
        }

        int rewardId = (int)data[0];
        RewardState reward = new RewardState
        {
            Content = (VoxelContent)(byte)data[1],
            Amount = (int)data[2],
            Position = (Vector3)data[3]
        };

        rewards[rewardId] = reward;
        CreateRewardObject(rewardId, reward);
    }

    private void HandleSpawnMonster(object eventData)
    {
        if (eventData is not object[] data || data.Length != 2)
        {
            return;
        }

        CreateMonsterObject((int)data[0], (Vector3)data[1]);
    }

    private void HandleMonsterState(object eventData)
    {
        if (eventData is not object[] data || data.Length != 2)
        {
            return;
        }

        int monsterId = (int)data[0];

        if (monsters.TryGetValue(monsterId, out WorldMonster monster))
        {
            monster.ApplyNetworkPosition((Vector3)data[1]);
        }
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
                entry[2] is not int diamondsFound || entry[3] is not int cubesDestroyed ||
                entry[4] is not int monstersDestroyed)
            {
                continue;
            }

            results.Add(new MatchResultEntry(
                actorNumber,
                playerName,
                diamondsFound,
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
        pickup.Initialize(this, rewardId, reward.Content, reward.Position, GetRewardPrefab(reward.Content));
        rewardObjects.Add(rewardId, pickup);
    }

    private void CreateMonsterObject(int monsterId, Vector3 position)
    {
        if (monsters.ContainsKey(monsterId))
        {
            return;
        }

        GameObject monsterObject = new GameObject($"Monster_{monsterId}");
        WorldMonster monster = monsterObject.AddComponent<WorldMonster>();
        monster.Initialize(this, monsterId, position, monsterPrefab);
        monsters.Add(monsterId, monster);
    }

    private GameObject GetRewardPrefab(VoxelContent content)
    {
        return content switch
        {
            VoxelContent.Potion => potionPrefab,
            VoxelContent.Diamonds => diamondPrefab,
            VoxelContent.MagicOrb => magicOrbPrefab,
            _ => null
        };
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

    private int GetDiamondAmount(Vector3Int voxelPosition)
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
            Vector3.zero);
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
            Player player = playerStats.photonView.Owner;

            if (player == null)
            {
                continue;
            }

            results.Add(new MatchResultEntry(
                player.ActorNumber,
                player.NickName,
                playerStats.DiamondsFoundThisMatch,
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
                entry.DiamondsFound,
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
        MatchSummaryOverlay.Show(summary);

        if (matchEndRoutine == null)
        {
            matchEndRoutine = StartCoroutine(ReturnToRoomAfterSummary());
        }
    }

    private IEnumerator ReturnToRoomAfterSummary()
    {
        yield return new WaitForSecondsRealtime(matchSummaryDuration);

        if (!PhotonNetwork.IsMasterClient || !PhotonNetwork.InRoom)
        {
            yield break;
        }

        PhotonNetwork.CurrentRoom.IsOpen = true;
        PhotonNetwork.CurrentRoom.IsVisible = true;
        PhotonNetwork.LoadLevel("MainMenu");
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
        destroyedVoxelIds.Clear();
        rewards.Clear();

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

        rewardObjects.Clear();
        monsters.Clear();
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
    private float nextCollectionRequestTime;

    public void Initialize(
        ProceduralVoxelWorld owningWorld,
        int id,
        VoxelContent content,
        Vector3 position,
        GameObject visualPrefab)
    {
        world = owningWorld;
        rewardId = id;
        this.content = content;
        transform.position = position;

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
                content == VoxelContent.Potion ? new Color(0.2f, 0.9f, 0.3f) : new Color(0.1f, 0.8f, 1f);
        }
    }

    private void Update()
    {
        if (PlayerStats.LocalPlayer == null || !PlayerStats.LocalPlayer.IsAlive)
        {
            return;
        }

        if (content == VoxelContent.MagicOrb && PlayerStats.LocalPlayer.HasUnlimitedResources)
        {
            return;
        }

        Transform localPlayerTransform = PlayerStats.LocalPlayer.transform;
        float distanceToPlayer = Vector3.Distance(transform.position, localPlayerTransform.position);

        if (distanceToPlayer <= world.PickupMagnetDistance)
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
}

public sealed class WorldMonster : MonoBehaviour
{
    private const float PositionSyncInterval = 0.1f;

    private ProceduralVoxelWorld world;
    private int monsterId;
    private Vector3 networkPosition;
    private float nextPositionSyncTime;
    private float nextAttackTime;

    public void Initialize(
        ProceduralVoxelWorld owningWorld,
        int id,
        Vector3 position,
        GameObject visualPrefab)
    {
        world = owningWorld;
        monsterId = id;
        transform.position = position;
        networkPosition = position;

        if (visualPrefab != null)
        {
            GameObject visualInstance = Instantiate(visualPrefab, transform);
            visualInstance.transform.localPosition = Vector3.zero;
            visualInstance.transform.localRotation = Quaternion.identity;

            Collider[] colliders = visualInstance.GetComponentsInChildren<Collider>();

            foreach (Collider collider in colliders)
            {
                collider.enabled = false;
            }
        }
        else
        {
            GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            visual.name = "Visual";
            visual.transform.SetParent(transform, false);
            visual.transform.localScale = new Vector3(0.65f, 0.65f, 0.65f);
            Destroy(visual.GetComponent<Collider>());
            visual.GetComponent<Renderer>().material.color = new Color(0.85f, 0.15f, 0.15f);
        }
    }

    public void ApplyNetworkPosition(Vector3 position)
    {
        networkPosition = position;
    }

    private void Update()
    {
        if (!PhotonNetwork.IsMasterClient)
        {
            transform.position = Vector3.Lerp(transform.position, networkPosition, Time.deltaTime * 12f);
            return;
        }

        PlayerStats target = FindNearestLivingPlayer();

        if (target == null)
        {
            return;
        }

        Vector3 targetPosition = target.transform.position;
        targetPosition.y = transform.position.y;
        transform.position = Vector3.MoveTowards(
            transform.position,
            targetPosition,
            world.MonsterMoveSpeed * Time.deltaTime);

        if (Vector3.Distance(transform.position, target.transform.position) <= world.MonsterAttackDistance &&
            Time.time >= nextAttackTime)
        {
            target.TakeDamageOnMaster(world.MonsterDamage);
            nextAttackTime = Time.time + world.MonsterAttackInterval;
        }

        if (Time.time >= nextPositionSyncTime)
        {
            networkPosition = transform.position;
            world.SendMonsterState(monsterId, networkPosition);
            nextPositionSyncTime = Time.time + PositionSyncInterval;
        }
    }

    private PlayerStats FindNearestLivingPlayer()
    {
        PlayerStats closestPlayer = null;
        float closestDistanceSquared = float.MaxValue;

        foreach (PlayerStats playerStats in FindObjectsByType<PlayerStats>(FindObjectsSortMode.None))
        {
            if (!playerStats.IsAlive)
            {
                continue;
            }

            float distanceSquared =
                (playerStats.transform.position - transform.position).sqrMagnitude;

            if (distanceSquared < closestDistanceSquared)
            {
                closestDistanceSquared = distanceSquared;
                closestPlayer = playerStats;
            }
        }

        return closestPlayer;
    }
}