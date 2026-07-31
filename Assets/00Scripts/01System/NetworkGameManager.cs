using System.Collections;
using Photon.Pun;
using UnityEngine;
using UnityEngine.SceneManagement;
using Hashtable = ExitGames.Client.Photon.Hashtable;

public sealed class NetworkGameManager : MonoBehaviourPunCallbacks
{
    public static NetworkGameManager Instance { get; private set; }
    public const string SummaryReturnSequencePropertyKey = "SummaryReturnSequence";

    [Header("Player Spawning")]
    [SerializeField] private string playerPrefabName = "NetworkPlayer";
    [SerializeField] private Transform[] spawnPoints;

    [Header("Developer Shortcuts")]
    [SerializeField] private bool enableResourceGrantShortcuts;

    private GameObject localPlayer;
    private ProceduralVoxelWorld proceduralWorld;
    private QuestionRoundManager questionRoundManager;
    private int observedSummaryReturnSequence;
    private bool hasObservedSummaryReturnSequence;
    private bool isReturningToLobby;

    private void Awake()
    {
        PhotonNetwork.AutomaticallySyncScene = true;
        PhotonNetwork.MinimalTimeScaleToDispatchInFixedUpdate = 0f;
        Instance = this;
        RecordCurrentSummaryReturnSequence();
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

        RecordCurrentSummaryReturnSequence();
        EnsureQuestionRoundManager();
        StartCoroutine(GenerateWorldAndSpawnPlayer());
    }

    public static bool RequestSummaryReturnToLobby()
    {
        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient ||
            PhotonNetwork.CurrentRoom == null)
        {
            return false;
        }

        int nextSequence = GetCurrentSummaryReturnSequence() + 1;
        PhotonNetwork.CurrentRoom.IsOpen = true;
        PhotonNetwork.CurrentRoom.IsVisible = true;
        PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable
        {
            { SummaryReturnSequencePropertyKey, nextSequence }
        });
        Time.timeScale = 1f;
        PhotonNetwork.LoadLevel("MainMenu");
        return true;
    }

    public override void OnRoomPropertiesUpdate(Hashtable propertiesThatChanged)
    {
        if (!propertiesThatChanged.TryGetValue(
                SummaryReturnSequencePropertyKey,
                out object sequenceValue) ||
            sequenceValue is not int sequence)
        {
            return;
        }

        HandleSummaryReturnSequence(sequence);
    }

    private void Update()
    {
        if (!isReturningToLobby && PhotonNetwork.InRoom &&
            PhotonNetwork.CurrentRoom != null)
        {
            HandleSummaryReturnSequence(GetCurrentSummaryReturnSequence());
        }
    }

    private void HandleSummaryReturnSequence(int sequence)
    {
        if (!hasObservedSummaryReturnSequence)
        {
            observedSummaryReturnSequence = sequence;
            hasObservedSummaryReturnSequence = true;
            return;
        }

        if (sequence <= observedSummaryReturnSequence)
        {
            return;
        }

        observedSummaryReturnSequence = sequence;
        ReturnToLobbyRoom();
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

    private void RecordCurrentSummaryReturnSequence()
    {
        if (!PhotonNetwork.InRoom || PhotonNetwork.CurrentRoom == null)
        {
            return;
        }

        observedSummaryReturnSequence = GetCurrentSummaryReturnSequence();
        hasObservedSummaryReturnSequence = true;
    }

    private static int GetCurrentSummaryReturnSequence()
    {
        return PhotonNetwork.CurrentRoom != null &&
            PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(
                SummaryReturnSequencePropertyKey,
                out object sequenceValue) &&
            sequenceValue is int sequence
            ? Mathf.Max(0, sequence)
            : 0;
    }

    private void ReturnToLobbyRoom()
    {
        if (isReturningToLobby)
        {
            return;
        }

        isReturningToLobby = true;
        Time.timeScale = 1f;
        SceneManager.LoadScene("MainMenu");
    }

    public Vector3 GetRandomRespawnPosition(Vector3 fallbackPosition)
    {
        if (proceduralWorld != null)
        {
            if (spawnPoints != null && spawnPoints.Length > 0)
            {
                int firstIndex = Random.Range(0, spawnPoints.Length);

                for (int offset = 0; offset < spawnPoints.Length; offset++)
                {
                    Transform spawnPoint = spawnPoints[(firstIndex + offset) % spawnPoints.Length];

                    if (spawnPoint != null)
                    {
                        return proceduralWorld.GetSafeSpawnPosition(spawnPoint.position);
                    }
                }
            }

            return proceduralWorld.GetSafeSpawnPosition(fallbackPosition);
        }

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
        Vector3 spawnPosition = proceduralWorld != null
            ? proceduralWorld.GetSafeSpawnPosition(selectedSpawnPoint.position)
            : selectedSpawnPoint.position;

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

        proceduralWorld.SetResourceGrantShortcutsEnabled(enableResourceGrantShortcuts);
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