using System.Text;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class NetworkLauncher : MonoBehaviourPunCallbacks
{
    [Header("Panels")]
    [SerializeField] private GameObject connectionPanel;
    [SerializeField] private GameObject lobbyPanel;
    [SerializeField] private GameObject roomPanel;

    [Header("Connection UI")]
    [SerializeField] private TMP_Text connectionStatusText;

    [Header("Lobby UI")]
    [SerializeField] private TMP_InputField playerNameInput;
    [SerializeField] private TMP_InputField roomNameInput;
    [SerializeField] private TMP_Text lobbyStatusText;
    [SerializeField] private Button createRoomButton;
    [SerializeField] private Button joinRoomButton;

    [Header("Room UI")]
    [SerializeField] private TMP_Text roomNameText;
    [SerializeField] private TMP_Text playerListText;
    [SerializeField] private TMP_Text roomStatusText;
    [SerializeField] private Button startGameButton;

    private const string GameVersion = "0.1";
    private const byte MaximumPlayers = 60;

    private void Awake()
    {
        // When the Master Client loads a scene through PhotonNetwork.LoadLevel,
        // every other player in the room will load the same scene.
        PhotonNetwork.AutomaticallySyncScene = true;
    }

    private void Start()
    {
        ShowOnlyPanel(connectionPanel);
        SetLobbyButtonsInteractable(false);

        PhotonNetwork.GameVersion = GameVersion;

        if (PhotonNetwork.InRoom)
        {
            ShowRoomPanel();
            return;
        }

        if (PhotonNetwork.IsConnectedAndReady)
        {
            ShowLobbyPanel();
            return;
        }

        connectionStatusText.text = "Connecting to Photon...";
        PhotonNetwork.ConnectUsingSettings();
    }

    public override void OnConnectedToMaster()
    {
        Debug.Log("Connected to the Photon Master Server.");
        ShowLobbyPanel();
    }

    public void CreateRoom()
    {
        if (!PhotonNetwork.IsConnectedAndReady)
        {
            lobbyStatusText.text = "Photon is not ready yet.";
            return;
        }

        string roomName = roomNameInput.text.Trim();

        if (string.IsNullOrWhiteSpace(roomName))
        {
            lobbyStatusText.text = "Enter a room name.";
            return;
        }

        SetPlayerNickname();
        SetLobbyButtonsInteractable(false);
        lobbyStatusText.text = $"Creating room: {roomName}...";

        RoomOptions roomOptions = new RoomOptions
        {
            MaxPlayers = MaximumPlayers,
            IsOpen = true,
            IsVisible = true,
            CleanupCacheOnLeave = true
        };

        PhotonNetwork.CreateRoom(roomName, roomOptions, TypedLobby.Default);
    }

    public void JoinRoom()
    {
        if (!PhotonNetwork.IsConnectedAndReady)
        {
            lobbyStatusText.text = "Photon is not ready yet.";
            return;
        }

        string roomName = roomNameInput.text.Trim();

        if (string.IsNullOrWhiteSpace(roomName))
        {
            lobbyStatusText.text = "Enter the room name you want to join.";
            return;
        }

        SetPlayerNickname();
        SetLobbyButtonsInteractable(false);
        lobbyStatusText.text = $"Joining room: {roomName}...";

        PhotonNetwork.JoinRoom(roomName);
    }

    public void StartGame()
    {
        if (!PhotonNetwork.InRoom)
        {
            roomStatusText.text = "You are not currently inside a room.";
            return;
        }

        if (!PhotonNetwork.IsMasterClient)
        {
            roomStatusText.text = "Only the room host can start the game.";
            return;
        }

        // Prevent players from entering after gameplay starts.
        PhotonNetwork.CurrentRoom.IsOpen = false;
        PhotonNetwork.CurrentRoom.IsVisible = false;

        roomStatusText.text = "Loading Digging Deeper...";

        PhotonNetwork.LoadLevel("GameScene");
    }

    public void LeaveRoom()
    {
        if (!PhotonNetwork.InRoom)
        {
            ShowLobbyPanel();
            return;
        }

        roomStatusText.text = "Leaving room...";
        PhotonNetwork.LeaveRoom();
    }

    public override void OnJoinedRoom()
    {
        Debug.Log($"Joined room: {PhotonNetwork.CurrentRoom.Name}");
        ShowRoomPanel();
    }

    public override void OnLeftRoom()
    {
        Debug.Log("Left the Photon room.");
        ShowLobbyPanel();
    }

    public override void OnPlayerEnteredRoom(Player newPlayer)
    {
        Debug.Log($"{newPlayer.NickName} joined the room.");
        RefreshRoomUI();
    }

    public override void OnPlayerLeftRoom(Player otherPlayer)
    {
        Debug.Log($"{otherPlayer.NickName} left the room.");
        RefreshRoomUI();
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        Debug.Log($"New Master Client: {newMasterClient.NickName}");
        RefreshRoomUI();
    }

    public override void OnCreateRoomFailed(short returnCode, string message)
    {
        lobbyStatusText.text = $"Room creation failed: {message}";
        SetLobbyButtonsInteractable(true);
    }

    public override void OnJoinRoomFailed(short returnCode, string message)
    {
        lobbyStatusText.text = $"Could not join room: {message}";
        SetLobbyButtonsInteractable(true);
    }

    public override void OnDisconnected(DisconnectCause cause)
    {
        ShowOnlyPanel(connectionPanel);
        connectionStatusText.text = $"Disconnected: {cause}";
        Debug.LogWarning($"Photon disconnected: {cause}");
    }

    private void SetPlayerNickname()
    {
        string requestedName = playerNameInput.text.Trim();

        if (string.IsNullOrWhiteSpace(requestedName))
        {
            requestedName = $"Miner_{Random.Range(1000, 9999)}";
            playerNameInput.text = requestedName;
        }

        PhotonNetwork.NickName = requestedName;
    }

    private void ShowLobbyPanel()
    {
        ShowOnlyPanel(lobbyPanel);
        lobbyStatusText.text = "Connected. Create or join a room.";
        SetLobbyButtonsInteractable(true);
    }

    private void ShowRoomPanel()
    {
        ShowOnlyPanel(roomPanel);
        roomStatusText.text = "Waiting for the host to start.";
        RefreshRoomUI();
    }

    private void RefreshRoomUI()
    {
        if (!PhotonNetwork.InRoom)
        {
            return;
        }

        roomNameText.text =
            $"Room: {PhotonNetwork.CurrentRoom.Name} " +
            $"({PhotonNetwork.CurrentRoom.PlayerCount}/{PhotonNetwork.CurrentRoom.MaxPlayers})";

        StringBuilder playerListBuilder = new StringBuilder();

        foreach (Player player in PhotonNetwork.PlayerList)
        {
            bool isLocalPlayer = player == PhotonNetwork.LocalPlayer;
            bool isMasterClient = player.IsMasterClient;

            playerListBuilder.Append("• ");
            playerListBuilder.Append(player.NickName);

            if (isLocalPlayer)
            {
                playerListBuilder.Append(" (You)");
            }

            if (isMasterClient)
            {
                playerListBuilder.Append(" [Host]");
            }

            playerListBuilder.AppendLine();
        }

        playerListText.text = playerListBuilder.ToString();

        startGameButton.gameObject.SetActive(PhotonNetwork.IsMasterClient);

        if (PhotonNetwork.IsMasterClient)
        {
            roomStatusText.text = "You are the host. Start when everyone is ready.";
        }
        else
        {
            roomStatusText.text = "Waiting for the host to start the game.";
        }
    }

    private void SetLobbyButtonsInteractable(bool interactable)
    {
        createRoomButton.interactable = interactable;
        joinRoomButton.interactable = interactable;
    }

    private void ShowOnlyPanel(GameObject panelToShow)
    {
        connectionPanel.SetActive(panelToShow == connectionPanel);
        lobbyPanel.SetActive(panelToShow == lobbyPanel);
        roomPanel.SetActive(panelToShow == roomPanel);
    }
}
