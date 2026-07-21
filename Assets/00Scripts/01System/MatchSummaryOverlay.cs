using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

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

    private TextMeshProUGUI titleText;
    private TextMeshProUGUI summaryText;
    private RectTransform summaryContent;
    private ScrollRect scrollRect;
    private bool isShowing;

    public static void Show(MatchSummaryData summary)
    {
        MatchSummaryOverlay overlay = FindFirstObjectByType<MatchSummaryOverlay>();

        if (overlay == null)
        {
            GameObject overlayObject = new GameObject(
                "MatchSummaryOverlay",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            overlay = overlayObject.AddComponent<MatchSummaryOverlay>();
        }

        overlay.ShowInternal(summary);
    }

    private void Awake()
    {
        Canvas canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;

        CanvasScaler scaler = GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        BuildInterface();
        gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (isShowing)
        {
            Time.timeScale = 1f;
        }
    }

    private void ShowInternal(MatchSummaryData summary)
    {
        gameObject.SetActive(true);
        isShowing = true;
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        titleText.text = $"{summary.WinnerName} found the magic orb";
        summaryText.text = BuildSummaryText(summary);
        Canvas.ForceUpdateCanvases();
        summaryText.ForceMeshUpdate();
        summaryContent.sizeDelta = new Vector2(
            -24f,
            Mathf.Max(120f, summaryText.preferredHeight + 24f));
        scrollRect.verticalNormalizedPosition = 1f;
    }

    private void BuildInterface()
    {
        RectTransform canvasTransform = GetComponent<RectTransform>();
        Stretch(canvasTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        RectTransform backdrop = CreateRectTransform("Backdrop", transform);
        Stretch(backdrop, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        Image backdropImage = backdrop.gameObject.AddComponent<Image>();
        backdropImage.color = new Color(0.015f, 0.025f, 0.055f, 0.96f);

        RectTransform panel = CreateRectTransform("SummaryPanel", transform);
        panel.anchorMin = new Vector2(0.5f, 0.5f);
        panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.pivot = new Vector2(0.5f, 0.5f);
        panel.anchoredPosition = Vector2.zero;
        panel.sizeDelta = new Vector2(1180f, 820f);
        Image panelImage = panel.gameObject.AddComponent<Image>();
        panelImage.color = new Color(0.055f, 0.09f, 0.16f, 0.99f);

        RectTransform title = CreateRectTransform("Title", panel);
        title.anchorMin = new Vector2(0f, 1f);
        title.anchorMax = new Vector2(1f, 1f);
        title.pivot = new Vector2(0.5f, 1f);
        title.anchoredPosition = new Vector2(0f, -38f);
        title.sizeDelta = new Vector2(-80f, 90f);
        titleText = CreateText(title, 48f, TextAlignmentOptions.Center, new Color(1f, 0.82f, 0.2f));
        titleText.fontStyle = FontStyles.Bold;

        RectTransform viewport = CreateRectTransform("SummaryViewport", panel);
        Stretch(
            viewport,
            Vector2.zero,
            Vector2.one,
            new Vector2(56f, 52f),
            new Vector2(-56f, -142f));
        Image viewportImage = viewport.gameObject.AddComponent<Image>();
        viewportImage.color = new Color(0f, 0f, 0f, 0.01f);
        viewport.gameObject.AddComponent<RectMask2D>();
        scrollRect = viewport.gameObject.AddComponent<ScrollRect>();
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;
        scrollRect.scrollSensitivity = 32f;

        summaryContent = CreateRectTransform("SummaryContent", viewport);
        summaryContent.anchorMin = new Vector2(0f, 1f);
        summaryContent.anchorMax = new Vector2(1f, 1f);
        summaryContent.pivot = new Vector2(0.5f, 1f);
        summaryContent.anchoredPosition = Vector2.zero;
        summaryContent.sizeDelta = new Vector2(-24f, 120f);

        RectTransform textTransform = CreateRectTransform("SummaryText", summaryContent);
        Stretch(textTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        summaryText = CreateText(textTransform, 30f, TextAlignmentOptions.TopLeft, Color.white);
        summaryText.textWrappingMode = TextWrappingModes.Normal;
        summaryText.overflowMode = TextOverflowModes.Overflow;
        summaryText.enableAutoSizing = false;

        scrollRect.viewport = viewport;
        scrollRect.content = summaryContent;
    }

    private static RectTransform CreateRectTransform(string name, Transform parent)
    {
        GameObject gameObject = new GameObject(name, typeof(RectTransform));
        RectTransform rectTransform = gameObject.GetComponent<RectTransform>();
        rectTransform.SetParent(parent, false);
        return rectTransform;
    }

    private static TextMeshProUGUI CreateText(
        RectTransform rectTransform,
        float fontSize,
        TextAlignmentOptions alignment,
        Color color)
    {
        TextMeshProUGUI text = rectTransform.gameObject.AddComponent<TextMeshProUGUI>();
        text.font = TMP_Settings.defaultFontAsset;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = color;
        text.raycastTarget = false;
        return text;
    }

    private static void Stretch(
        RectTransform rectTransform,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 offsetMin,
        Vector2 offsetMax)
    {
        rectTransform.anchorMin = anchorMin;
        rectTransform.anchorMax = anchorMax;
        rectTransform.offsetMin = offsetMin;
        rectTransform.offsetMax = offsetMax;
    }

    private static string BuildSummaryText(MatchSummaryData summary)
    {
        StringBuilder builder = new StringBuilder();
        AppendRanking(builder, "Diamonds Found", summary.Players, RankingMetric.DiamondsFound);
        builder.AppendLine();
        AppendRanking(builder, "Cubes Destroyed", summary.Players, RankingMetric.CubesDestroyed);
        builder.AppendLine();
        AppendRanking(builder, "Monsters Defeated", summary.Players, RankingMetric.MonstersDestroyed);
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