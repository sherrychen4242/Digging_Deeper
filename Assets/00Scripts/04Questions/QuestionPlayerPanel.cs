using TMPro;
using Photon.Pun;
using UnityEngine;
using UnityEngine.UI;

public sealed class QuestionPlayerPanel : MonoBehaviour
{
    private const float AnswerResultDisplayDuration = 2f;

    [SerializeField] private GameObject questionPanel;
    [SerializeField] private TMP_Text questionText;
    [SerializeField] private TMP_Text countdownText;
    [SerializeField] private TMP_Text feedbackText;
    [SerializeField] private Button[] optionButtons = new Button[4];
    [SerializeField] private TMP_Text[] optionLabels = new TMP_Text[4];

    [Header("Audio")]
    [SerializeField, Min(0)] private int countdownSoundStartSeconds = 5;

    private QuestionBankService questionBank;
    private QuestionRoundManager roundManager;
    private int displayedQuestionIndex = -1;
    private bool eventsBound;
    private bool isWaitingToCloseAfterAnswer;
    private bool hasClosedQuestionAfterAnswer;
    private float hideQuestionPanelAtTime;
    private int lastCountdownSoundSecond = -1;

    private void Start()
    {
        SetLocalGameplayInputBlocked(false);
        SetPanelVisible(false);
        TryBindEvents();
    }

    private void Update()
    {
        TryBindEvents();

        if (roundManager == null || !roundManager.ShouldShowQuestionForLocalPlayer ||
            roundManager.IsCurrentQuestionExpired)
        {
            isWaitingToCloseAfterAnswer = false;
            hasClosedQuestionAfterAnswer = false;
            SetPanelVisible(false);
            return;
        }

        if (hasClosedQuestionAfterAnswer)
        {
            SetPanelVisible(false);
            return;
        }

        if (isWaitingToCloseAfterAnswer && Time.unscaledTime >= hideQuestionPanelAtTime)
        {
            isWaitingToCloseAfterAnswer = false;
            hasClosedQuestionAfterAnswer = true;
            SetPanelVisible(false);
            roundManager.NotifyLocalQuestionPanelHidden(displayedQuestionIndex);
            PlayerStats.LocalPlayer?.RequestQuestionAnswerImmunity();
            return;
        }

        EnsureQuestionCursorVisible();

        if (displayedQuestionIndex != roundManager.CurrentQuestionIndex)
        {
            ShowCurrentQuestion();
        }

        if (countdownText != null)
        {
            countdownText.text = $"{roundManager.GetRemainingSeconds()} seconds";
        }

        PlayCountdownSound(roundManager.GetRemainingSeconds());
    }

    private void OnDestroy()
    {
        AudioManager.StopInterruptibleSound(AudioCue.QuestionCountdown);
        SetLocalGameplayInputBlocked(false);
        UnbindEvents();
    }

    public void SelectOptionOne()
    {
        SubmitAnswer(0);
    }

    public void SelectOptionTwo()
    {
        SubmitAnswer(1);
    }

    public void SelectOptionThree()
    {
        SubmitAnswer(2);
    }

    public void SelectOptionFour()
    {
        SubmitAnswer(3);
    }

    private void SubmitAnswer(int optionIndex)
    {
        if (roundManager == null || !roundManager.SubmitAnswer(optionIndex))
        {
            return;
        }

        SetOptionButtonsInteractable(false);
        ShowLocalAnswerFeedback(optionIndex);
        isWaitingToCloseAfterAnswer = true;
        hideQuestionPanelAtTime = Time.unscaledTime + AnswerResultDisplayDuration;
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
            roundManager.QuestionChanged += HandleQuestionChanged;
            roundManager.LocalAnswerResolved += HandleAnswerResolved;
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
            roundManager.QuestionChanged -= HandleQuestionChanged;
            roundManager.LocalAnswerResolved -= HandleAnswerResolved;
        }

        eventsBound = false;
    }

    private void HandleQuestionBankChanged(QuestionBankService changedQuestionBank)
    {
        ShowCurrentQuestion();
    }

    private void HandleQuestionChanged()
    {
        displayedQuestionIndex = -1;
        isWaitingToCloseAfterAnswer = false;
        hasClosedQuestionAfterAnswer = false;

        if (roundManager != null && roundManager.ShouldShowQuestionForLocalPlayer)
        {
            ShowCurrentQuestion();
        }
    }

    private void HandleAnswerResolved(bool isCorrect, int energyReward)
    {
        AudioManager.PlaySound(
            isCorrect ? AudioCue.PlayerAnsweredCorrectly : AudioCue.PlayerAnsweredIncorrectly);

        if (feedbackText != null)
        {
            feedbackText.text = isCorrect
                ? $"Correct. +{energyReward} energy"
                : $"Incorrect. +{energyReward} energy";
        }

        isWaitingToCloseAfterAnswer = true;
        hideQuestionPanelAtTime = Time.unscaledTime + AnswerResultDisplayDuration;
    }

    private void ShowLocalAnswerFeedback(int selectedOptionIndex)
    {
        if (feedbackText == null || questionBank == null || roundManager == null)
        {
            return;
        }

        QuizQuestion currentQuestion =
            questionBank.GetQuestion(roundManager.CurrentQuestionIndex);

        if (currentQuestion == null || !currentQuestion.HasCorrectOption)
        {
            feedbackText.text = "Answer submitted.";
            return;
        }

        bool isCorrect = selectedOptionIndex == currentQuestion.CorrectOptionIndex;
        int energyReward = isCorrect
            ? QuestionRoundManager.CorrectAnswerEnergyReward
            : QuestionRoundManager.IncorrectAnswerEnergyReward;

        feedbackText.text = isCorrect
            ? $"Correct. +{energyReward} energy"
            : $"Incorrect. +{energyReward} energy";
    }

    private void ShowCurrentQuestion()
    {
        if (roundManager == null || questionBank == null ||
            !roundManager.ShouldShowQuestionForLocalPlayer)
        {
            return;
        }

        QuizQuestion question = questionBank.GetQuestion(roundManager.CurrentQuestionIndex);

        if (question == null)
        {
            return;
        }

        displayedQuestionIndex = roundManager.CurrentQuestionIndex;

        if (questionText != null)
        {
            questionText.text = question.Prompt;
        }

        for (int optionIndex = 0; optionIndex < optionLabels.Length && optionIndex < question.Options.Length; optionIndex++)
        {
            if (optionLabels[optionIndex] != null)
            {
                optionLabels[optionIndex].text = question.Options[optionIndex];
            }
        }

        if (feedbackText != null)
        {
            feedbackText.text = string.Empty;
        }

        isWaitingToCloseAfterAnswer = false;
        hasClosedQuestionAfterAnswer = false;
        lastCountdownSoundSecond = -1;
        SetOptionButtonsInteractable(!roundManager.HasSubmittedLocalAnswer);
        SetPanelVisible(true);
        AudioManager.PlaySound(AudioCue.QuestionAppeared);
    }

    private void SetPanelVisible(bool isVisible)
    {
        if (questionPanel != null && questionPanel.activeSelf != isVisible)
        {
            questionPanel.SetActive(isVisible);
        }

        SetLocalGameplayInputBlocked(isVisible);

        if (isVisible)
        {
            EnsureQuestionCursorVisible();
        }
        else if (!IsMasterMenuVisible() && !MatchSummaryOverlay.IsSummaryVisible &&
                 !PauseMenuController.IsAnyMenuOpen)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        if (!isVisible)
        {
            AudioManager.StopInterruptibleSound(AudioCue.QuestionCountdown);
            lastCountdownSoundSecond = -1;
        }
    }

    private void PlayCountdownSound(int remainingSeconds)
    {
        if (remainingSeconds == lastCountdownSoundSecond)
        {
            return;
        }

        lastCountdownSoundSecond = remainingSeconds;

        if (remainingSeconds > 0 && remainingSeconds <= countdownSoundStartSeconds)
        {
            AudioManager.PlayInterruptibleSound(AudioCue.QuestionCountdown);
        }
    }

    private static bool IsMasterMenuVisible()
    {
        QuestionMasterPanel masterPanel = QuestionMasterPanel.Instance;
        return masterPanel != null && masterPanel.IsMenuVisible;
    }

    private static void SetLocalGameplayInputBlocked(bool isBlocked)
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

    private static void EnsureQuestionCursorVisible()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void SetOptionButtonsInteractable(bool interactable)
    {
        foreach (Button optionButton in optionButtons)
        {
            if (optionButton != null)
            {
                optionButton.interactable = interactable;
            }
        }
    }
}