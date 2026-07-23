using System;
using System.Collections.Generic;
using System.Text;
using Photon.Pun;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using UnityEngine.UI;

public readonly struct MatchResultEntry
{
    public MatchResultEntry(
        int actorNumber,
        string playerName,
        int crystalsFound,
        int cubesDestroyed,
        int monstersDestroyed)
    {
        ActorNumber = actorNumber;
        PlayerName = string.IsNullOrWhiteSpace(playerName)
            ? $"Miner {actorNumber}"
            : playerName;
        CrystalsFound = Mathf.Max(0, crystalsFound);
        CubesDestroyed = Mathf.Max(0, cubesDestroyed);
        MonstersDestroyed = Mathf.Max(0, monstersDestroyed);
    }

    public int ActorNumber { get; }
    public string PlayerName { get; }
    public int CrystalsFound { get; }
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
        CrystalsFound,
        CubesDestroyed,
        MonstersDestroyed
    }

    public static MatchSummaryOverlay Instance { get; private set; }
    public static bool IsSummaryVisible => Instance != null && Instance.isShowing;

    [Header("Panel")]
    [SerializeField] private GameObject summaryPanel;
    [SerializeField] private Button returnToLobbyButton;

    [Header("Summary Text")]
    [SerializeField] private TMP_Text winnerText;
    [SerializeField, FormerlySerializedAs("diamondsFoundRankingText")]
    private TMP_Text crystalsFoundRankingText;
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
        EnsureReturnToLobbyButton();
        BindReturnToLobbyButton();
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

        UnbindReturnToLobbyButton();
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
            crystalsFoundRankingText,
            BuildRankingText("Crystals Found", summary.Players, RankingMetric.CrystalsFound));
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

    public void ReturnToLobby()
    {
        if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
        {
            SetText(
                winnerText,
                "Please wait for the teacher to return to the lobby.");
            return;
        }

        Time.timeScale = 1f;

        if (PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient)
        {
            SetText(winnerText, "Returning everyone to the lobby...");

            if (returnToLobbyButton != null)
            {
                returnToLobbyButton.interactable = false;
            }

            if (NetworkGameManager.RequestSummaryReturnToLobby())
            {
                return;
            }
        }

        SceneManager.LoadScene("MainMenu");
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
            RankingMetric.CrystalsFound => entry.CrystalsFound,
            RankingMetric.CubesDestroyed => entry.CubesDestroyed,
            RankingMetric.MonstersDestroyed => entry.MonstersDestroyed,
            _ => 0
        };
    }

    private void EnsureReturnToLobbyButton()
    {
        if (returnToLobbyButton != null || summaryPanel == null ||
            summaryPanel.transform is not RectTransform panelTransform)
        {
            return;
        }

        GameObject buttonObject = new GameObject(
            "Return To Lobby Button",
            typeof(RectTransform),
            typeof(Image),
            typeof(Button));
        RectTransform buttonTransform = buttonObject.GetComponent<RectTransform>();
        buttonTransform.SetParent(panelTransform, false);
        buttonTransform.anchorMin = new Vector2(0.5f, 0f);
        buttonTransform.anchorMax = new Vector2(0.5f, 0f);
        buttonTransform.pivot = new Vector2(0.5f, 0f);
        buttonTransform.anchoredPosition = new Vector2(0f, 24f);
        buttonTransform.sizeDelta = new Vector2(260f, 46f);

        Image image = buttonObject.GetComponent<Image>();
        image.color = new Color(0.14f, 0.42f, 0.22f, 1f);
        returnToLobbyButton = buttonObject.GetComponent<Button>();
        returnToLobbyButton.targetGraphic = image;

        GameObject textObject = new GameObject(
            "Label",
            typeof(RectTransform),
            typeof(TextMeshProUGUI));
        RectTransform textTransform = textObject.GetComponent<RectTransform>();
        textTransform.SetParent(buttonTransform, false);
        textTransform.anchorMin = Vector2.zero;
        textTransform.anchorMax = Vector2.one;
        textTransform.offsetMin = Vector2.zero;
        textTransform.offsetMax = Vector2.zero;

        TextMeshProUGUI label = textObject.GetComponent<TextMeshProUGUI>();
        label.font = TMP_Settings.defaultFontAsset;
        label.fontSize = 20f;
        label.alignment = TextAlignmentOptions.Center;
        label.color = Color.white;
        label.text = "Return to Lobby";
        label.raycastTarget = false;
    }

    private void BindReturnToLobbyButton()
    {
        if (returnToLobbyButton != null)
        {
            returnToLobbyButton.onClick.AddListener(ReturnToLobby);
        }
    }

    private void UnbindReturnToLobbyButton()
    {
        if (returnToLobbyButton != null)
        {
            returnToLobbyButton.onClick.RemoveListener(ReturnToLobby);
        }
    }
}