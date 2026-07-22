using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

public readonly struct MatchResultEntry
{
    public MatchResultEntry(
        int actorNumber,
        string playerName,
        int diamondsFound,
        int cubesDestroyed,
        int monstersDestroyed)
    {
        ActorNumber = actorNumber;
        PlayerName = string.IsNullOrWhiteSpace(playerName)
            ? $"Miner {actorNumber}"
            : playerName;
        DiamondsFound = Mathf.Max(0, diamondsFound);
        CubesDestroyed = Mathf.Max(0, cubesDestroyed);
        MonstersDestroyed = Mathf.Max(0, monstersDestroyed);
    }

    public int ActorNumber { get; }
    public string PlayerName { get; }
    public int DiamondsFound { get; }
    public int CubesDestroyed { get; }
    public int MonstersDestroyed { get; }
}

public sealed class MatchSummaryData
{
    public MatchSummaryData(string winnerName, MatchResultEntry[] players)
    {
        WinnerName = string.IsNullOrWhiteSpace(winnerName) ? "A miner" : winnerName;
        Players = players ?? Array.Empty<MatchResultEntry>();
    }

    public string WinnerName { get; }
    public MatchResultEntry[] Players { get; }
}

[DisallowMultipleComponent]
public sealed class MatchSummaryOverlay : MonoBehaviour
{
    private enum RankingMetric
    {
        DiamondsFound,
        CubesDestroyed,
        MonstersDestroyed
    }

    public static MatchSummaryOverlay Instance { get; private set; }

    [Header("Panel")]
    [SerializeField] private GameObject summaryPanel;

    [Header("Summary Text")]
    [SerializeField] private TMP_Text winnerText;
    [SerializeField] private TMP_Text diamondsFoundRankingText;
    [SerializeField] private TMP_Text cubesDestroyedRankingText;
    [SerializeField] private TMP_Text monstersDestroyedRankingText;

    private bool isShowing;

    public static void Show(MatchSummaryData summary)
    {
        MatchSummaryOverlay overlay = Instance ?? FindFirstObjectByType<MatchSummaryOverlay>();

        if (overlay == null)
        {
            Debug.LogError(
                "MatchSummaryOverlay is missing. Add it to an active MainGame UI controller " +
                "and assign its panel and ranking text references.");
            return;
        }

        overlay.ShowInternal(summary);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        HideSummary();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        if (isShowing)
        {
            Time.timeScale = 1f;
        }
    }

    private void ShowInternal(MatchSummaryData summary)
    {
        if (summaryPanel == null)
        {
            Debug.LogError(
                "MatchSummaryOverlay requires a Summary Panel reference.",
                this);
            return;
        }

        SetText(winnerText, $"{summary.WinnerName} found the magic orb");
        SetText(
            diamondsFoundRankingText,
            BuildRankingText("Diamonds Found", summary.Players, RankingMetric.DiamondsFound));
        SetText(
            cubesDestroyedRankingText,
            BuildRankingText("Cubes Destroyed", summary.Players, RankingMetric.CubesDestroyed));
        SetText(
            monstersDestroyedRankingText,
            BuildRankingText("Monsters Defeated", summary.Players, RankingMetric.MonstersDestroyed));

        summaryPanel.SetActive(true);
        summaryPanel.transform.SetAsLastSibling();
        isShowing = true;
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void HideSummary()
    {
        if (summaryPanel != null)
        {
            summaryPanel.SetActive(false);
        }

        isShowing = false;
    }

    private static void SetText(TMP_Text text, string value)
    {
        if (text != null)
        {
            text.text = value;
        }
    }

    private static string BuildRankingText(
        string heading,
        MatchResultEntry[] entries,
        RankingMetric metric)
    {
        StringBuilder builder = new StringBuilder();
        AppendRanking(builder, heading, entries, metric);
        return builder.ToString();
    }

    private static void AppendRanking(
        StringBuilder builder,
        string heading,
        MatchResultEntry[] entries,
        RankingMetric metric)
    {
        builder.AppendLine($"<b>{heading}</b>");

        List<MatchResultEntry> ranking = new List<MatchResultEntry>(entries);
        ranking.Sort((left, right) =>
        {
            int metricComparison = GetMetric(right, metric).CompareTo(GetMetric(left, metric));

            if (metricComparison != 0)
            {
                return metricComparison;
            }

            int nameComparison = string.Compare(
                left.PlayerName,
                right.PlayerName,
                StringComparison.OrdinalIgnoreCase);

            return nameComparison != 0
                ? nameComparison
                : left.ActorNumber.CompareTo(right.ActorNumber);
        });

        if (ranking.Count == 0)
        {
            builder.AppendLine("No player results were recorded.");
            return;
        }

        for (int index = 0; index < ranking.Count; index++)
        {
            MatchResultEntry entry = ranking[index];
            builder.Append(index + 1);
            builder.Append(". ");
            builder.Append(entry.PlayerName);
            builder.Append(" - ");
            builder.AppendLine(GetMetric(entry, metric).ToString());
        }
    }

    private static int GetMetric(MatchResultEntry entry, RankingMetric metric)
    {
        return metric switch
        {
            RankingMetric.DiamondsFound => entry.DiamondsFound,
            RankingMetric.CubesDestroyed => entry.CubesDestroyed,
            RankingMetric.MonstersDestroyed => entry.MonstersDestroyed,
            _ => 0
        };
    }
}