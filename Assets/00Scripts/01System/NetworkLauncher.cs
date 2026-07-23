using System;
using System.Collections.Generic;
using System.Text;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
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

    [Header("Statistics UI")]
    [SerializeField] private LocalStatisticsOverlay statisticsOverlay;

    [Header("Garden UI")]
    [SerializeField] private string gardenSceneName = "Garden";
    [SerializeField] private GardenCropCatalog gardenCropCatalog;
    [SerializeField] private Button gardenButton;
    [SerializeField] private Transform cropLoadoutButtonContainer;
    [SerializeField] private Button cropLoadoutButtonPrefab;
    [SerializeField] private TMP_Text cropLoadoutStatusText;

    [Header("Developer Shortcuts")]
    [SerializeField] private bool enableResetSavedProgressShortcut;

    private const string GameVersion = "0.1";
    private const byte MaximumPlayers = 60;

    private readonly Dictionary<string, RoomInfo> cachedRoomList =
        new Dictionary<string, RoomInfo>();
    private readonly System.Collections.Generic.List<GameObject> generatedGardenLoadoutButtons =
        new System.Collections.Generic.List<GameObject>();

    private GameObject generatedGardenUiRoot;
    private bool gardenUiBound;
    private bool openingGardenAfterLeavingRoom;
    private bool isCreateRoomPanelVisible;
    private bool isRoomListPanelVisible;
    private int roomListPageIndex;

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
        RefreshGardenLoadoutUi();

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

    public void OpenGarden()
    {
        GardenCropCatalogResolver.RegisterCatalog(gardenCropCatalog);

        if (!Application.CanStreamedLevelBeLoaded(gardenSceneName))
        {
            SetGardenLoadoutStatus(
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

    public void PrepareCropForNextSession(string cropId)
    {
        GardenCropDefinition crop = GardenCropCatalogResolver.FindCrop(gardenCropCatalog, cropId);

        if (crop == null)
        {
            SetGardenLoadoutStatus("That crop is not available in the current catalog.");
            return;
        }

        if (GardenPlayerProgress.TryPrepareCropForNextSession(crop.CropId))
        {
            SetGardenLoadoutStatus(
                $"{crop.DisplayName} will be consumed when your next game session begins.");
        }
        else
        {
            SetGardenLoadoutStatus(
                $"You need an unprepared harvested {crop.DisplayName} to use it next session.");
        }

        RefreshGardenLoadoutUi();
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
        SetCreateRoomPanelVisible(false);
        SetRoomListPanelVisible(false);
        ShowOnlyPanel(lobbyPanel);
        SetQuestionWorkbookPanelVisible(false);
        lobbyStatusText.text = "Connected. Create or join a room.";
        SetLobbyButtonsInteractable(true);
    }

    private void ShowRoomPanel()
    {
        SetCreateRoomPanelVisible(false);
        SetRoomListPanelVisible(false);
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
        if (gardenButton != null && cropLoadoutButtonContainer != null &&
            cropLoadoutStatusText != null)
        {
            return;
        }

        Transform canvasTransform = GetOrCreateGardenCanvas();

        if (generatedGardenUiRoot == null)
        {
            RectTransform root = CreateUiContainer(
                "Garden Runtime Menu",
                canvasTransform,
                new Vector2(-18f, 18f),
                new Vector2(340f, 330f),
                new Vector2(1f, 0f));
            generatedGardenUiRoot = root.gameObject;
            Image rootImage = generatedGardenUiRoot.AddComponent<Image>();
            rootImage.color = new Color(0.04f, 0.13f, 0.10f, 0.92f);

            if (gardenButton == null)
            {
                gardenButton = CreateUiButton(
                    "Open Garden Button",
                    root,
                    "Garden",
                    new Vector2(14f, -14f),
                    new Vector2(312f, 40f));
            }

            if (cropLoadoutStatusText == null)
            {
                cropLoadoutStatusText = CreateUiText(
                    "Garden Loadout Status",
                    root,
                    new Vector2(14f, -62f),
                    new Vector2(312f, 74f),
                    17f,
                    TextAlignmentOptions.TopLeft);
            }

            CreateUiText(
                "Garden Crop Loadout Title",
                root,
                new Vector2(14f, -142f),
                new Vector2(312f, 26f),
                19f,
                TextAlignmentOptions.Left).text = "Session Crops";

            if (cropLoadoutButtonContainer == null)
            {
                cropLoadoutButtonContainer = CreateUiContainer(
                    "Garden Loadout Buttons",
                    root,
                    new Vector2(14f, -170f),
                    new Vector2(312f, 138f),
                    new Vector2(0f, 1f));
            }
        }
    }

    private void BindGardenUi()
    {
        if (gardenUiBound || gardenButton == null)
        {
            return;
        }

        gardenButton.onClick.AddListener(OpenGarden);
        gardenUiBound = true;
    }

    private void RefreshGardenLoadoutUi()
    {
        if (cropLoadoutButtonContainer == null)
        {
            return;
        }

        foreach (GameObject generatedButton in generatedGardenLoadoutButtons)
        {
            if (generatedButton != null)
            {
                Destroy(generatedButton);
            }
        }

        generatedGardenLoadoutButtons.Clear();
        GardenCropCatalogResolver.RegisterCatalog(gardenCropCatalog);
        System.Collections.Generic.IReadOnlyList<string> preparedCrops =
            GardenPlayerProgress.GetPreparedCropIds();
        int buttonIndex = 0;

        foreach (GardenCropDefinition crop in GardenCropCatalogResolver.GetCrops(gardenCropCatalog))
        {
            if (crop == null || !crop.HasValidId)
            {
                continue;
            }

            int harvestedCount = GardenPlayerProgress.GetHarvestedCropCount(crop.CropId);
            bool alreadyPrepared = ContainsCrop(preparedCrops, crop.CropId);
            Button button = CreateLoadoutButton(
                $"Use {crop.DisplayName} ({harvestedCount})",
                buttonIndex);
            string cropId = crop.CropId;
            button.onClick.AddListener(() => PrepareCropForNextSession(cropId));
            button.interactable = harvestedCount > 0 && !alreadyPrepared;
            buttonIndex++;
        }

        string preparedText = preparedCrops.Count == 0
            ? "Harvest a crop to prepare its session effect."
            : $"Prepared: {string.Join(", ", preparedCrops)}";
        SetGardenLoadoutStatus(preparedText);
    }

    private Button CreateLoadoutButton(string label, int index)
    {
        Button button = cropLoadoutButtonPrefab != null
            ? Instantiate(cropLoadoutButtonPrefab, cropLoadoutButtonContainer)
            : CreateUiButton(
                "Generated Session Crop Button",
                cropLoadoutButtonContainer,
                label,
                new Vector2(0f, -index * 38f),
                new Vector2(312f, 32f));
        TMP_Text buttonText = button.GetComponentInChildren<TMP_Text>(true);

        if (buttonText != null)
        {
            buttonText.text = label;
        }

        RectTransform buttonRect = button.transform as RectTransform;

        if (buttonRect != null && cropLoadoutButtonContainer.GetComponent<LayoutGroup>() == null)
        {
            buttonRect.anchorMin = new Vector2(0f, 1f);
            buttonRect.anchorMax = new Vector2(0f, 1f);
            buttonRect.pivot = new Vector2(0f, 1f);
            buttonRect.anchoredPosition = new Vector2(0f, -index * 38f);
            buttonRect.sizeDelta = new Vector2(312f, 32f);
        }

        generatedGardenLoadoutButtons.Add(button.gameObject);
        return button;
    }

    private void SetGardenLoadoutStatus(string message)
    {
        if (cropLoadoutStatusText != null)
        {
            cropLoadoutStatusText.text = message;
        }
    }

    private static bool ContainsCrop(
        System.Collections.Generic.IReadOnlyList<string> cropIds,
        string cropId)
    {
        foreach (string existingCropId in cropIds)
        {
            if (string.Equals(existingCropId, cropId, System.StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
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

        if (roomListPanel != null)
        {
            roomListPanel.SetActive(panelToShow == lobbyPanel && isRoomListPanelVisible);
        }

        if (createRoomPanel != null)
        {
            createRoomPanel.SetActive(panelToShow == lobbyPanel && isCreateRoomPanelVisible);
        }
    }

    private static void SetMenuCursorState()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }
}
