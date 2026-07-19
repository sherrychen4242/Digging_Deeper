using System.Collections;
using Photon.Pun;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class NetworkGameManager : MonoBehaviourPunCallbacks
{
    [Header("Player Spawning")]
    [SerializeField] private string playerPrefabName = "NetworkPlayer";
    [SerializeField] private Transform[] spawnPoints;

    private GameObject localPlayer;
    private ProceduralVoxelWorld proceduralWorld;
    private QuestionRoundManager questionRoundManager;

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

        int spawnIndex =
            (PhotonNetwork.LocalPlayer.ActorNumber - 1) %
            spawnPoints.Length;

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

        if (proceduralWorld != null)
        {
            SpawnLocalPlayer();
        }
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