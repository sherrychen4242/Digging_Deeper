using System.Collections;
using Photon.Pun;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class NetworkGameManager : MonoBehaviourPunCallbacks
{
    public static NetworkGameManager Instance { get; private set; }

    [Header("Player Spawning")]
    [SerializeField] private string playerPrefabName = "NetworkPlayer";
    [SerializeField] private Transform[] spawnPoints;

    private GameObject localPlayer;
    private ProceduralVoxelWorld proceduralWorld;
    private QuestionRoundManager questionRoundManager;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Start()
    {
        if (!PhotonNetwork.InRoom)
        {
            Debug.LogWarning(
                "GameScene was opened without joining a Photon room. " +
                "Returning to MainMenu.");

            SceneManager.LoadScene("MainMenu");
            return;
        }

        EnsureQuestionRoundManager();
        StartCoroutine(GenerateWorldAndSpawnPlayer());
    }

    public void LeaveGame()
    {
        if (PhotonNetwork.InRoom)
        {
            PhotonNetwork.LeaveRoom();
        }
        else
        {
            SceneManager.LoadScene("MainMenu");
        }
    }

    public override void OnLeftRoom()
    {
        SceneManager.LoadScene("MainMenu");
    }

    public Vector3 GetRandomRespawnPosition(Vector3 fallbackPosition)
    {
        if (spawnPoints != null && spawnPoints.Length > 0)
        {
            int firstIndex = Random.Range(0, spawnPoints.Length);

            for (int offset = 0; offset < spawnPoints.Length; offset++)
            {
                Transform spawnPoint = spawnPoints[(firstIndex + offset) % spawnPoints.Length];

                if (spawnPoint != null)
                {
                    return spawnPoint.position;
                }
            }
        }

        if (proceduralWorld != null)
        {
            return proceduralWorld.GetSafeSpawnPosition(fallbackPosition);
        }

        return fallbackPosition + (Vector3.up * 2f);
    }

    private void SpawnLocalPlayer()
    {
        if (localPlayer != null)
        {
            Debug.LogWarning("The local player has already been spawned.");
            return;
        }

        if (spawnPoints == null || spawnPoints.Length == 0)
        {
            Debug.LogError("No spawn points were assigned to NetworkGameManager.");
            return;
        }

        int spawnIndex = GetRandomizedSpawnIndex();

        Transform selectedSpawnPoint = spawnPoints[spawnIndex];
        Vector3 spawnPosition = selectedSpawnPoint.position;

        localPlayer = PhotonNetwork.Instantiate(
            playerPrefabName,
            spawnPosition,
            selectedSpawnPoint.rotation
        );

        Debug.Log(
            $"Spawned local player at spawn point {spawnIndex + 1}.");
    }

    private int GetRandomizedSpawnIndex()
    {
        unchecked
        {
            int roomHash = PhotonNetwork.CurrentRoom != null &&
                !string.IsNullOrEmpty(PhotonNetwork.CurrentRoom.Name)
                ? PhotonNetwork.CurrentRoom.Name.GetHashCode()
                : 0;

            int actorNumber = PhotonNetwork.LocalPlayer != null
                ? PhotonNetwork.LocalPlayer.ActorNumber
                : 1;

            int hash = roomHash ^ (actorNumber * 73856093) ^ worldSeedFallback;

            if (hash < 0)
            {
                hash = -hash;
            }

            return hash % spawnPoints.Length;
        }
    }

    private const int worldSeedFallback = 19349663;

    private IEnumerator GenerateWorldAndSpawnPlayer()
    {
        proceduralWorld = FindFirstObjectByType<ProceduralVoxelWorld>();

        if (proceduralWorld == null)
        {
            GameObject worldObject = new GameObject("ProceduralVoxelWorld");
            proceduralWorld = worldObject.AddComponent<ProceduralVoxelWorld>();
        }

        proceduralWorld.InitializeForCurrentRoom();

        while (proceduralWorld != null && !proceduralWorld.IsGenerated)
        {
            yield return null;
        }

        EnsureMasterPanelDoesNotPauseOnSpawn();

        if (proceduralWorld != null)
        {
            SpawnLocalPlayer();
        }
    }

    private static void EnsureMasterPanelDoesNotPauseOnSpawn()
    {
        if (!PhotonNetwork.IsMasterClient)
        {
            return;
        }

        QuestionMasterPanel masterPanel = FindFirstObjectByType<QuestionMasterPanel>();

        if (masterPanel != null)
        {
            masterPanel.CloseMenu();
        }

        Time.timeScale = 1f;
    }

    private void EnsureQuestionRoundManager()
    {
        questionRoundManager = FindFirstObjectByType<QuestionRoundManager>();

        if (questionRoundManager != null)
        {
            return;
        }

        GameObject questionRoundObject = new GameObject("QuestionRoundManager");
        questionRoundManager = questionRoundObject.AddComponent<QuestionRoundManager>();
    }
}