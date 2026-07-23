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

    public static QuestionRoundManager Instance { get; private set; }

    public event Action QuestionChanged;
    public event Action<bool, int> LocalAnswerResolved;

    public int CurrentQuestionIndex { get; private set; } = -1;
    public int CurrentTargetActorNumber { get; private set; }
    public double CurrentQuestionEndTime { get; private set; }
    public bool HasSubmittedLocalAnswer { get; private set; }
    public bool HasActiveQuestion => CurrentQuestionIndex >= 0;
    public bool ShouldShowQuestionForLocalPlayer =>
        HasActiveQuestion &&
        !PhotonNetwork.IsMasterClient &&
        (CurrentTargetActorNumber == 0 ||
            (PhotonNetwork.LocalPlayer != null &&
             CurrentTargetActorNumber == PhotonNetwork.LocalPlayer.ActorNumber));

    private readonly HashSet<int> playersWhoAnswered = new HashSet<int>();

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

    public bool PresentQuestion(int questionIndex, int targetActorNumber = 0)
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

        double endTime = PhotonNetwork.Time + QuestionDurationSeconds;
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
        QuestionChanged?.Invoke();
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
        if (PhotonNetwork.LocalPlayer != null && actorNumber == PhotonNetwork.LocalPlayer.ActorNumber)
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