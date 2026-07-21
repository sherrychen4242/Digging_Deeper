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

    [Header("Room Question Bank")]
    [SerializeField] private GameObject questionWorkbookPanel;
    [SerializeField] private TMP_InputField questionWorkbookPathInput;
    [SerializeField] private TMP_Text questionWorkbookStatusText;

    [Header("Room UI")]
    [SerializeField] private TMP_Text roomNameText;
    [SerializeField] private TMP_Text playerListText;
    [SerializeField] private TMP_Text roomStatusText;
    [SerializeField] private Button startGameButton;

    [Header("Statistics UI")]
    [SerializeField] private LocalStatisticsOverlay statisticsOverlay;

    [Header("Developer Shortcuts")]
    [SerializeField] private bool enableResetSavedProgressShortcut;

    private const string GameVersion = "0.1";
    private const byte MaximumPlayers = 60;

    public override void OnEnable()
    {
        base.OnEnable();
        SetMenuCursorState();
    }

    public override void OnDisable()
    {
        base.OnDisable();
    }

    private void Awake()
    {
        // When the Master Client loads a scene through PhotonNetwork.LoadLevel,
        // every other player in the room will load the same scene.
        PhotonNetwork.AutomaticallySyncScene = true;
        Time.timeScale = 1f;
        QuestionBankService.EnsureInstance();
        SetMenuCursorState();
    }

    private void Start()
    {
        SetMenuCursorState();
        ShowOnlyPanel(connectionPanel);
        SetLobbyButtonsInteractable(false);
        SetQuestionWorkbookPanelVisible(false);
        RefreshQuestionWorkbookStatus();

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

    private void Update()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (enableResetSavedProgressShortcut && Input.GetKeyDown(KeyCode.R))
        {
            LocalPlayerProgress.Reset();
            statisticsOverlay?.RefreshStatistics();
            Debug.Log("Reset locally saved player progress.", this);
        }
#endif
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

        if (!QuestionBankService.EnsureInstance().HasQuestions)
        {
            const string questionBankRequiredMessage =
                "Load at least one question workbook before starting the game.";
            roomStatusText.text = questionBankRequiredMessage;
            SetQuestionWorkbookPanelVisible(true);
            SetQuestionWorkbookStatus(
                "No questions loaded. Choose a .xlsx or .csv file, then select Load Questions.");
            Debug.LogWarning(questionBankRequiredMessage, this);
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded("MainGame"))
        {
            const string missingSceneMessage =
                "MainGame is not enabled in File > Build Settings.";
            roomStatusText.text = missingSceneMessage;
            Debug.LogError(missingSceneMessage, this);
            return;
        }

        // Prevent players from entering after gameplay starts.
        PhotonNetwork.CurrentRoom.IsOpen = false;
        PhotonNetwork.CurrentRoom.IsVisible = false;

        roomStatusText.text = "Loading Digging Deeper...";
        Debug.Log("Loading MainGame for all room players.", this);

        PhotonNetwork.LoadLevel("MainGame");
    }

    public void BrowseForQuestionWorkbook()
    {
        if (!CanManageQuestionWorkbook())
        {
            SetQuestionWorkbookStatus("Only the room host can load questions.");
            return;
        }

        QuestionBankService questionBank = QuestionBankService.EnsureInstance();

        if (!questionBank.TryOpenWorkbookPicker(out string workbookPath))
        {
            SetQuestionWorkbookStatus("Enter a workbook path when running a built player.");
            return;
        }

        if (questionWorkbookPathInput != null)
        {
            questionWorkbookPathInput.text = workbookPath;
        }

        LoadQuestionWorkbook(workbookPath);
    }

    public void LoadQuestionWorkbookFromInput()
    {
        if (!CanManageQuestionWorkbook())
        {
            SetQuestionWorkbookStatus("Only the room host can load questions.");
            return;
        }

        string workbookPath = questionWorkbookPathInput != null
            ? questionWorkbookPathInput.text
            : string.Empty;
        LoadQuestionWorkbook(workbookPath);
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

    public void ShowStatistics()
    {
        if (statisticsOverlay == null)
        {
            Debug.LogWarning(
                "Assign a LocalStatisticsOverlay to NetworkLauncher before opening statistics.",
                this);
            return;
        }

        statisticsOverlay.ShowStatistics();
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

    private void LoadQuestionWorkbook(string workbookPath)
    {
        QuestionBankService questionBank = QuestionBankService.EnsureInstance();
        questionBank.TryLoadWorkbook(workbookPath, out string status);
        SetQuestionWorkbookStatus(status);

        if (PhotonNetwork.InRoom)
        {
            RefreshRoomUI();
        }
    }

    private bool CanManageQuestionWorkbook()
    {
        return PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient;
    }

    private void RefreshQuestionWorkbookStatus()
    {
        QuestionBankService questionBank = QuestionBankService.EnsureInstance();

        if (!questionBank.HasQuestions)
        {
            SetQuestionWorkbookStatus("No question workbook loaded.");
            return;
        }

        int questionsWithoutAnswerKeys = 0;

        foreach (QuizQuestion question in questionBank.Questions)
        {
            if (!question.HasCorrectOption)
            {
                questionsWithoutAnswerKeys++;
            }
        }

        SetQuestionWorkbookStatus(questionsWithoutAnswerKeys == 0
            ? $"{questionBank.Questions.Count} questions loaded."
            : $"{questionBank.Questions.Count} questions loaded; {questionsWithoutAnswerKeys} answer key(s) remain.");
    }

    private void SetQuestionWorkbookStatus(string status)
    {
        if (questionWorkbookStatusText != null)
        {
            questionWorkbookStatusText.text = status;
        }
    }

    private void ShowLobbyPanel()
    {
        ShowOnlyPanel(lobbyPanel);
        SetQuestionWorkbookPanelVisible(false);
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
        SetQuestionWorkbookPanelVisible(PhotonNetwork.IsMasterClient);

        if (PhotonNetwork.IsMasterClient)
        {
            RefreshQuestionWorkbookStatus();
            roomStatusText.text = QuestionBankService.EnsureInstance().HasQuestions
                ? "You are the host. Start when everyone is ready."
                : "Load a question workbook before starting the game.";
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

    private void SetQuestionWorkbookPanelVisible(bool isVisible)
    {
        if (questionWorkbookPanel != null)
        {
            questionWorkbookPanel.SetActive(isVisible);
        }
    }

    private void ShowOnlyPanel(GameObject panelToShow)
    {
        SetMenuCursorState();
        connectionPanel.SetActive(panelToShow == connectionPanel);
        lobbyPanel.SetActive(panelToShow == lobbyPanel);
        roomPanel.SetActive(panelToShow == roomPanel);
    }

    private static void SetMenuCursorState()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }
}
