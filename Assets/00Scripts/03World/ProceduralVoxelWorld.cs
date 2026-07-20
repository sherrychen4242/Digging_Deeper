using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.Rendering;
using EventData = ExitGames.Client.Photon.EventData;
using Hashtable = ExitGames.Client.Photon.Hashtable;
using SendOptions = ExitGames.Client.Photon.SendOptions;

public enum VoxelContent : byte
{
    Plain = 0,
    Monster = 1,
    Potion = 2,
    Diamonds = 3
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
}

public sealed class ProceduralVoxelWorld : MonoBehaviourPunCallbacks, IOnEventCallback
{
    public const string WorldSeedPropertyKey = "WorldSeed";

    private const int VoxelDestructionEnergyCost = 20;
    private const float SurfacePointBias = 0.01f;

    public static ProceduralVoxelWorld Instance { get; private set; }

    [Header("World Shape")]
    [SerializeField] private int worldSize = 100;
    [SerializeField] private int chunkSize = 10;
    [SerializeField] private Vector3 worldOrigin = new Vector3(-50f, 0f, -50f);
    [SerializeField] private GameObject earthCubePrefab;
    [SerializeField] private Material cubeMaterial;

    [Header("Prefabs & Effects")]
    [SerializeField] private GameObject monsterPrefab;
    [SerializeField] private GameObject potionPrefab;
    [SerializeField] private GameObject diamondPrefab;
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

    [Header("Monster")]
    [SerializeField] private float monsterMoveSpeed = 2f;
    [SerializeField] private float monsterAttackDistance = 1.25f;
    [SerializeField] private float monsterAttackInterval = 1f;
    [SerializeField] private int monsterDamage = 10;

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

    private readonly Dictionary<Vector3Int, VoxelChunk> chunks = new Dictionary<Vector3Int, VoxelChunk>();
    private readonly HashSet<int> destroyedVoxelIds = new HashSet<int>();
    private readonly Dictionary<int, RewardState> rewards = new Dictionary<int, RewardState>();
    private readonly Dictionary<int, WorldRewardPickup> rewardObjects = new Dictionary<int, WorldRewardPickup>();
    private readonly Dictionary<int, WorldMonster> monsters = new Dictionary<int, WorldMonster>();

    private Coroutine generationRoutine;
    private Material generatedCubeMaterial;
    private int worldSeed;
    private bool hasWorldSeed;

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

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        if (generatedCubeMaterial != null)
        {
            Destroy(generatedCubeMaterial);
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
        if (!IsGenerated || !IsVoxelPresent(voxelPosition))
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

        if (hit.collider == null || hit.collider.GetComponent<VoxelChunk>() == null)
        {
            return false;
        }

        Vector3 localPoint = transform.InverseTransformPoint(
            hit.point - (hit.normal * SurfacePointBias));

        voxelPosition = new Vector3Int(
            Mathf.FloorToInt(localPoint.x),
            Mathf.FloorToInt(localPoint.y),
            Mathf.FloorToInt(localPoint.z));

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
        localPosition.y = worldSize + 1.1f;
        localPosition.z = Mathf.Clamp(localPosition.z, 0.5f, worldSize - 0.5f);
        return transform.TransformPoint(localPosition);
    }

    public VoxelContent GetVoxelContent(Vector3Int voxelPosition)
    {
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
        generationRoutine = StartCoroutine(GenerateWorld());
    }

    private IEnumerator GenerateWorld()
    {
        int chunksPerAxis = Mathf.CeilToInt(worldSize / (float)chunkSize);
        int chunksBuiltThisFrame = 0;

        for (int x = 0; x < chunksPerAxis; x++)
        {
            for (int y = 0; y < chunksPerAxis; y++)
            {
                for (int z = 0; z < chunksPerAxis; z++)
                {
                    Vector3Int chunkPosition = new Vector3Int(x, y, z);
                    CreateChunk(chunkPosition);
                    chunksBuiltThisFrame++;

                    if (chunksBuiltThisFrame >= 16)
                    {
                        chunksBuiltThisFrame = 0;
                        yield return null;
                    }
                }
            }
        }

        IsGenerated = true;
        generationRoutine = null;
    }

    private void CreateChunk(Vector3Int chunkPosition)
    {
        GameObject chunkObject = new GameObject(
            $"VoxelChunk_{chunkPosition.x}_{chunkPosition.y}_{chunkPosition.z}");
        chunkObject.layer = gameObject.layer;
        chunkObject.transform.SetParent(transform, false);
        chunkObject.transform.localPosition = (Vector3)(chunkPosition * chunkSize);

        VoxelChunk chunk = chunkObject.AddComponent<VoxelChunk>();
        chunk.Initialize(this, chunkPosition, chunkSize, GetCubeMaterial());
        chunks.Add(chunkPosition, chunk);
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

        SpawnEarthDestroyEffect(GetVoxelCenter(voxelPosition));
        RebuildAffectedChunks(voxelPosition);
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
                    10,
                    GetVoxelCenter(voxelPosition));
                break;
            case VoxelContent.Diamonds:
                SpawnReward(
                    GetVoxelId(voxelPosition),
                    VoxelContent.Diamonds,
                    GetDiamondAmount(voxelPosition),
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
        if (!PhotonNetwork.IsMasterClient || !rewards.TryGetValue(rewardId, out RewardState reward))
        {
            return;
        }

        PlayerStats playerStats = PlayerStats.FindForActorNumber(actorNumber);

        if (playerStats == null || !playerStats.IsAlive ||
            Vector3.Distance(playerStats.transform.position, reward.Position) > pickupMagnetDistance)
        {
            return;
        }

        if (reward.Content == VoxelContent.Potion)
        {
            playerStats.RestoreHealthOnMaster(reward.Amount);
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

    private void RebuildAffectedChunks(Vector3Int voxelPosition)
    {
        RebuildChunkContaining(voxelPosition);
        RebuildChunkContaining(voxelPosition + Vector3Int.right);
        RebuildChunkContaining(voxelPosition + Vector3Int.left);
        RebuildChunkContaining(voxelPosition + Vector3Int.up);
        RebuildChunkContaining(voxelPosition + Vector3Int.down);
        RebuildChunkContaining(voxelPosition + new Vector3Int(0, 0, 1));
        RebuildChunkContaining(voxelPosition + new Vector3Int(0, 0, -1));
    }

    private void RebuildChunkContaining(Vector3Int voxelPosition)
    {
        if (!IsInBounds(voxelPosition))
        {
            return;
        }

        Vector3Int chunkPosition = new Vector3Int(
            voxelPosition.x / chunkSize,
            voxelPosition.y / chunkSize,
            voxelPosition.z / chunkSize);

        if (chunks.TryGetValue(chunkPosition, out VoxelChunk chunk))
        {
            chunk.Rebuild();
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

    private bool IsInBounds(Vector3Int voxelPosition)
    {
        return voxelPosition.x >= 0 && voxelPosition.x < worldSize &&
            voxelPosition.y >= 0 && voxelPosition.y < worldSize &&
            voxelPosition.z >= 0 && voxelPosition.z < worldSize;
    }

    private Material GetCubeMaterial()
    {
        if (cubeMaterial != null)
        {
            return cubeMaterial;
        }

        if (earthCubePrefab != null)
        {
            Renderer prefabRenderer = earthCubePrefab.GetComponentInChildren<Renderer>();

            if (prefabRenderer != null && prefabRenderer.sharedMaterial != null)
            {
                return prefabRenderer.sharedMaterial;
            }
        }

        if (generatedCubeMaterial == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");

            if (shader == null)
            {
                shader = Shader.Find("Standard");
            }

            generatedCubeMaterial = new Material(shader)
            {
                color = new Color(0.39f, 0.28f, 0.16f)
            };
        }

        return generatedCubeMaterial;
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
        destroyedVoxelIds.Clear();
        rewards.Clear();

        foreach (VoxelChunk chunk in chunks.Values)
        {
            if (chunk != null)
            {
                Destroy(chunk.gameObject);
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

        chunks.Clear();
        rewardObjects.Clear();
        monsters.Clear();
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
public sealed class VoxelChunk : MonoBehaviour
{
    private static readonly Vector3Int[] NeighborOffsets =
    {
        Vector3Int.right,
        Vector3Int.left,
        Vector3Int.up,
        Vector3Int.down,
        new Vector3Int(0, 0, 1),
        new Vector3Int(0, 0, -1)
    };

    private static readonly Vector3[] FaceNormals =
    {
        Vector3.right,
        Vector3.left,
        Vector3.up,
        Vector3.down,
        Vector3.forward,
        Vector3.back
    };

    private static readonly Vector3[,] FaceVertices =
    {
        { new Vector3(1f, 0f, 0f), new Vector3(1f, 1f, 0f), new Vector3(1f, 1f, 1f), new Vector3(1f, 0f, 1f) },
        { new Vector3(0f, 0f, 1f), new Vector3(0f, 1f, 1f), new Vector3(0f, 1f, 0f), new Vector3(0f, 0f, 0f) },
        { new Vector3(0f, 1f, 0f), new Vector3(0f, 1f, 1f), new Vector3(1f, 1f, 1f), new Vector3(1f, 1f, 0f) },
        { new Vector3(0f, 0f, 1f), new Vector3(0f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(1f, 0f, 1f) },
        { new Vector3(1f, 0f, 1f), new Vector3(1f, 1f, 1f), new Vector3(0f, 1f, 1f), new Vector3(0f, 0f, 1f) },
        { new Vector3(0f, 0f, 0f), new Vector3(0f, 1f, 0f), new Vector3(1f, 1f, 0f), new Vector3(1f, 0f, 0f) }
    };

    private readonly List<Vector3> vertices = new List<Vector3>();
    private readonly List<Vector3> normals = new List<Vector3>();
    private readonly List<int> triangles = new List<int>();

    private ProceduralVoxelWorld world;
    private Vector3Int chunkPosition;
    private int chunkSize;
    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private MeshCollider meshCollider;
    private Mesh mesh;

    public void Initialize(
        ProceduralVoxelWorld owningWorld,
        Vector3Int position,
        int size,
        Material material)
    {
        world = owningWorld;
        chunkPosition = position;
        chunkSize = size;

        meshFilter = gameObject.AddComponent<MeshFilter>();
        meshRenderer = gameObject.AddComponent<MeshRenderer>();
        meshCollider = gameObject.AddComponent<MeshCollider>();
        meshRenderer.sharedMaterial = material;

        mesh = new Mesh
        {
            name = $"VoxelChunkMesh_{position.x}_{position.y}_{position.z}",
            indexFormat = IndexFormat.UInt32
        };

        meshFilter.sharedMesh = mesh;
        Rebuild();
    }

    public void Rebuild()
    {
        vertices.Clear();
        normals.Clear();
        triangles.Clear();

        Vector3Int chunkStart = chunkPosition * chunkSize;
        int maximumX = Mathf.Min(chunkStart.x + chunkSize, world.WorldSize);
        int maximumY = Mathf.Min(chunkStart.y + chunkSize, world.WorldSize);
        int maximumZ = Mathf.Min(chunkStart.z + chunkSize, world.WorldSize);

        for (int x = chunkStart.x; x < maximumX; x++)
        {
            for (int y = chunkStart.y; y < maximumY; y++)
            {
                for (int z = chunkStart.z; z < maximumZ; z++)
                {
                    Vector3Int voxelPosition = new Vector3Int(x, y, z);

                    if (!world.IsVoxelPresent(voxelPosition))
                    {
                        continue;
                    }

                    Vector3 localVoxelPosition = voxelPosition - chunkStart;

                    for (int faceIndex = 0; faceIndex < NeighborOffsets.Length; faceIndex++)
                    {
                        if (!world.IsVoxelPresent(voxelPosition + NeighborOffsets[faceIndex]))
                        {
                            AddFace(localVoxelPosition, faceIndex);
                        }
                    }
                }
            }
        }

        mesh.Clear();

        if (vertices.Count == 0)
        {
            meshCollider.sharedMesh = null;
            meshRenderer.enabled = false;
            return;
        }

        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();

        meshCollider.sharedMesh = null;
        meshCollider.sharedMesh = mesh;
        meshRenderer.enabled = true;
    }

    private void AddFace(Vector3 localVoxelPosition, int faceIndex)
    {
        int vertexStartIndex = vertices.Count;

        for (int vertexIndex = 0; vertexIndex < 4; vertexIndex++)
        {
            vertices.Add(localVoxelPosition + FaceVertices[faceIndex, vertexIndex]);
            normals.Add(FaceNormals[faceIndex]);
        }

        triangles.Add(vertexStartIndex);
        triangles.Add(vertexStartIndex + 1);
        triangles.Add(vertexStartIndex + 2);
        triangles.Add(vertexStartIndex);
        triangles.Add(vertexStartIndex + 2);
        triangles.Add(vertexStartIndex + 3);
    }

    private void OnDestroy()
    {
        if (mesh != null)
        {
            Destroy(mesh);
        }
    }
}

public sealed class WorldRewardPickup : MonoBehaviour
{
    private const float VisualScale = 0.35f;

    private ProceduralVoxelWorld world;
    private int rewardId;
    private bool collectionRequested;

    public void Initialize(
        ProceduralVoxelWorld owningWorld,
        int id,
        VoxelContent content,
        Vector3 position,
        GameObject visualPrefab)
    {
        world = owningWorld;
        rewardId = id;
        transform.position = position;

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
        if (collectionRequested || PlayerStats.LocalPlayer == null || !PlayerStats.LocalPlayer.IsAlive)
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

        collectionRequested = true;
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