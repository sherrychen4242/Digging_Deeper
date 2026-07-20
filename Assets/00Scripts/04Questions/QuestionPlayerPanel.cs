using TMPro;
using Photon.Pun;
using UnityEngine;
using UnityEngine.UI;

public sealed class QuestionPlayerPanel : MonoBehaviour
{
    [SerializeField] private GameObject questionPanel;
    [SerializeField] private TMP_Text questionText;
    [SerializeField] private TMP_Text countdownText;
    [SerializeField] private TMP_Text feedbackText;
    [SerializeField] private Button[] optionButtons = new Button[4];
    [SerializeField] private TMP_Text[] optionLabels = new TMP_Text[4];

    private QuestionBankService questionBank;
    private QuestionRoundManager roundManager;
    private int displayedQuestionIndex = -1;
    private bool eventsBound;

    private void Start()
    {
        SetPanelVisible(false);
        TryBindEvents();
    }

    private void Update()
    {
        TryBindEvents();

        if (roundManager == null || !roundManager.ShouldShowQuestionForLocalPlayer ||
            roundManager.IsCurrentQuestionExpired)
        {
            SetPanelVisible(false);
            return;
        }

        if (displayedQuestionIndex != roundManager.CurrentQuestionIndex)
        {
            ShowCurrentQuestion();
        }

        if (countdownText != null)
        {
            countdownText.text = $"{roundManager.GetRemainingSeconds()} seconds";
        }
    }

    private void OnDestroy()
    {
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

        if (feedbackText != null)
        {
            feedbackText.text = "Answer submitted.";
        }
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

        if (roundManager != null && roundManager.ShouldShowQuestionForLocalPlayer)
        {
            ShowCurrentQuestion();
        }
    }

    private void HandleAnswerResolved(bool isCorrect, int energyReward)
    {
        if (feedbackText != null)
        {
            feedbackText.text = isCorrect
                ? $"Correct. +{energyReward} energy"
                : $"Incorrect. +{energyReward} energy";
        }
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

        SetOptionButtonsInteractable(!roundManager.HasSubmittedLocalAnswer);
        SetPanelVisible(true);
    }

    private void SetPanelVisible(bool isVisible)
    {
        if (questionPanel != null && questionPanel.activeSelf != isVisible)
        {
            questionPanel.SetActive(isVisible);
        }

        if (PhotonNetwork.IsMasterClient)
        {
            return;
        }

        if (isVisible)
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