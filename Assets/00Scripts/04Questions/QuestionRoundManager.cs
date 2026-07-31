using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class QuestionRoundManager : MonoBehaviourPunCallbacks, IOnEventCallback
{
    public const float QuestionDurationSeconds = 30f;
    public const int CorrectAnswerEnergyReward = 100;
    public const int IncorrectAnswerEnergyReward = 20;
    public const string AutomaticPresentationRoomPropertyKey = "AutomaticQuestionPresentation";
    public const string RandomPresentationRoomPropertyKey = "RandomQuestionPresentation";
    public const string QuestionCooldownRoomPropertyKey = "QuestionPresentationCooldown";
    public const float DefaultQuestionCooldownSeconds = 10f;
    public const float MinimumQuestionCooldownSeconds = 1f;
    public const float MaximumQuestionCooldownSeconds = 120f;

    public static QuestionRoundManager Instance { get; private set; }

    public event Action QuestionChanged;
    public event Action<bool, int> LocalAnswerResolved;

    public int CurrentQuestionIndex { get; private set; } = -1;
    public int CurrentTargetActorNumber { get; private set; }
    public double CurrentQuestionEndTime { get; private set; }
    public bool HasSubmittedLocalAnswer { get; private set; }
    public bool HasActiveQuestion => CurrentQuestionIndex >= 0;
    public bool IsQuestionPresentationInProgress =>
        HasActiveQuestion && !IsCurrentQuestionExpired;
    public bool ShouldShowQuestionForLocalPlayer =>
        IsQuestionPresentationInProgress &&
        (!PhotonNetwork.IsMasterClient || IsAutomaticPresentationEnabled) &&
        (CurrentTargetActorNumber == 0 ||
            (PhotonNetwork.LocalPlayer != null &&
             CurrentTargetActorNumber == PhotonNetwork.LocalPlayer.ActorNumber));

    public static bool IsAutomaticPresentationEnabled =>
        TryGetRoomBoolean(AutomaticPresentationRoomPropertyKey);

    public static bool IsRandomPresentationEnabled =>
        TryGetRoomBoolean(RandomPresentationRoomPropertyKey);

    public static float QuestionCooldownSeconds => GetQuestionCooldownSeconds();

    private readonly HashSet<int> playersWhoAnswered = new HashSet<int>();
    private readonly HashSet<int> playersWhoFinishedQuestion = new HashSet<int>();
    private ProceduralVoxelWorld proceduralWorld;
    private bool wasAutomaticPresentationEnabled;
    private double nextAutomaticPresentationTime;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        UpdateAutomaticPresentation();
    }

    public bool PresentQuestion(int questionIndex, int targetActorNumber = 0)
    {
        return PresentQuestion(questionIndex, targetActorNumber, QuestionDurationSeconds);
    }

    private bool PresentQuestion(
        int questionIndex,
        int targetActorNumber,
        float presentationDurationSeconds)
    {
        if (!PhotonNetwork.IsMasterClient)
        {
            return false;
        }

        QuizQuestion question = QuestionBankService.EnsureInstance().GetQuestion(questionIndex);

        if (question == null || !question.HasCorrectOption)
        {
            return false;
        }

        double endTime = PhotonNetwork.Time + Mathf.Max(0f, presentationDurationSeconds);
        ApplyQuestionPresentation(questionIndex, targetActorNumber, endTime);

        RaiseEventOptions raiseEventOptions = targetActorNumber == 0
            ? new RaiseEventOptions { Receivers = ReceiverGroup.Others }
            : new RaiseEventOptions { TargetActors = new[] { targetActorNumber } };

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.PresentQuestion,
            new object[] { questionIndex, targetActorNumber, endTime },
            raiseEventOptions,
            SendOptions.SendReliable);
        return true;
    }

    public bool SubmitAnswer(int optionIndex)
    {
        if (!ShouldShowQuestionForLocalPlayer || HasSubmittedLocalAnswer || IsCurrentQuestionExpired ||
            optionIndex < 0 || optionIndex >= 4)
        {
            return false;
        }

        HasSubmittedLocalAnswer = true;
        QuestionChanged?.Invoke();

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.SubmitQuestionAnswer,
            new object[] { CurrentQuestionIndex, optionIndex },
            new RaiseEventOptions { Receivers = ReceiverGroup.MasterClient },
            SendOptions.SendReliable);
        return true;
    }

    public void NotifyLocalQuestionPanelHidden(int questionIndex)
    {
        if (!ShouldShowQuestionForLocalPlayer || questionIndex != CurrentQuestionIndex)
        {
            return;
        }

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.QuestionPresentationFinished,
            new object[] { questionIndex, CurrentQuestionEndTime },
            new RaiseEventOptions { Receivers = ReceiverGroup.MasterClient },
            SendOptions.SendReliable);
    }

    public bool ShouldPauseEnemyAttacksFor(PlayerStats playerStats)
    {
        if (playerStats == null || playerStats.HasUnlimitedResources ||
            !IsQuestionPresentationInProgress || playerStats.photonView.Owner == null)
        {
            return false;
        }

        int actorNumber = playerStats.photonView.Owner.ActorNumber;
        return (CurrentTargetActorNumber == 0 || CurrentTargetActorNumber == actorNumber) &&
            !playersWhoFinishedQuestion.Contains(actorNumber);
    }

    public int GetRemainingSeconds()
    {
        if (!HasActiveQuestion)
        {
            return 0;
        }

        return Mathf.Max(0, Mathf.CeilToInt((float)(CurrentQuestionEndTime - PhotonNetwork.Time)));
    }

    public bool IsCurrentQuestionExpired =>
        HasActiveQuestion && PhotonNetwork.Time >= CurrentQuestionEndTime;

    public void OnEvent(EventData photonEvent)
    {
        switch (photonEvent.Code)
        {
            case GameplayEventCodes.PresentQuestion:
                HandleQuestionPresentation(photonEvent.CustomData);
                break;
            case GameplayEventCodes.SubmitQuestionAnswer:
                HandleAnswerSubmission(photonEvent);
                break;
            case GameplayEventCodes.QuestionAnswerResult:
                HandleAnswerResult(photonEvent.CustomData);
                break;
            case GameplayEventCodes.QuestionPresentationFinished:
                HandleQuestionPresentationFinished(photonEvent);
                break;
        }
    }

    private void HandleQuestionPresentation(object eventData)
    {
        if (eventData is not object[] data || data.Length != 3)
        {
            return;
        }

        ApplyQuestionPresentation((int)data[0], (int)data[1], (double)data[2]);
    }

    private void ApplyQuestionPresentation(int questionIndex, int targetActorNumber, double endTime)
    {
        CurrentQuestionIndex = questionIndex;
        CurrentTargetActorNumber = targetActorNumber;
        CurrentQuestionEndTime = endTime;
        HasSubmittedLocalAnswer = false;
        playersWhoAnswered.Clear();
        playersWhoFinishedQuestion.Clear();
        QuestionChanged?.Invoke();
    }

    private void HandleQuestionPresentationFinished(EventData photonEvent)
    {
        if (!PhotonNetwork.IsMasterClient || photonEvent.CustomData is not object[] data ||
            data.Length != 2 || data[0] is not int questionIndex || data[1] is not double endTime ||
            questionIndex != CurrentQuestionIndex ||
            !Mathf.Approximately((float)endTime, (float)CurrentQuestionEndTime) ||
            !IsQuestionPresentationInProgress ||
            !CanActorAnswer(photonEvent.Sender) || !playersWhoAnswered.Contains(photonEvent.Sender))
        {
            return;
        }

        playersWhoFinishedQuestion.Add(photonEvent.Sender);
    }

    private void UpdateAutomaticPresentation()
    {
        if (!PhotonNetwork.IsMasterClient || !PhotonNetwork.InRoom ||
            !IsAutomaticPresentationEnabled || !IsGameplayReady() || IsMatchFinished())
        {
            wasAutomaticPresentationEnabled = false;
            return;
        }

        float cooldownSeconds = GetQuestionCooldownSeconds();

        if (!wasAutomaticPresentationEnabled)
        {
            wasAutomaticPresentationEnabled = true;
            nextAutomaticPresentationTime = IsQuestionPresentationInProgress
                ? CurrentQuestionEndTime + cooldownSeconds
                : PhotonNetwork.Time + cooldownSeconds;
        }

        if (IsQuestionPresentationInProgress || PhotonNetwork.Time < nextAutomaticPresentationTime)
        {
            return;
        }

        int questionIndex = GetNextAutomaticQuestionIndex();
        float presentationDurationSeconds = Mathf.Min(
            QuestionDurationSeconds,
            cooldownSeconds);

        if (questionIndex >= 0 && PresentQuestion(
                questionIndex,
                0,
                presentationDurationSeconds))
        {
            nextAutomaticPresentationTime = CurrentQuestionEndTime +
                (cooldownSeconds - presentationDurationSeconds);
            return;
        }

        nextAutomaticPresentationTime = PhotonNetwork.Time + cooldownSeconds;
    }

    private int GetNextAutomaticQuestionIndex()
    {
        QuestionBankService questionBank = QuestionBankService.EnsureInstance();

        if (!questionBank.HasQuestions)
        {
            return -1;
        }

        List<int> eligibleQuestionIndices = new List<int>();

        for (int questionIndex = 0; questionIndex < questionBank.Questions.Count; questionIndex++)
        {
            QuizQuestion question = questionBank.GetQuestion(questionIndex);

            if (question != null && question.HasCorrectOption)
            {
                eligibleQuestionIndices.Add(questionIndex);
            }
        }

        if (eligibleQuestionIndices.Count == 0)
        {
            return -1;
        }

        if (IsRandomPresentationEnabled)
        {
            return eligibleQuestionIndices[UnityEngine.Random.Range(0, eligibleQuestionIndices.Count)];
        }

        int startingIndex = CurrentQuestionIndex >= 0
            ? (CurrentQuestionIndex + 1) % questionBank.Questions.Count
            : 0;

        for (int offset = 0; offset < questionBank.Questions.Count; offset++)
        {
            int questionIndex = (startingIndex + offset) % questionBank.Questions.Count;
            QuizQuestion question = questionBank.GetQuestion(questionIndex);

            if (question != null && question.HasCorrectOption)
            {
                return questionIndex;
            }
        }

        return -1;
    }

    private static bool TryGetRoomBoolean(string propertyKey)
    {
        return PhotonNetwork.CurrentRoom != null &&
            PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(propertyKey, out object value) &&
            value is bool booleanValue && booleanValue;
    }

    private static float GetQuestionCooldownSeconds()
    {
        if (PhotonNetwork.CurrentRoom == null ||
            !PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(
                QuestionCooldownRoomPropertyKey,
                out object value))
        {
            return DefaultQuestionCooldownSeconds;
        }

        float cooldownSeconds = value switch
        {
            float floatValue => floatValue,
            double doubleValue => (float)doubleValue,
            int integerValue => integerValue,
            _ => DefaultQuestionCooldownSeconds
        };

        return Mathf.Clamp(
            cooldownSeconds,
            MinimumQuestionCooldownSeconds,
            MaximumQuestionCooldownSeconds);
    }

    private bool IsGameplayReady()
    {
        proceduralWorld ??= FindFirstObjectByType<ProceduralVoxelWorld>();
        return proceduralWorld != null && proceduralWorld.IsGenerated && PlayerStats.LocalPlayer != null;
    }

    private bool IsMatchFinished()
    {
        return proceduralWorld != null && proceduralWorld.IsMatchFinished;
    }

    private void HandleAnswerSubmission(EventData photonEvent)
    {
        if (!PhotonNetwork.IsMasterClient || photonEvent.CustomData is not object[] data || data.Length != 2)
        {
            return;
        }

        int questionIndex = (int)data[0];
        int selectedOptionIndex = (int)data[1];
        int answeringActorNumber = photonEvent.Sender;

        if (questionIndex != CurrentQuestionIndex || selectedOptionIndex < 0 || selectedOptionIndex >= 4 ||
            IsCurrentQuestionExpired || !CanActorAnswer(answeringActorNumber) ||
            !playersWhoAnswered.Add(answeringActorNumber))
        {
            return;
        }

        QuizQuestion question = QuestionBankService.EnsureInstance().GetQuestion(questionIndex);

        if (question == null || !question.HasCorrectOption)
        {
            return;
        }

        bool isCorrect = selectedOptionIndex == question.CorrectOptionIndex;
        int energyReward = isCorrect ? CorrectAnswerEnergyReward : IncorrectAnswerEnergyReward;
        PlayerStats playerStats = PlayerStats.FindForActorNumber(answeringActorNumber);

        if (playerStats == null || playerStats.HasUnlimitedResources)
        {
            return;
        }

        playerStats.RecordQuestionAnsweredOnMaster();
        playerStats.AddEnergyOnMaster(energyReward);

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.QuestionAnswerResult,
            new object[] { questionIndex, isCorrect, energyReward },
            new RaiseEventOptions { TargetActors = new[] { answeringActorNumber } },
            SendOptions.SendReliable);
    }

    private bool CanActorAnswer(int actorNumber)
    {
        if (PhotonNetwork.LocalPlayer != null && actorNumber == PhotonNetwork.LocalPlayer.ActorNumber &&
            !IsAutomaticPresentationEnabled)
        {
            return false;
        }

        return CurrentTargetActorNumber == 0 || CurrentTargetActorNumber == actorNumber;
    }

    private void HandleAnswerResult(object eventData)
    {
        if (eventData is not object[] data || data.Length != 3 ||
            (int)data[0] != CurrentQuestionIndex)
        {
            return;
        }

        LocalAnswerResolved?.Invoke((bool)data[1], (int)data[2]);
    }
}