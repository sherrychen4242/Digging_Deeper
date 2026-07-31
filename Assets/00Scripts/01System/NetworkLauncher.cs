using System;
using System.Collections.Generic;
using System.Text;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using UnityEngine.UI;
using Hashtable = ExitGames.Client.Photon.Hashtable;

public sealed class NetworkLauncher : MonoBehaviourPunCallbacks
{
    [Header("Cursor")]
    [SerializeField] private Texture2D cursorTexture;
    [SerializeField] private Vector2 cursorHotspot;
    [SerializeField] private CursorMode cursorMode = CursorMode.Auto;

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

    [Header("Create Room UI")]
    [SerializeField] private GameObject createRoomPanel;
    [SerializeField] private Button createRoomSubmitButton;

    [Header("Room List UI")]
    [SerializeField] private GameObject roomListPanel;
    [SerializeField] private RoomListRow[] roomListRows;
    [SerializeField] private TMP_Text roomListStatusText;
    [SerializeField] private Button previousRoomListPageButton;
    [SerializeField] private Button nextRoomListPageButton;
    [SerializeField] private TMP_Text roomListPageText;

    [Header("Room Question Bank")]
    [SerializeField] private GameObject questionWorkbookPanel;
    [SerializeField] private TMP_InputField questionWorkbookPathInput;
    [SerializeField] private TMP_Text questionWorkbookStatusText;

    [Header("Room UI")]
    [SerializeField] private TMP_Text roomNameText;
    [SerializeField] private TMP_Text playerListText;
    [SerializeField] private TMP_Text roomStatusText;
    [SerializeField] private Button startGameButton;

    [Header("Automatic Question Presentation UI")]
    [SerializeField] private Toggle automaticQuestionPresentationToggle;
    [SerializeField] private Toggle randomQuestionPresentationToggle;
    [SerializeField] private Slider questionCooldownSlider;
    [SerializeField] private TMP_Text questionCooldownText;

    [Header("Statistics UI")]
    [SerializeField] private LocalStatisticsOverlay statisticsOverlay;

    [Header("Garden UI")]
    [SerializeField] private string gardenSceneName = "Garden";
    [SerializeField] private GardenCropCatalog gardenCropCatalog;

    [Header("Main Menu Garden UI")]
    [SerializeField, FormerlySerializedAs("gardenButton")]
    private Button mainMenuGardenButton;

    [Header("Main Menu Quit UI")]
    [SerializeField] private Button mainMenuQuitButton;

    [Header("Room Garden UI")]
    [SerializeField] private Button roomGardenButton;
    [SerializeField] private Button inventoryButton;
    [SerializeField] private GameObject cropInventoryPanel;
    [SerializeField] private Transform cropInventoryItemContainer;
    [SerializeField] private Toggle cropInventoryItemPrefab;
    [SerializeField] private Button cropInventoryConfirmButton;
    [SerializeField] private Button cropInventoryCancelButton;
    [SerializeField] private TMP_Text cropInventoryStatusText;

    [Header("Developer Shortcuts")]
    [SerializeField] private bool enableResetSavedProgressShortcut;

    private const string GameVersion = "0.1";
    private const byte MaximumPlayers = 60;

    private readonly Dictionary<string, RoomInfo> cachedRoomList =
        new Dictionary<string, RoomInfo>();
    private readonly List<GameObject> generatedCropInventoryItems = new List<GameObject>();
    private readonly HashSet<string> selectedCropInventoryIds =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private GameObject generatedMainMenuGardenUiRoot;
    private GameObject generatedRoomGardenUiRoot;
    private GameObject generatedCropInventoryPanel;
    private bool gardenUiBound;
    private bool openingGardenAfterLeavingRoom;
    private bool isCreateRoomPanelVisible;
    private bool isRoomListPanelVisible;
    private bool isRefreshingQuestionPresentationControls;
    private int roomListPageIndex;

    public override void OnEnable()
    {
        base.OnEnable();
        BindQuestionPresentationControls();
        SetMenuCursorState();
    }

    public override void OnDisable()
    {
        UnbindQuestionPresentationControls();
        base.OnDisable();
    }

    private void Awake()
    {
        // When the Master Client loads a scene through PhotonNetwork.LoadLevel,
        // every other player in the room will load the same scene.
        PhotonNetwork.AutomaticallySyncScene = true;
        PhotonNetwork.MinimalTimeScaleToDispatchInFixedUpdate = 0f;
        Time.timeScale = 1f;
        QuestionBankService.EnsureInstance();
        GardenCropCatalogResolver.RegisterCatalog(gardenCropCatalog);
        EnsureGardenUi();
        BindGardenUi();
        SetMenuCursorState();
    }

    private void Start()
    {
        SetMenuCursorState();
        ShowOnlyPanel(connectionPanel);
        SetLobbyButtonsInteractable(false);
        SetQuestionWorkbookPanelVisible(false);
        RefreshQuestionWorkbookStatus();
        SetCropInventoryPanelVisible(false);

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

    public override void OnJoinedLobby()
    {
        cachedRoomList.Clear();
        roomListPageIndex = 0;
        ClearRoomListRows();

        if (isRoomListPanelVisible)
        {
            SetRoomListStatus("No rooms are currently available.");
        }
    }

    public override void OnRoomListUpdate(List<RoomInfo> roomList)
    {
        UpdateCachedRoomList(roomList);

        if (isRoomListPanelVisible)
        {
            RefreshRoomListUI();
        }
    }

    public override void OnLeftLobby()
    {
        cachedRoomList.Clear();
        ClearRoomListRows();
    }

    public void OpenCreateRoomPanel()
    {
        if (!PhotonNetwork.IsConnectedAndReady)
        {
            lobbyStatusText.text = "Photon is not ready yet.";
            return;
        }

        if (createRoomPanel == null)
        {
            lobbyStatusText.text = "Assign a Create Room Panel before creating a room.";
            return;
        }

        SetRoomListPanelVisible(false);
        SetCreateRoomPanelVisible(true);
        lobbyStatusText.text = "Enter your name and a room name.";
    }

    public void CloseCreateRoomPanel()
    {
        SetCreateRoomPanelVisible(false);
        lobbyStatusText.text = "Connected. Create or join a room.";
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
            CleanupCacheOnLeave = true,
            CustomRoomProperties = new Hashtable
            {
                { QuestionRoundManager.AutomaticPresentationRoomPropertyKey, false },
                { QuestionRoundManager.RandomPresentationRoomPropertyKey, false },
                {
                    QuestionRoundManager.QuestionCooldownRoomPropertyKey,
                    QuestionRoundManager.DefaultQuestionCooldownSeconds
                }
            }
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

        if (roomListPanel == null)
        {
            lobbyStatusText.text = "Assign a Room List Panel before joining a room.";
            return;
        }

        roomListPageIndex = 0;
    SetCreateRoomPanelVisible(false);
        SetRoomListPanelVisible(true);
        RefreshRoomListUI();

        if (PhotonNetwork.InLobby)
        {
            lobbyStatusText.text = "Select a room to join.";
            return;
        }

        lobbyStatusText.text = "Loading available rooms...";
        SetRoomListStatus("Loading rooms...");

        if (!PhotonNetwork.JoinLobby(TypedLobby.Default))
        {
            lobbyStatusText.text = "Could not load the room list.";
            SetRoomListStatus("Could not join the lobby.");
        }
    }

    public void JoinListedRoom(string roomName)
    {
        if (!PhotonNetwork.IsConnectedAndReady)
        {
            lobbyStatusText.text = "Photon is not ready yet.";
            return;
        }

        if (string.IsNullOrWhiteSpace(roomName))
        {
            lobbyStatusText.text = "That room is no longer available.";
            return;
        }

        SetPlayerNickname();
        SetLobbyButtonsInteractable(false);
        SetRoomListRowsInteractable(false);
        lobbyStatusText.text = $"Joining room: {roomName}...";

        if (!PhotonNetwork.JoinRoom(roomName))
        {
            lobbyStatusText.text = "Could not join that room.";
            SetLobbyButtonsInteractable(true);
            RefreshRoomListUI();
        }
    }

    public void CloseRoomList()
    {
        SetRoomListPanelVisible(false);
        lobbyStatusText.text = "Connected. Create or join a room.";
    }

    public void ShowPreviousRoomListPage()
    {
        if (roomListPageIndex == 0)
        {
            return;
        }

        roomListPageIndex--;
        RefreshRoomListUI();
    }

    public void ShowNextRoomListPage()
    {
        roomListPageIndex++;
        RefreshRoomListUI();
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

        QuestionBankService questionBank = QuestionBankService.EnsureInstance();

        if (!questionBank.HasQuestions)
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

        if (QuestionRoundManager.IsAutomaticPresentationEnabled &&
            !questionBank.HasCompleteAnswerKey)
        {
            roomStatusText.text =
                "Automatic presentation requires an answer key for every question.";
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

    public void OpenGarden()
    {
        GardenCropCatalogResolver.RegisterCatalog(gardenCropCatalog);

        if (!Application.CanStreamedLevelBeLoaded(gardenSceneName))
        {
            SetGardenNavigationStatus(
                $"Add {gardenSceneName} to Build Settings before opening the garden.");
            return;
        }

        if (PhotonNetwork.InRoom)
        {
            openingGardenAfterLeavingRoom = true;

            if (roomStatusText != null)
            {
                roomStatusText.text = "Leaving room to open the garden...";
            }

            PhotonNetwork.LeaveRoom();
            return;
        }

        SceneManager.LoadScene(gardenSceneName);
    }

    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    public void OpenCropInventory()
    {
        if (!PhotonNetwork.InRoom)
        {
            SetGardenNavigationStatus("Join a room before equipping crops.");
            return;
        }

        selectedCropInventoryIds.Clear();

        foreach (string cropId in GardenPlayerProgress.GetPreparedCropIds())
        {
            selectedCropInventoryIds.Add(cropId);
        }

        RefreshCropInventoryUi();
        SetCropInventoryStatus("Select crops for your next game session.");
        SetCropInventoryPanelVisible(true);
    }

    public void ConfirmCropInventory()
    {
        if (!PhotonNetwork.InRoom)
        {
            SetCropInventoryPanelVisible(false);
            SetGardenNavigationStatus("Join a room before equipping crops.");
            return;
        }

        if (!GardenPlayerProgress.TrySetPreparedCropsForNextSession(
                selectedCropInventoryIds,
                out string unavailableCropId))
        {
            GardenCropDefinition unavailableCrop =
                GardenCropCatalogResolver.FindCrop(gardenCropCatalog, unavailableCropId);
            string cropName = unavailableCrop != null
                ? unavailableCrop.DisplayName
                : unavailableCropId;
            SetCropInventoryStatus($"You no longer have a harvested {cropName} available.");
            RefreshCropInventoryUi();
            return;
        }

        SetCropInventoryPanelVisible(false);
        selectedCropInventoryIds.Clear();

        if (roomStatusText != null)
        {
            roomStatusText.text = "Crop loadout saved for the next game session.";
        }
    }

    public void CancelCropInventory()
    {
        selectedCropInventoryIds.Clear();
        SetCropInventoryPanelVisible(false);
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

    public void RefreshRoomQuestionBankUi()
    {
        if (PhotonNetwork.InRoom)
        {
            RefreshRoomUI();
        }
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
        cachedRoomList.Clear();
        ClearRoomListRows();
        SetCreateRoomPanelVisible(false);
        SetRoomListPanelVisible(false);
        ShowRoomPanel();
    }

    public override void OnLeftRoom()
    {
        Debug.Log("Left the Photon room.");

        if (openingGardenAfterLeavingRoom)
        {
            openingGardenAfterLeavingRoom = false;
            SceneManager.LoadScene(gardenSceneName);
            return;
        }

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

    public override void OnRoomPropertiesUpdate(Hashtable propertiesThatChanged)
    {
        if (propertiesThatChanged.ContainsKey(QuestionRoundManager.AutomaticPresentationRoomPropertyKey) ||
            propertiesThatChanged.ContainsKey(QuestionRoundManager.RandomPresentationRoomPropertyKey) ||
            propertiesThatChanged.ContainsKey(QuestionRoundManager.QuestionCooldownRoomPropertyKey))
        {
            RefreshQuestionPresentationControls();
        }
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
        RefreshRoomListUI();
    }

    public override void OnDisconnected(DisconnectCause cause)
    {
        cachedRoomList.Clear();
        ClearRoomListRows();
        SetCreateRoomPanelVisible(false);
        SetRoomListPanelVisible(false);
        ShowOnlyPanel(connectionPanel);
        connectionStatusText.text = $"Disconnected: {cause}";
        Debug.LogWarning($"Photon disconnected: {cause}");
    }

    private void SetPlayerNickname()
    {
        string requestedName = playerNameInput.text.Trim();

        if (string.IsNullOrWhiteSpace(requestedName))
        {
            requestedName = $"Miner_{UnityEngine.Random.Range(1000, 9999)}";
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

        string sourcePrefix = QuestionBankService.IsUsingEmbeddedQuestionBank
            ? "Embedded bank: "
            : string.Empty;
        SetQuestionWorkbookStatus(questionsWithoutAnswerKeys == 0
            ? $"{sourcePrefix}{questionBank.Questions.Count} questions loaded."
            : $"{sourcePrefix}{questionBank.Questions.Count} questions loaded; {questionsWithoutAnswerKeys} answer key(s) remain.");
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
        SetCreateRoomPanelVisible(false);
        SetRoomListPanelVisible(false);
        SetCropInventoryPanelVisible(false);
        ShowOnlyPanel(lobbyPanel);
        SetQuestionWorkbookPanelVisible(false);
        RefreshQuestionPresentationControls();
        lobbyStatusText.text = "Connected. Create or join a room.";
        SetLobbyButtonsInteractable(true);
    }

    private void ShowRoomPanel()
    {
        SetCreateRoomPanelVisible(false);
        SetRoomListPanelVisible(false);
        SetCropInventoryPanelVisible(false);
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
        RefreshQuestionPresentationControls();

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

    private void BindQuestionPresentationControls()
    {
        if (automaticQuestionPresentationToggle != null)
        {
            automaticQuestionPresentationToggle.onValueChanged.AddListener(
                HandleQuestionPresentationControlChanged);
        }

        if (randomQuestionPresentationToggle != null)
        {
            randomQuestionPresentationToggle.onValueChanged.AddListener(
                HandleQuestionPresentationControlChanged);
        }

        if (questionCooldownSlider != null)
        {
            questionCooldownSlider.onValueChanged.AddListener(
                HandleQuestionPresentationCooldownChanged);
        }
    }

    private void UnbindQuestionPresentationControls()
    {
        if (automaticQuestionPresentationToggle != null)
        {
            automaticQuestionPresentationToggle.onValueChanged.RemoveListener(
                HandleQuestionPresentationControlChanged);
        }

        if (randomQuestionPresentationToggle != null)
        {
            randomQuestionPresentationToggle.onValueChanged.RemoveListener(
                HandleQuestionPresentationControlChanged);
        }

        if (questionCooldownSlider != null)
        {
            questionCooldownSlider.onValueChanged.RemoveListener(
                HandleQuestionPresentationCooldownChanged);
        }
    }

    private void HandleQuestionPresentationControlChanged(bool _) =>
        SaveQuestionPresentationSettings();

    private void HandleQuestionPresentationCooldownChanged(float _) =>
        SaveQuestionPresentationSettings();

    private void SaveQuestionPresentationSettings()
    {
        if (isRefreshingQuestionPresentationControls || !PhotonNetwork.InRoom ||
            !PhotonNetwork.IsMasterClient || PhotonNetwork.CurrentRoom == null)
        {
            return;
        }

        float cooldownSeconds = questionCooldownSlider != null
            ? questionCooldownSlider.value
            : QuestionRoundManager.DefaultQuestionCooldownSeconds;
        bool isAutomaticPresentationEnabled = automaticQuestionPresentationToggle != null &&
            automaticQuestionPresentationToggle.isOn;

        if (!QuestionRoundManager.IsAutomaticPresentationEnabled &&
            isAutomaticPresentationEnabled &&
            !QuestionBankService.EnsureInstance().HasCompleteAnswerKey)
        {
            automaticQuestionPresentationToggle.SetIsOnWithoutNotify(false);

            if (roomStatusText != null)
            {
                roomStatusText.text =
                    "Automatic presentation requires an answer key for every question.";
            }

            return;
        }

        PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable
        {
            {
                QuestionRoundManager.AutomaticPresentationRoomPropertyKey,
                isAutomaticPresentationEnabled
            },
            {
                QuestionRoundManager.RandomPresentationRoomPropertyKey,
                randomQuestionPresentationToggle != null && randomQuestionPresentationToggle.isOn
            },
            {
                QuestionRoundManager.QuestionCooldownRoomPropertyKey,
                Mathf.Clamp(
                    cooldownSeconds,
                    QuestionRoundManager.MinimumQuestionCooldownSeconds,
                    QuestionRoundManager.MaximumQuestionCooldownSeconds)
            }
        });
    }

    private void RefreshQuestionPresentationControls()
    {
        bool isHost = PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient;

        if (automaticQuestionPresentationToggle == null ||
            randomQuestionPresentationToggle == null || questionCooldownSlider == null)
        {
            return;
        }

        isRefreshingQuestionPresentationControls = true;

        questionCooldownSlider.minValue = QuestionRoundManager.MinimumQuestionCooldownSeconds;
        questionCooldownSlider.maxValue = QuestionRoundManager.MaximumQuestionCooldownSeconds;
        questionCooldownSlider.wholeNumbers = true;

        bool isAutomaticPresentationEnabled =
            QuestionRoundManager.IsAutomaticPresentationEnabled;
        automaticQuestionPresentationToggle.SetIsOnWithoutNotify(isAutomaticPresentationEnabled);
        randomQuestionPresentationToggle.SetIsOnWithoutNotify(
            QuestionRoundManager.IsRandomPresentationEnabled);
        questionCooldownSlider.SetValueWithoutNotify(QuestionRoundManager.QuestionCooldownSeconds);

        automaticQuestionPresentationToggle.interactable = isHost;
        randomQuestionPresentationToggle.interactable = isHost && isAutomaticPresentationEnabled;
        questionCooldownSlider.interactable = isHost && isAutomaticPresentationEnabled;

        if (questionCooldownText != null)
        {
            questionCooldownText.text =
                $"Cooldown: {Mathf.RoundToInt(QuestionRoundManager.QuestionCooldownSeconds)} seconds";
        }

        isRefreshingQuestionPresentationControls = false;
    }

    private void SetLobbyButtonsInteractable(bool interactable)
    {
        createRoomButton.interactable = interactable;
        joinRoomButton.interactable = interactable;

        if (createRoomSubmitButton != null)
        {
            createRoomSubmitButton.interactable = interactable;
        }
    }

    private void UpdateCachedRoomList(List<RoomInfo> roomList)
    {
        foreach (RoomInfo roomInfo in roomList)
        {
            if (roomInfo.RemovedFromList || !roomInfo.IsVisible)
            {
                cachedRoomList.Remove(roomInfo.Name);
                continue;
            }

            cachedRoomList[roomInfo.Name] = roomInfo;
        }
    }

    private void RefreshRoomListUI()
    {
        if (roomListRows == null || roomListRows.Length == 0)
        {
            SetRoomListStatus("Assign at least one room row in NetworkLauncher.");
            SetRoomListPageControls(0, 0);
            return;
        }

        List<RoomInfo> rooms = new List<RoomInfo>(cachedRoomList.Values);
        rooms.Sort((left, right) => string.Compare(
            left.Name,
            right.Name,
            StringComparison.OrdinalIgnoreCase));

        int configuredRowCount = 0;

        foreach (RoomListRow roomListRow in roomListRows)
        {
            if (roomListRow != null)
            {
                configuredRowCount++;
            }
        }

        if (configuredRowCount == 0)
        {
            SetRoomListStatus("Assign at least one room row in NetworkLauncher.");
            SetRoomListPageControls(0, 0);
            return;
        }

        int pageCount = Mathf.Max(1, Mathf.CeilToInt((float)rooms.Count / configuredRowCount));
        roomListPageIndex = Mathf.Clamp(roomListPageIndex, 0, pageCount - 1);
        int roomIndex = roomListPageIndex * configuredRowCount;

        foreach (RoomListRow roomListRow in roomListRows)
        {
            if (roomListRow == null)
            {
                continue;
            }

            if (roomIndex < rooms.Count)
            {
                roomListRow.SetRoom(rooms[roomIndex], this);
                roomIndex++;
            }
            else
            {
                roomListRow.Clear();
            }
        }

        if (rooms.Count == 0)
        {
            SetRoomListStatus("No rooms are currently available.");
        }
        else
        {
            SetRoomListStatus($"{rooms.Count} room(s) available.");
        }

        SetRoomListPageControls(pageCount, rooms.Count);
    }

    private void ClearRoomListRows()
    {
        if (roomListRows == null)
        {
            return;
        }

        foreach (RoomListRow roomListRow in roomListRows)
        {
            if (roomListRow != null)
            {
                roomListRow.Clear();
            }
        }
    }

    private void SetRoomListRowsInteractable(bool interactable)
    {
        if (roomListRows == null)
        {
            return;
        }

        foreach (RoomListRow roomListRow in roomListRows)
        {
            if (roomListRow != null)
            {
                roomListRow.SetJoinButtonInteractable(interactable);
            }
        }
    }

    private void SetRoomListPanelVisible(bool isVisible)
    {
        isRoomListPanelVisible = isVisible;

        if (roomListPanel != null)
        {
            roomListPanel.SetActive(isVisible);
        }
    }

    private void SetCreateRoomPanelVisible(bool isVisible)
    {
        isCreateRoomPanelVisible = isVisible;

        if (createRoomPanel != null)
        {
            createRoomPanel.SetActive(isVisible);
        }
    }

    private void SetRoomListStatus(string status)
    {
        if (roomListStatusText != null)
        {
            roomListStatusText.text = status;
        }
    }

    private void SetRoomListPageControls(int pageCount, int roomCount)
    {
        bool hasMultiplePages = pageCount > 1;

        if (previousRoomListPageButton != null)
        {
            previousRoomListPageButton.interactable = hasMultiplePages && roomListPageIndex > 0;
        }

        if (nextRoomListPageButton != null)
        {
            nextRoomListPageButton.interactable =
                hasMultiplePages && roomListPageIndex < pageCount - 1;
        }

        if (roomListPageText != null)
        {
            roomListPageText.text = roomCount > 0
                ? $"Page {roomListPageIndex + 1} of {pageCount}"
                : string.Empty;
        }
    }

    private void EnsureGardenUi()
    {
        bool needsMainMenuFallback = mainMenuGardenButton == null;
        bool needsRoomToolbarFallback = roomGardenButton == null || inventoryButton == null;
        bool needsInventoryFallback = !HasManualCropInventoryUi();

        if (!needsMainMenuFallback && !needsRoomToolbarFallback && !needsInventoryFallback)
        {
            return;
        }

        Transform canvasTransform = GetOrCreateGardenCanvas();

        if (needsMainMenuFallback)
        {
            EnsureFallbackMainMenuGardenButton(canvasTransform);
        }

        if (needsRoomToolbarFallback)
        {
            EnsureFallbackRoomGardenToolbar(canvasTransform);
        }

        if (needsInventoryFallback)
        {
            EnsureFallbackCropInventoryPanel(canvasTransform);
        }
    }

    private void BindGardenUi()
    {
        if (gardenUiBound)
        {
            return;
        }

        if (mainMenuGardenButton != null)
        {
            mainMenuGardenButton.onClick.AddListener(OpenGarden);
        }

        if (mainMenuQuitButton != null)
        {
            mainMenuQuitButton.onClick.AddListener(QuitGame);
        }

        if (roomGardenButton != null)
        {
            roomGardenButton.onClick.AddListener(OpenGarden);
        }

        if (inventoryButton != null)
        {
            inventoryButton.onClick.AddListener(OpenCropInventory);
        }

        if (cropInventoryConfirmButton != null)
        {
            cropInventoryConfirmButton.onClick.AddListener(ConfirmCropInventory);
        }

        if (cropInventoryCancelButton != null)
        {
            cropInventoryCancelButton.onClick.AddListener(CancelCropInventory);
        }

        gardenUiBound = true;
    }

    private bool HasManualCropInventoryUi()
    {
        return cropInventoryPanel != null && cropInventoryItemContainer != null &&
            cropInventoryConfirmButton != null && cropInventoryCancelButton != null;
    }

    private void EnsureFallbackMainMenuGardenButton(Transform canvasTransform)
    {
        if (generatedMainMenuGardenUiRoot != null)
        {
            return;
        }

        RectTransform root = CreateUiContainer(
            "Garden Runtime Main Menu Button",
            canvasTransform,
            new Vector2(18f, -18f),
            new Vector2(156f, 44f),
            new Vector2(0f, 1f));
        generatedMainMenuGardenUiRoot = root.gameObject;
        mainMenuGardenButton = CreateUiButton(
            "Open Garden Button",
            root,
            "Garden",
            Vector2.zero,
            new Vector2(156f, 44f));
    }

    private void EnsureFallbackRoomGardenToolbar(Transform canvasTransform)
    {
        if (generatedRoomGardenUiRoot == null)
        {
            RectTransform root = CreateUiContainer(
                "Garden Runtime Room Toolbar",
                canvasTransform,
                Vector2.zero,
                Vector2.zero,
                new Vector2(0.5f, 1f));
            root.anchorMin = new Vector2(0f, 1f);
            root.anchorMax = new Vector2(1f, 1f);
            root.pivot = new Vector2(0.5f, 1f);
            root.sizeDelta = new Vector2(0f, 62f);
            generatedRoomGardenUiRoot = root.gameObject;
        }

        Transform toolbar = generatedRoomGardenUiRoot.transform;

        if (roomGardenButton == null)
        {
            roomGardenButton = CreateUiButton(
                "Room Garden Button",
                toolbar,
                "Garden",
                new Vector2(18f, -8f),
                new Vector2(156f, 44f));
        }

        if (inventoryButton == null)
        {
            inventoryButton = CreateUiButton(
                "Room Inventory Button",
                toolbar,
                "Inventory",
                new Vector2(0f, -8f),
                new Vector2(156f, 44f));
            RectTransform inventoryButtonRect = inventoryButton.transform as RectTransform;

            if (inventoryButtonRect != null)
            {
                inventoryButtonRect.anchorMin = new Vector2(0.5f, 1f);
                inventoryButtonRect.anchorMax = new Vector2(0.5f, 1f);
                inventoryButtonRect.pivot = new Vector2(0.5f, 1f);
            }
        }
    }

    private void EnsureFallbackCropInventoryPanel(Transform canvasTransform)
    {
        if (generatedCropInventoryPanel != null)
        {
            return;
        }

        RectTransform panel = CreateUiContainer(
            "Garden Runtime Crop Inventory",
            canvasTransform,
            Vector2.zero,
            new Vector2(500f, 560f),
            new Vector2(0.5f, 0.5f));
        generatedCropInventoryPanel = panel.gameObject;
        cropInventoryPanel = generatedCropInventoryPanel;

        Image panelImage = generatedCropInventoryPanel.AddComponent<Image>();
        panelImage.color = new Color(0.04f, 0.13f, 0.10f, 0.96f);

        CreateUiText(
            "Inventory Title",
            panel,
            new Vector2(20f, -18f),
            new Vector2(460f, 30f),
            23f,
            TextAlignmentOptions.Left).text = "Crop Inventory";

        cropInventoryStatusText = CreateUiText(
            "Inventory Status",
            panel,
            new Vector2(20f, -56f),
            new Vector2(460f, 42f),
            15f,
            TextAlignmentOptions.TopLeft);

        RectTransform scrollRoot = CreateUiContainer(
            "Inventory Scroll View",
            panel,
            new Vector2(20f, -108f),
            new Vector2(460f, 326f),
            new Vector2(0f, 1f));
        ScrollRect scrollRect = scrollRoot.gameObject.AddComponent<ScrollRect>();
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;

        RectTransform viewport = CreateUiContainer(
            "Viewport",
            scrollRoot,
            Vector2.zero,
            Vector2.zero,
            new Vector2(0.5f, 0.5f));
        viewport.anchorMin = Vector2.zero;
        viewport.anchorMax = Vector2.one;
        viewport.offsetMin = Vector2.zero;
        viewport.offsetMax = Vector2.zero;
        viewport.gameObject.AddComponent<RectMask2D>();

        RectTransform content = CreateUiContainer(
            "Crop Inventory Items",
            viewport,
            Vector2.zero,
            Vector2.zero,
            new Vector2(0.5f, 1f));
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.sizeDelta = Vector2.zero;
        VerticalLayoutGroup layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(6, 6, 6, 6);
        layout.spacing = 6f;
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        ContentSizeFitter contentSizeFitter = content.gameObject.AddComponent<ContentSizeFitter>();
        contentSizeFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        contentSizeFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scrollRect.viewport = viewport;
        scrollRect.content = content;
        cropInventoryItemContainer = content;

        cropInventoryConfirmButton = CreateUiButton(
            "Confirm Crop Inventory Button",
            panel,
            "Confirm",
            new Vector2(20f, -470f),
            new Vector2(220f, 42f));
        cropInventoryCancelButton = CreateUiButton(
            "Cancel Crop Inventory Button",
            panel,
            "Cancel",
            new Vector2(260f, -470f),
            new Vector2(220f, 42f));
        generatedCropInventoryPanel.SetActive(false);
    }

    private void RefreshCropInventoryUi()
    {
        if (cropInventoryItemContainer == null)
        {
            return;
        }

        foreach (GameObject generatedItem in generatedCropInventoryItems)
        {
            if (generatedItem != null)
            {
                Destroy(generatedItem);
            }
        }

        generatedCropInventoryItems.Clear();
        GardenCropCatalogResolver.RegisterCatalog(gardenCropCatalog);
        int itemIndex = 0;

        foreach (GardenCropDefinition crop in GardenCropCatalogResolver.GetCrops(gardenCropCatalog))
        {
            if (crop == null || !crop.HasValidId)
            {
                continue;
            }

            int harvestedCount = GardenPlayerProgress.GetHarvestedCropCount(crop.CropId);
            bool isSelected = selectedCropInventoryIds.Contains(crop.CropId);
            string label = isSelected
                ? $"{crop.DisplayName} (equipped; {harvestedCount} spare)"
                : $"{crop.DisplayName} ({harvestedCount} harvested)";
            Toggle item = CreateCropInventoryItem(label, itemIndex);
            item.isOn = isSelected;
            item.interactable = isSelected || harvestedCount > 0;
            string cropId = crop.CropId;
            item.onValueChanged.AddListener(isOn => SetCropInventoryItemSelected(cropId, isOn));
            itemIndex++;
        }

        if (itemIndex == 0)
        {
            SetCropInventoryStatus("No crops are available in the current catalog.");
        }
    }

    private Toggle CreateCropInventoryItem(string label, int index)
    {
        Toggle item = cropInventoryItemPrefab != null
            ? Instantiate(cropInventoryItemPrefab, cropInventoryItemContainer)
            : CreateUiToggle(
                "Generated Crop Inventory Item",
                cropInventoryItemContainer,
                label,
                new Vector2(0f, -index * 42f),
                new Vector2(448f, 36f));
            item.group = null;
        TMP_Text itemText = item.GetComponentInChildren<TMP_Text>(true);

        if (itemText != null)
        {
            itemText.text = label;
        }

        RectTransform itemRect = item.transform as RectTransform;

        if (itemRect != null && cropInventoryItemContainer.GetComponent<LayoutGroup>() == null)
        {
            itemRect.anchorMin = new Vector2(0f, 1f);
            itemRect.anchorMax = new Vector2(0f, 1f);
            itemRect.pivot = new Vector2(0f, 1f);
            itemRect.anchoredPosition = new Vector2(0f, -index * 42f);
            itemRect.sizeDelta = new Vector2(448f, 36f);
        }

        generatedCropInventoryItems.Add(item.gameObject);
        return item;
    }

    private void SetCropInventoryItemSelected(string cropId, bool isSelected)
    {
        if (isSelected)
        {
            selectedCropInventoryIds.Add(cropId);
        }
        else
        {
            selectedCropInventoryIds.Remove(cropId);
        }

        SetCropInventoryStatus(
            selectedCropInventoryIds.Count == 0
                ? "No crops selected."
                : $"{selectedCropInventoryIds.Count} crop(s) selected.");
    }

    private void SetCropInventoryPanelVisible(bool isVisible)
    {
        if (cropInventoryPanel != null)
        {
            cropInventoryPanel.SetActive(isVisible);
        }
    }

    private void SetCropInventoryStatus(string message)
    {
        if (cropInventoryStatusText != null)
        {
            cropInventoryStatusText.text = message;
        }
    }

    private void SetGardenNavigationStatus(string message)
    {
        if (PhotonNetwork.InRoom && roomStatusText != null)
        {
            roomStatusText.text = message;
            return;
        }

        if (connectionPanel != null && connectionPanel.activeInHierarchy &&
            connectionStatusText != null)
        {
            connectionStatusText.text = message;
            return;
        }

        if (lobbyStatusText != null)
        {
            lobbyStatusText.text = message;
        }
    }

    private static Toggle CreateUiToggle(
        string objectName,
        Transform parent,
        string label,
        Vector2 anchoredPosition,
        Vector2 size)
    {
        GameObject toggleObject = new GameObject(
            objectName,
            typeof(RectTransform),
            typeof(Image),
            typeof(Toggle),
            typeof(LayoutElement));
        RectTransform toggleRect = toggleObject.GetComponent<RectTransform>();
        toggleRect.SetParent(parent, false);
        toggleRect.anchorMin = new Vector2(0f, 1f);
        toggleRect.anchorMax = new Vector2(0f, 1f);
        toggleRect.pivot = new Vector2(0f, 1f);
        toggleRect.anchoredPosition = anchoredPosition;
        toggleRect.sizeDelta = size;

        Image background = toggleObject.GetComponent<Image>();
        background.color = new Color(0.12f, 0.31f, 0.19f, 1f);
        Toggle toggle = toggleObject.GetComponent<Toggle>();
        toggle.targetGraphic = background;
        LayoutElement layoutElement = toggleObject.GetComponent<LayoutElement>();
        layoutElement.preferredHeight = 36f;

        GameObject checkmarkObject = new GameObject(
            "Checkmark",
            typeof(RectTransform),
            typeof(Image));
        RectTransform checkmarkRect = checkmarkObject.GetComponent<RectTransform>();
        checkmarkRect.SetParent(toggleObject.transform, false);
        checkmarkRect.anchorMin = new Vector2(0f, 0.5f);
        checkmarkRect.anchorMax = new Vector2(0f, 0.5f);
        checkmarkRect.pivot = new Vector2(0f, 0.5f);
        checkmarkRect.anchoredPosition = new Vector2(10f, 0f);
        checkmarkRect.sizeDelta = new Vector2(18f, 18f);
        Image checkmark = checkmarkObject.GetComponent<Image>();
        checkmark.color = new Color(0.34f, 0.88f, 0.52f, 1f);
        toggle.graphic = checkmark;

        TMP_Text itemLabel = CreateUiText(
            "Label",
            toggleObject.transform,
            new Vector2(40f, 0f),
            new Vector2(size.x - 48f, size.y),
            16f,
            TextAlignmentOptions.Left);
        itemLabel.text = label;
        return toggle;
    }

    private static Transform GetOrCreateGardenCanvas()
    {
        Canvas existingCanvas = FindFirstObjectByType<Canvas>();

        if (FindFirstObjectByType<EventSystem>() == null)
        {
            new GameObject(
                "Garden Menu EventSystem",
                typeof(EventSystem),
                typeof(StandaloneInputModule));
        }

        if (existingCanvas != null)
        {
            return existingCanvas.transform;
        }

        GameObject canvasObject = new GameObject(
            "Garden Runtime Canvas",
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler canvasScaler = canvasObject.GetComponent<CanvasScaler>();
        canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        canvasScaler.referenceResolution = new Vector2(1920f, 1080f);

        return canvas.transform;
    }

    private static RectTransform CreateUiContainer(
        string objectName,
        Transform parent,
        Vector2 anchoredPosition,
        Vector2 size,
        Vector2 anchor)
    {
        GameObject containerObject = new GameObject(objectName, typeof(RectTransform));
        RectTransform rectTransform = containerObject.GetComponent<RectTransform>();
        rectTransform.SetParent(parent, false);
        rectTransform.anchorMin = anchor;
        rectTransform.anchorMax = anchor;
        rectTransform.pivot = anchor;
        rectTransform.anchoredPosition = anchoredPosition;
        rectTransform.sizeDelta = size;
        return rectTransform;
    }

    private static TMP_Text CreateUiText(
        string objectName,
        Transform parent,
        Vector2 anchoredPosition,
        Vector2 size,
        float fontSize,
        TextAlignmentOptions alignment)
    {
        GameObject textObject = new GameObject(objectName, typeof(RectTransform), typeof(TextMeshProUGUI));
        RectTransform rectTransform = textObject.GetComponent<RectTransform>();
        rectTransform.SetParent(parent, false);
        rectTransform.anchorMin = new Vector2(0f, 1f);
        rectTransform.anchorMax = new Vector2(0f, 1f);
        rectTransform.pivot = new Vector2(0f, 1f);
        rectTransform.anchoredPosition = anchoredPosition;
        rectTransform.sizeDelta = size;

        TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
        text.font = TMP_Settings.defaultFontAsset;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = Color.white;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.raycastTarget = false;
        return text;
    }

    private static Button CreateUiButton(
        string objectName,
        Transform parent,
        string label,
        Vector2 anchoredPosition,
        Vector2 size)
    {
        GameObject buttonObject = new GameObject(
            objectName,
            typeof(RectTransform),
            typeof(Image),
            typeof(Button));
        RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
        buttonRect.SetParent(parent, false);
        buttonRect.anchorMin = new Vector2(0f, 1f);
        buttonRect.anchorMax = new Vector2(0f, 1f);
        buttonRect.pivot = new Vector2(0f, 1f);
        buttonRect.anchoredPosition = anchoredPosition;
        buttonRect.sizeDelta = size;

        Image image = buttonObject.GetComponent<Image>();
        image.color = new Color(0.16f, 0.45f, 0.24f, 1f);
        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;

        TMP_Text buttonText = CreateUiText(
            "Label",
            buttonObject.transform,
            Vector2.zero,
            Vector2.zero,
            17f,
            TextAlignmentOptions.Center);
        RectTransform textRect = buttonText.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;
        buttonText.text = label;
        return button;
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

        if (generatedMainMenuGardenUiRoot != null)
        {
            generatedMainMenuGardenUiRoot.SetActive(panelToShow == connectionPanel);
        }

        if (generatedRoomGardenUiRoot != null)
        {
            generatedRoomGardenUiRoot.SetActive(panelToShow == roomPanel);
        }

        if (panelToShow != roomPanel)
        {
            SetCropInventoryPanelVisible(false);
        }

        if (roomListPanel != null)
        {
            roomListPanel.SetActive(panelToShow == lobbyPanel && isRoomListPanelVisible);
        }

        if (createRoomPanel != null)
        {
            createRoomPanel.SetActive(panelToShow == lobbyPanel && isCreateRoomPanelVisible);
        }
    }

    private void SetMenuCursorState()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        Cursor.SetCursor(cursorTexture, cursorHotspot, cursorMode);
    }
}
