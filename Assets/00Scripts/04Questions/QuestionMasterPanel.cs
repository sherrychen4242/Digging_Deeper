using System.Collections.Generic;
using System.Text;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed class QuestionMasterPanel : MonoBehaviour
{
    private const string HostQuizMenuToggleButtonName = "ToggleHostQuizMenuButton";

    [Header("Panel")]
    [SerializeField] private GameObject masterControlRoot;
    [SerializeField] private GameObject hostQuizMenuToggleButton;
    [SerializeField] private TMP_Text statusText;

    [Header("Question Selection")]
    [SerializeField] private TMP_Dropdown questionDropdown;
    [SerializeField] private TMP_Dropdown correctAnswerDropdown;
    [SerializeField] private TMP_Dropdown targetPlayerDropdown;

    [Header("Question Preview")]
    [SerializeField] private TMP_Text selectedQuestionText;
    [SerializeField] private TMP_Text currentQuestionText;
    [SerializeField] private TMP_Text nextQuestionText;
    [SerializeField] private TMP_Text questionListText;

    private readonly List<int> targetActorNumbers = new List<int>();

    private QuestionBankService questionBank;
    private QuestionRoundManager roundManager;
    private int selectedQuestionIndex;
    private bool eventsBound;
    private bool hasRecordedAuthority;
    private bool wasMasterClient;

    public static QuestionMasterPanel Instance { get; private set; }
    public bool IsMenuVisible =>
        PhotonNetwork.IsMasterClient &&
        !QuestionRoundManager.IsAutomaticPresentationEnabled &&
        masterControlRoot != null &&
        masterControlRoot.activeInHierarchy;

    private void Start()
    {
        Instance = this;
        UpdateAuthority();
        TryBindEvents();
        RefreshAll();
    }

    private void Update()
    {
        UpdateAuthority();

        if (!PhotonNetwork.IsMasterClient)
        {
            return;
        }

        TryBindEvents();
        HandleMasterShortcut();
        RefreshCurrentQuestionPreview();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        SetMasterGameplayInputBlocked(false);
        UnbindEvents();
    }

    public void OpenMenu()
    {
        if (PhotonNetwork.IsMasterClient && !QuestionRoundManager.IsAutomaticPresentationEnabled &&
            masterControlRoot != null)
        {
            masterControlRoot.SetActive(true);
            ApplyMasterMenuState();
        }
    }

    public void CloseMenu()
    {
        if (masterControlRoot != null)
        {
            masterControlRoot.SetActive(false);
            ApplyMasterMenuState();
        }
    }

    public void ToggleMenu()
    {
        if (!PhotonNetwork.IsMasterClient || QuestionRoundManager.IsAutomaticPresentationEnabled ||
            masterControlRoot == null)
        {
            return;
        }

        masterControlRoot.SetActive(!masterControlRoot.activeSelf);
        ApplyMasterMenuState();
    }

    public void SelectQuestion(int questionIndex)
    {
        if (questionBank == null || questionIndex < 0 || questionIndex >= questionBank.Questions.Count)
        {
            return;
        }

        selectedQuestionIndex = questionIndex;
        RefreshSelectedQuestionPreview();
    }

    public void SetCorrectAnswer(int optionIndex)
    {
        if (questionBank == null || !questionBank.SetCorrectOption(selectedQuestionIndex, optionIndex))
        {
            return;
        }

        SetStatus($"Answer key set to option {optionIndex + 1}.");
        RefreshAll();
    }

    public void PresentSelectedQuestion()
    {
        if (QuestionRoundManager.IsAutomaticPresentationEnabled)
        {
            SetStatus("Automatic question presentation is enabled.");
            return;
        }

        if (roundManager == null)
        {
            SetStatus("Quiz manager is not ready yet.");
            return;
        }

        int targetActorNumber = GetSelectedTargetActorNumber();

        if (!roundManager.PresentQuestion(selectedQuestionIndex, targetActorNumber))
        {
            SetStatus("Set a valid answer key before presenting this question.");
            return;
        }

        SetStatus(targetActorNumber == 0
            ? "Question presented to all players."
            : "Question presented to the selected player.");
        RefreshAll();
    }

    public void RefreshPlayers()
    {
        RefreshTargetPlayerDropdown();
    }

    private void UpdateAuthority()
    {
        bool isMasterClient = PhotonNetwork.IsMasterClient;
        bool isAutomaticPresentationEnabled = QuestionRoundManager.IsAutomaticPresentationEnabled;

        ResolveHostToggleReference();

        if (hostQuizMenuToggleButton != null)
        {
            bool shouldShowHostQuizMenuToggle =
                isMasterClient && !isAutomaticPresentationEnabled;
            hostQuizMenuToggleButton.SetActive(shouldShowHostQuizMenuToggle);

            Button hostQuizMenuButton = hostQuizMenuToggleButton.GetComponentInChildren<Button>(true);

            if (hostQuizMenuButton != null)
            {
                hostQuizMenuButton.interactable = shouldShowHostQuizMenuToggle;
            }
        }

        if (isAutomaticPresentationEnabled && masterControlRoot != null &&
            masterControlRoot.activeSelf)
        {
            masterControlRoot.SetActive(false);
        }

        if (hasRecordedAuthority && wasMasterClient == isMasterClient)
        {
            ApplyMasterMenuState();
            return;
        }

        hasRecordedAuthority = true;
        wasMasterClient = isMasterClient;

        if (masterControlRoot != null)
        {
            // Keep the setup panel closed by default when entering gameplay.
            // This avoids freezing time during initial spawn/setup for host.
            masterControlRoot.SetActive(false);
        }

        ApplyMasterMenuState();
    }

    private void HandleMasterShortcut()
    {
        bool requestedKeyboardToggle = Input.GetKeyDown(KeyCode.Q);
        bool requestedGamepadToggle = Gamepad.current?.selectButton.wasPressedThisFrame == true;

        if (QuestionRoundManager.IsAutomaticPresentationEnabled ||
            (!requestedKeyboardToggle && !requestedGamepadToggle) ||
            IsTypingIntoInputField())
        {
            return;
        }

        ToggleMenu();
    }

    private static bool IsTypingIntoInputField()
    {
        if (EventSystem.current == null)
        {
            return false;
        }

        GameObject focusedObject = EventSystem.current.currentSelectedGameObject;

        if (focusedObject == null)
        {
            return false;
        }

        return focusedObject.GetComponent<TMP_InputField>() != null ||
            focusedObject.GetComponent<InputField>() != null;
    }

    private void ResolveHostToggleReference()
    {
        if (hostQuizMenuToggleButton != null)
        {
            return;
        }

        Transform foundToggleTransform = transform.Find(HostQuizMenuToggleButtonName);

        if (foundToggleTransform == null)
        {
            GameObject foundToggleObject = GameObject.Find(HostQuizMenuToggleButtonName);
            foundToggleTransform = foundToggleObject != null
                ? foundToggleObject.transform
                : null;
        }

        if (foundToggleTransform != null)
        {
            hostQuizMenuToggleButton = foundToggleTransform.gameObject;
        }
    }

    private void ApplyMasterMenuState()
    {
        UpdateCursorState();
        UpdateMasterGameplayInputState();
    }

    private void UpdateCursorState()
    {
        if (MatchSummaryOverlay.IsSummaryVisible || PauseMenuController.IsAnyMenuOpen)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            return;
        }

        bool shouldShowCursor = IsMenuVisible;

        if (shouldShowCursor)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void UpdateMasterGameplayInputState()
    {
        if (!PhotonNetwork.IsMasterClient)
        {
            return;
        }

        bool shouldBlockInput = IsMenuVisible;
        SetMasterGameplayInputBlocked(shouldBlockInput);
    }

    private static void SetMasterGameplayInputBlocked(bool isBlocked)
    {
        PlayerStats localPlayer = PlayerStats.LocalPlayer;

        if (localPlayer == null)
        {
            return;
        }

        NetworkPlayerController playerController =
            localPlayer.GetComponent<NetworkPlayerController>();
        playerController?.SetQuestionInputBlocked(isBlocked);

        VoxelInteractor voxelInteractor = localPlayer.GetComponent<VoxelInteractor>();
        voxelInteractor?.SetQuestionInputBlocked(isBlocked);
    }

    private void TryBindEvents()
    {
        QuestionBankService newQuestionBank = QuestionBankService.EnsureInstance();
        QuestionRoundManager newRoundManager = QuestionRoundManager.Instance ??
            FindFirstObjectByType<QuestionRoundManager>();

        if (eventsBound && questionBank == newQuestionBank && roundManager == newRoundManager)
        {
            return;
        }

        UnbindEvents();
        questionBank = newQuestionBank;
        roundManager = newRoundManager;

        if (questionBank != null)
        {
            questionBank.BankChanged += HandleQuestionBankChanged;
        }

        if (roundManager != null)
        {
            roundManager.QuestionChanged += RefreshAll;
        }

        eventsBound = true;
    }

    private void UnbindEvents()
    {
        if (!eventsBound)
        {
            return;
        }

        if (questionBank != null)
        {
            questionBank.BankChanged -= HandleQuestionBankChanged;
        }

        if (roundManager != null)
        {
            roundManager.QuestionChanged -= RefreshAll;
        }

        eventsBound = false;
    }

    private void HandleQuestionBankChanged(QuestionBankService changedQuestionBank)
    {
        RefreshAll();
    }

    private void RefreshAll()
    {
        if (questionBank == null)
        {
            return;
        }

        RefreshQuestionDropdown();
        RefreshCorrectAnswerDropdown();
        RefreshTargetPlayerDropdown();
        RefreshSelectedQuestionPreview();
        RefreshCurrentQuestionPreview();
        RefreshQuestionList();
    }

    private void RefreshQuestionDropdown()
    {
        if (questionDropdown == null)
        {
            return;
        }

        List<TMP_Dropdown.OptionData> options = new List<TMP_Dropdown.OptionData>();

        for (int questionIndex = 0; questionIndex < questionBank.Questions.Count; questionIndex++)
        {
            QuizQuestion question = questionBank.Questions[questionIndex];
            string promptPreview = question.Prompt.Length > 56
                ? $"{question.Prompt.Substring(0, 56)}..."
                : question.Prompt;
            options.Add(new TMP_Dropdown.OptionData($"{questionIndex + 1}. {promptPreview}"));
        }

        selectedQuestionIndex = Mathf.Clamp(
            selectedQuestionIndex,
            0,
            Mathf.Max(0, questionBank.Questions.Count - 1));
        questionDropdown.ClearOptions();
        questionDropdown.AddOptions(options);
        questionDropdown.SetValueWithoutNotify(selectedQuestionIndex);
    }

    private void RefreshCorrectAnswerDropdown()
    {
        if (correctAnswerDropdown == null || questionBank.Questions.Count == 0)
        {
            return;
        }

        correctAnswerDropdown.ClearOptions();
        correctAnswerDropdown.AddOptions(new List<string> { "Option 1", "Option 2", "Option 3", "Option 4" });

        QuizQuestion selectedQuestion = questionBank.GetQuestion(selectedQuestionIndex);
        int answerIndex = selectedQuestion != null && selectedQuestion.HasCorrectOption
            ? selectedQuestion.CorrectOptionIndex
            : 0;
        correctAnswerDropdown.SetValueWithoutNotify(answerIndex);
    }

    private void RefreshTargetPlayerDropdown()
    {
        if (targetPlayerDropdown == null)
        {
            return;
        }

        targetActorNumbers.Clear();
        targetActorNumbers.Add(0);
        List<TMP_Dropdown.OptionData> options = new List<TMP_Dropdown.OptionData>
        {
            new TMP_Dropdown.OptionData("All players")
        };

        foreach (Player player in PhotonNetwork.PlayerList)
        {
            if (player.IsMasterClient)
            {
                continue;
            }

            targetActorNumbers.Add(player.ActorNumber);
            options.Add(new TMP_Dropdown.OptionData(player.NickName));
        }

        targetPlayerDropdown.ClearOptions();
        targetPlayerDropdown.AddOptions(options);
        targetPlayerDropdown.SetValueWithoutNotify(0);
    }

    private void RefreshSelectedQuestionPreview()
    {
        if (selectedQuestionText == null || questionBank == null)
        {
            return;
        }

        selectedQuestionText.text = FormatQuestion(questionBank.GetQuestion(selectedQuestionIndex));
    }

    private void RefreshCurrentQuestionPreview()
    {
        if (currentQuestionText == null || nextQuestionText == null || questionBank == null)
        {
            return;
        }

        QuizQuestion currentQuestion = roundManager != null
            ? questionBank.GetQuestion(roundManager.CurrentQuestionIndex)
            : null;
        currentQuestionText.text = currentQuestion == null
            ? "No question is currently active."
            : $"Current ({roundManager.GetRemainingSeconds()}s)\n{FormatQuestion(currentQuestion)}";

        int nextQuestionIndex = roundManager != null && roundManager.HasActiveQuestion
            ? roundManager.CurrentQuestionIndex + 1
            : selectedQuestionIndex;
        nextQuestionText.text = nextQuestionIndex >= 0 && nextQuestionIndex < questionBank.Questions.Count
            ? $"Next\n{FormatQuestion(questionBank.GetQuestion(nextQuestionIndex))}"
            : "No next question.";
    }

    private void RefreshQuestionList()
    {
        if (questionListText == null || questionBank == null)
        {
            return;
        }

        StringBuilder questionListBuilder = new StringBuilder();

        for (int questionIndex = 0; questionIndex < questionBank.Questions.Count; questionIndex++)
        {
            QuizQuestion question = questionBank.Questions[questionIndex];
            bool isCurrentQuestion = roundManager != null &&
                questionIndex == roundManager.CurrentQuestionIndex;
            questionListBuilder.Append(isCurrentQuestion ? "> " : "  ");
            questionListBuilder.Append(questionIndex + 1);
            questionListBuilder.Append(question.HasCorrectOption ? ". " : " [key needed] ");
            questionListBuilder.AppendLine(question.Prompt);
        }

        questionListText.text = questionListBuilder.ToString();
    }

    private int GetSelectedTargetActorNumber()
    {
        if (targetPlayerDropdown == null || targetPlayerDropdown.value < 0 ||
            targetPlayerDropdown.value >= targetActorNumbers.Count)
        {
            return 0;
        }

        return targetActorNumbers[targetPlayerDropdown.value];
    }

    private void SetStatus(string status)
    {
        if (statusText != null)
        {
            statusText.text = status;
        }
    }

    private static string FormatQuestion(QuizQuestion question)
    {
        if (question == null)
        {
            return "Question unavailable.";
        }

        return $"{question.Prompt}\nA. {question.Options[0]}\nB. {question.Options[1]}\nC. {question.Options[2]}\nD. {question.Options[3]}";
    }
}