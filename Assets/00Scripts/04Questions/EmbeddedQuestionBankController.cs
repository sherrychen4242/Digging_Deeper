using System;
using System.Collections.Generic;
using System.IO;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Hashtable = ExitGames.Client.Photon.Hashtable;

[DisallowMultipleComponent]
public sealed class EmbeddedQuestionBankController : MonoBehaviourPunCallbacks
{
    [Serializable]
    private sealed class CategoryToggleBinding
    {
        [SerializeField] private EmbeddedQuestionCategory category;
        [SerializeField] private Toggle toggle;

        public EmbeddedQuestionCategory Category => category;
        public Toggle Toggle => toggle;
    }

    [Header("Panel")]
    [SerializeField] private GameObject embeddedQuestionBankPanel;
    [SerializeField] private Button openButton;
    [SerializeField] private Button closeButton;
    [SerializeField] private Button clearSelectionButton;
    [SerializeField] private Button useSelectedCategoriesButton;
    [SerializeField] private TMP_Text selectionStatusText;

    [Header("Embedded Workbook")]
    [SerializeField] private string workbookRelativePath =
        "QuestionBanks/EmbeddedQuestionBank.xlsx";
    [SerializeField] private CategoryToggleBinding[] categoryToggles;

    private bool controlsBound;
    private bool isRefreshing;
    private bool isLoadingEmbeddedWorkbook;

    private void Awake()
    {
        BindControls();
        SetPanelVisible(false);
        RefreshUi();
    }

    public override void OnEnable()
    {
        base.OnEnable();
        BindControls();
        RefreshUi();
    }

    public override void OnDisable()
    {
        UnbindControls();
        base.OnDisable();
    }

    public override void OnJoinedRoom()
    {
        RefreshUi();
    }

    public override void OnLeftRoom()
    {
        SetPanelVisible(false);
        RefreshUi();
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        if (!PhotonNetwork.IsMasterClient)
        {
            SetPanelVisible(false);
        }

        RefreshUi();
    }

    public override void OnRoomPropertiesUpdate(Hashtable propertiesThatChanged)
    {
        if (propertiesThatChanged.ContainsKey(QuestionBankService.UseEmbeddedQuestionBankRoomPropertyKey) ||
            propertiesThatChanged.ContainsKey(QuestionBankService.EmbeddedQuestionCategoriesRoomPropertyKey))
        {
            if (embeddedQuestionBankPanel != null && embeddedQuestionBankPanel.activeSelf)
            {
                ApplyRoomSelection();
            }

            RefreshUi();
        }
    }

    public void OpenPanel()
    {
        if (!CanManageEmbeddedQuestionBank())
        {
            SetStatus("Only the room host can select embedded questions.");
            return;
        }

        ApplyRoomSelection();
        SetPanelVisible(true);
        RefreshUi();
    }

    public void ClosePanel()
    {
        SetPanelVisible(false);
    }

    public void ClearSelection()
    {
        if (isLoadingEmbeddedWorkbook)
        {
            return;
        }

        isRefreshing = true;

        foreach (CategoryToggleBinding binding in categoryToggles ?? Array.Empty<CategoryToggleBinding>())
        {
            if (binding?.Toggle != null)
            {
                binding.Toggle.SetIsOnWithoutNotify(false);
            }
        }

        isRefreshing = false;
        RefreshUi();
    }

    public void UseSelectedCategories()
    {
        if (isLoadingEmbeddedWorkbook)
        {
            return;
        }

        if (!CanManageEmbeddedQuestionBank())
        {
            SetStatus("Only the room host can select embedded questions.");
            return;
        }

        List<EmbeddedQuestionCategory> selectedCategories = GetSelectedCategories();

        if (selectedCategories.Count == 0)
        {
            SetStatus("Select at least one category.");
            RefreshUi();
            return;
        }

        string workbookPath = GetWorkbookPath();
        QuestionBankService questionBank = QuestionBankService.EnsureInstance();
        isLoadingEmbeddedWorkbook = true;
        RefreshUi();
        SetStatus("Loading embedded questions...");
        StartCoroutine(LoadSelectedCategories(questionBank, workbookPath, selectedCategories));
    }

    private System.Collections.IEnumerator LoadSelectedCategories(
        QuestionBankService questionBank,
        string workbookPath,
        List<EmbeddedQuestionCategory> selectedCategories)
    {
        bool loaded = false;
        string status = "Could not load embedded questions.";

        yield return questionBank.LoadEmbeddedWorkbookAsync(
            workbookPath,
            selectedCategories,
            (wasLoaded, loadStatus) =>
            {
                loaded = wasLoaded;
                status = loadStatus;
            });

        isLoadingEmbeddedWorkbook = false;
        RefreshUi();
        SetStatus(status);

        if (!loaded)
        {
            yield break;
        }

        NetworkLauncher launcher = FindFirstObjectByType<NetworkLauncher>();
        launcher?.RefreshRoomQuestionBankUi();
        SetPanelVisible(false);
        RefreshUi();
    }

    private void BindControls()
    {
        if (controlsBound)
        {
            return;
        }

        if (openButton != null)
        {
            openButton.onClick.AddListener(OpenPanel);
        }

        if (closeButton != null)
        {
            closeButton.onClick.AddListener(ClosePanel);
        }

        if (clearSelectionButton != null)
        {
            clearSelectionButton.onClick.AddListener(ClearSelection);
        }

        if (useSelectedCategoriesButton != null)
        {
            useSelectedCategoriesButton.onClick.AddListener(UseSelectedCategories);
        }

        foreach (CategoryToggleBinding binding in categoryToggles ?? Array.Empty<CategoryToggleBinding>())
        {
            if (binding?.Toggle != null)
            {
                binding.Toggle.onValueChanged.AddListener(HandleCategoryToggleChanged);
            }
        }

        controlsBound = true;
    }

    private void UnbindControls()
    {
        if (!controlsBound)
        {
            return;
        }

        if (openButton != null)
        {
            openButton.onClick.RemoveListener(OpenPanel);
        }

        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(ClosePanel);
        }

        if (clearSelectionButton != null)
        {
            clearSelectionButton.onClick.RemoveListener(ClearSelection);
        }

        if (useSelectedCategoriesButton != null)
        {
            useSelectedCategoriesButton.onClick.RemoveListener(UseSelectedCategories);
        }

        foreach (CategoryToggleBinding binding in categoryToggles ?? Array.Empty<CategoryToggleBinding>())
        {
            if (binding?.Toggle != null)
            {
                binding.Toggle.onValueChanged.RemoveListener(HandleCategoryToggleChanged);
            }
        }

        controlsBound = false;
    }

    private void HandleCategoryToggleChanged(bool _)
    {
        if (!isRefreshing)
        {
            RefreshUi();
        }
    }

    private void RefreshUi()
    {
        bool canManage = CanManageEmbeddedQuestionBank();

        if (openButton != null)
        {
            openButton.gameObject.SetActive(canManage);
            openButton.interactable = canManage;
        }

        if (!canManage)
        {
            SetPanelVisible(false);
        }

        foreach (CategoryToggleBinding binding in categoryToggles ?? Array.Empty<CategoryToggleBinding>())
        {
            if (binding?.Toggle != null)
            {
                binding.Toggle.interactable = canManage && !isLoadingEmbeddedWorkbook;
            }
        }

        List<EmbeddedQuestionCategory> selectedCategories = GetSelectedCategories();

        if (useSelectedCategoriesButton != null)
        {
            useSelectedCategoriesButton.interactable =
                canManage && selectedCategories.Count > 0 && !isLoadingEmbeddedWorkbook;
        }

        if (clearSelectionButton != null)
        {
            clearSelectionButton.interactable =
                canManage && selectedCategories.Count > 0 && !isLoadingEmbeddedWorkbook;
        }

        if (!isLoadingEmbeddedWorkbook && embeddedQuestionBankPanel != null &&
            embeddedQuestionBankPanel.activeSelf)
        {
            SetStatus(selectedCategories.Count == 0
                ? "Select one or more categories."
                : $"{selectedCategories.Count} categor{(selectedCategories.Count == 1 ? "y" : "ies")} selected.");
        }
    }

    private void ApplyRoomSelection()
    {
        if (!QuestionBankService.IsUsingEmbeddedQuestionBank)
        {
            ClearSelection();
            return;
        }

        HashSet<string> selectedCategoryNames = new HashSet<string>(
            QuestionBankService.EmbeddedQuestionCategories.Split(','),
            StringComparer.OrdinalIgnoreCase);

        isRefreshing = true;

        foreach (CategoryToggleBinding binding in categoryToggles ?? Array.Empty<CategoryToggleBinding>())
        {
            if (binding?.Toggle != null)
            {
                binding.Toggle.SetIsOnWithoutNotify(
                    selectedCategoryNames.Contains(binding.Category.ToString()));
            }
        }

        isRefreshing = false;
    }

    private List<EmbeddedQuestionCategory> GetSelectedCategories()
    {
        List<EmbeddedQuestionCategory> selectedCategories = new List<EmbeddedQuestionCategory>();
        HashSet<EmbeddedQuestionCategory> seenCategories = new HashSet<EmbeddedQuestionCategory>();

        foreach (CategoryToggleBinding binding in categoryToggles ?? Array.Empty<CategoryToggleBinding>())
        {
            if (binding?.Toggle != null && binding.Toggle.isOn &&
                seenCategories.Add(binding.Category))
            {
                selectedCategories.Add(binding.Category);
            }
        }

        return selectedCategories;
    }

    private string GetWorkbookPath()
    {
        return Path.IsPathRooted(workbookRelativePath)
            ? workbookRelativePath
            : Path.Combine(Application.streamingAssetsPath, workbookRelativePath);
    }

    private static bool CanManageEmbeddedQuestionBank()
    {
        return PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient;
    }

    private void SetPanelVisible(bool isVisible)
    {
        if (embeddedQuestionBankPanel != null)
        {
            embeddedQuestionBankPanel.SetActive(isVisible);
        }
    }

    private void SetStatus(string status)
    {
        if (selectionStatusText != null)
        {
            selectionStatusText.text = status;
        }
    }
}