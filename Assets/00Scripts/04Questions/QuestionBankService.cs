using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using UnityEngine.Networking;
#endif
using InvalidDataException = System.IO.InvalidDataException;

[Serializable]
public sealed class QuizQuestion
{
    public string Prompt;
    public string[] Options;
    public int CorrectOptionIndex = -1;

    public bool HasCorrectOption =>
        CorrectOptionIndex >= 0 && CorrectOptionIndex < Options.Length;
}

public enum EmbeddedQuestionCategory
{
    Health,
    Animal,
    Plants,
    Human,
    Psychology,
    Physics,
    Chemistry,
    Art,
    Game,
    History,
    Literature,
    Music,
    Weather,
    Geography,
    Movies
}

[DisallowMultipleComponent]
public sealed class QuestionBankService : MonoBehaviourPunCallbacks, IOnEventCallback
{
    private const int MaximumChunkLength = 12000;

    public const string UseEmbeddedQuestionBankRoomPropertyKey = "UseEmbeddedQuestionBank";
    public const string EmbeddedQuestionCategoriesRoomPropertyKey = "EmbeddedQuestionCategories";

    public static QuestionBankService Instance { get; private set; }

    public event Action<QuestionBankService> BankChanged;

    public IReadOnlyList<QuizQuestion> Questions => questions;
    public bool HasQuestions => questions.Count > 0;
    public bool HasCompleteAnswerKey => questions.All(question => question.HasCorrectOption);
    public static bool IsUsingEmbeddedQuestionBank =>
        PhotonNetwork.CurrentRoom != null &&
        PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(
            UseEmbeddedQuestionBankRoomPropertyKey,
            out object value) &&
        value is bool isUsingEmbeddedQuestionBank && isUsingEmbeddedQuestionBank;
    public static string EmbeddedQuestionCategories =>
        PhotonNetwork.CurrentRoom != null &&
        PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(
            EmbeddedQuestionCategoriesRoomPropertyKey,
            out object value) &&
        value is string categories
            ? categories
            : string.Empty;

    private readonly List<QuizQuestion> questions = new List<QuizQuestion>();
    private readonly Dictionary<int, QuestionBankAssembly> pendingBanks =
        new Dictionary<int, QuestionBankAssembly>();

    private int bankVersion;

    private sealed class QuestionBankAssembly
    {
        public int TotalChunks;
        public string[] Chunks;
        public int ReceivedChunkCount;
    }

    [Serializable]
    private sealed class SerializedQuestionBank
    {
        public int Version;
        public QuizQuestion[] Questions;
    }

    public static QuestionBankService EnsureInstance()
    {
        if (Instance != null)
        {
            return Instance;
        }

        QuestionBankService existingService = FindFirstObjectByType<QuestionBankService>();

        if (existingService != null)
        {
            Instance = existingService;
            return existingService;
        }

        GameObject serviceObject = new GameObject("QuestionBankService");
        return serviceObject.AddComponent<QuestionBankService>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public bool TryLoadWorkbook(string path, out string status)
    {
        if (PhotonNetwork.InRoom && !PhotonNetwork.IsMasterClient)
        {
            status = "Only the room host can load or replace the question workbook.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            status = "Choose a .xlsx or .csv question file first.";
            return false;
        }

        try
        {
            List<QuizQuestion> importedQuestions = QuestionSpreadsheetReader.Read(path);

            if (importedQuestions.Count == 0)
            {
                status = "No usable questions were found in the file.";
                return false;
            }

            ReplaceQuestions(importedQuestions);
            UpdateRoomQuestionBankSource(false, Array.Empty<EmbeddedQuestionCategory>());

            int questionsWithoutAnswerKeys = questions.Count(question => !question.HasCorrectOption);
            status = questionsWithoutAnswerKeys == 0
                ? $"Loaded {questions.Count} questions."
                : $"Loaded {questions.Count} questions. Set {questionsWithoutAnswerKeys} answer key(s) in the host menu.";
            return true;
        }
        catch (Exception exception)
        {
            status = $"Could not load questions: {exception.Message}";
            return false;
        }
    }

    public bool TryLoadEmbeddedWorkbook(
        string path,
        IEnumerable<EmbeddedQuestionCategory> selectedCategories,
        out string status)
    {
        if (!TryPrepareEmbeddedWorkbookLoad(
                path,
                selectedCategories,
                out HashSet<EmbeddedQuestionCategory> selectedCategorySet,
                out HashSet<string> selectedCategoryNames,
                out status))
        {
            return false;
        }

        try
        {
            List<QuizQuestion> importedQuestions =
                QuestionSpreadsheetReader.ReadEmbedded(path, selectedCategoryNames);

            return TryCompleteEmbeddedWorkbookLoad(
                importedQuestions,
                selectedCategorySet,
                out status);
        }
        catch (Exception exception)
        {
            status = $"Could not load embedded questions: {exception.Message}";
            return false;
        }
    }

    public System.Collections.IEnumerator LoadEmbeddedWorkbookAsync(
        string path,
        IEnumerable<EmbeddedQuestionCategory> selectedCategories,
        Action<bool, string> onComplete)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (!TryPrepareEmbeddedWorkbookLoad(
                path,
                selectedCategories,
                out HashSet<EmbeddedQuestionCategory> selectedCategorySet,
                out HashSet<string> selectedCategoryNames,
                out string status))
        {
            onComplete?.Invoke(false, status);
            yield break;
        }

        using UnityWebRequest request = UnityWebRequest.Get(path);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            string error = string.IsNullOrWhiteSpace(request.error)
                ? request.result.ToString()
                : request.error;
            onComplete?.Invoke(false, $"Could not load embedded questions: {error}");
            yield break;
        }

        try
        {
            List<QuizQuestion> importedQuestions = QuestionSpreadsheetReader.ReadEmbedded(
                request.downloadHandler.data,
                path,
                selectedCategoryNames);
            bool loaded = TryCompleteEmbeddedWorkbookLoad(
                importedQuestions,
                selectedCategorySet,
                out status);
            onComplete?.Invoke(loaded, status);
        }
        catch (Exception exception)
        {
            onComplete?.Invoke(false, $"Could not load embedded questions: {exception.Message}");
        }
#else
        bool loaded = TryLoadEmbeddedWorkbook(path, selectedCategories, out string status);
        onComplete?.Invoke(loaded, status);
        yield break;
#endif
    }

    public bool TryOpenWorkbookPicker(out string path)
    {
#if UNITY_EDITOR
        path = UnityEditor.EditorUtility.OpenFilePanel(
            "Choose question workbook",
            string.Empty,
            "xlsx,csv");
        return !string.IsNullOrWhiteSpace(path);
#else
        path = string.Empty;
        return false;
#endif
    }

    public QuizQuestion GetQuestion(int questionIndex)
    {
        return questionIndex >= 0 && questionIndex < questions.Count
            ? questions[questionIndex]
            : null;
    }

    public bool SetCorrectOption(int questionIndex, int optionIndex)
    {
        if (!PhotonNetwork.IsMasterClient || questionIndex < 0 || questionIndex >= questions.Count ||
            optionIndex < 0 || optionIndex >= 4)
        {
            return false;
        }

        questions[questionIndex].CorrectOptionIndex = optionIndex;
        NotifyBankChanged();
        return true;
    }

    public override void OnJoinedRoom()
    {
        if (PhotonNetwork.IsMasterClient)
        {
            SendBankToCurrentPlayers();
            return;
        }

        PhotonNetwork.RaiseEvent(
            GameplayEventCodes.QuestionBankRequest,
            null,
            new RaiseEventOptions { Receivers = ReceiverGroup.MasterClient },
            SendOptions.SendReliable);
    }

    public override void OnPlayerEnteredRoom(Player newPlayer)
    {
        if (PhotonNetwork.IsMasterClient)
        {
            SendBankToPlayer(newPlayer.ActorNumber);
        }
    }

    public override void OnLeftRoom()
    {
        pendingBanks.Clear();
    }

    public void OnEvent(EventData photonEvent)
    {
        if (photonEvent.Code == GameplayEventCodes.QuestionBankRequest)
        {
            if (PhotonNetwork.IsMasterClient)
            {
                SendBankToPlayer(photonEvent.Sender);
            }

            return;
        }

        if (photonEvent.Code == GameplayEventCodes.QuestionBankChunk)
        {
            ReceiveBankChunk(photonEvent.CustomData);
        }
    }

    private void SendBankToCurrentPlayers()
    {
        foreach (Player player in PhotonNetwork.PlayerListOthers)
        {
            SendBankToPlayer(player.ActorNumber);
        }
    }

    private void SendBankToPlayer(int actorNumber)
    {
        if (!HasQuestions || !PhotonNetwork.InRoom)
        {
            return;
        }

        SerializedQuestionBank serializedBank = new SerializedQuestionBank
        {
            Version = bankVersion,
            Questions = questions.ToArray()
        };

        string serializedJson = JsonUtility.ToJson(serializedBank);
        int chunkCount = Mathf.CeilToInt(serializedJson.Length / (float)MaximumChunkLength);

        for (int chunkIndex = 0; chunkIndex < chunkCount; chunkIndex++)
        {
            int startIndex = chunkIndex * MaximumChunkLength;
            int length = Mathf.Min(MaximumChunkLength, serializedJson.Length - startIndex);
            string chunk = serializedJson.Substring(startIndex, length);

            PhotonNetwork.RaiseEvent(
                GameplayEventCodes.QuestionBankChunk,
                new object[] { bankVersion, chunkIndex, chunkCount, chunk },
                new RaiseEventOptions { TargetActors = new[] { actorNumber } },
                SendOptions.SendReliable);
        }
    }

    private void ReceiveBankChunk(object eventData)
    {
        if (eventData is not object[] data || data.Length != 4)
        {
            return;
        }

        int version = (int)data[0];
        int chunkIndex = (int)data[1];
        int chunkCount = (int)data[2];
        string chunk = (string)data[3];

        if (chunkCount <= 0 || chunkIndex < 0 || chunkIndex >= chunkCount)
        {
            return;
        }

        if (!pendingBanks.TryGetValue(version, out QuestionBankAssembly assembly) ||
            assembly.TotalChunks != chunkCount)
        {
            assembly = new QuestionBankAssembly
            {
                TotalChunks = chunkCount,
                Chunks = new string[chunkCount]
            };
            pendingBanks[version] = assembly;
        }

        if (assembly.Chunks[chunkIndex] == null)
        {
            assembly.Chunks[chunkIndex] = chunk;
            assembly.ReceivedChunkCount++;
        }

        if (assembly.ReceivedChunkCount != assembly.TotalChunks)
        {
            return;
        }

        string serializedJson = string.Concat(assembly.Chunks);
        SerializedQuestionBank receivedBank = JsonUtility.FromJson<SerializedQuestionBank>(serializedJson);
        pendingBanks.Remove(version);

        if (receivedBank == null || receivedBank.Questions == null)
        {
            return;
        }

        questions.Clear();
        questions.AddRange(receivedBank.Questions);
        bankVersion = receivedBank.Version;
        NotifyBankChanged();
    }

    private void ReplaceQuestions(List<QuizQuestion> importedQuestions)
    {
        questions.Clear();
        questions.AddRange(importedQuestions);
        bankVersion++;
        NotifyBankChanged();

        if (PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient)
        {
            SendBankToCurrentPlayers();
        }
    }

    private static bool TryPrepareEmbeddedWorkbookLoad(
        string path,
        IEnumerable<EmbeddedQuestionCategory> selectedCategories,
        out HashSet<EmbeddedQuestionCategory> selectedCategorySet,
        out HashSet<string> selectedCategoryNames,
        out string status)
    {
        selectedCategorySet = new HashSet<EmbeddedQuestionCategory>();
        selectedCategoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient)
        {
            status = "Only the room host can load the embedded question bank.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            status = "The embedded question workbook path is empty.";
            return false;
        }

        if (selectedCategories != null)
        {
            foreach (EmbeddedQuestionCategory category in selectedCategories)
            {
                selectedCategorySet.Add(category);
            }
        }

        if (selectedCategorySet.Count == 0)
        {
            status = "Select at least one embedded question category.";
            return false;
        }

        foreach (EmbeddedQuestionCategory category in selectedCategorySet)
        {
            selectedCategoryNames.Add(category.ToString());
        }

        status = string.Empty;
        return true;
    }

    private bool TryCompleteEmbeddedWorkbookLoad(
        List<QuizQuestion> importedQuestions,
        HashSet<EmbeddedQuestionCategory> selectedCategorySet,
        out string status)
    {
        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient)
        {
            status = "Only the room host can load the embedded question bank.";
            return false;
        }

        if (importedQuestions == null || importedQuestions.Count == 0)
        {
            status = "No usable questions were found for the selected categories.";
            return false;
        }

        ReplaceQuestions(importedQuestions);
        UpdateRoomQuestionBankSource(true, selectedCategorySet);
        status = $"Loaded {questions.Count} embedded questions from " +
            $"{selectedCategorySet.Count} categor{(selectedCategorySet.Count == 1 ? "y" : "ies")}.";
        return true;
    }

    private static void UpdateRoomQuestionBankSource(
        bool isUsingEmbeddedQuestionBank,
        IEnumerable<EmbeddedQuestionCategory> selectedCategories)
    {
        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient ||
            PhotonNetwork.CurrentRoom == null)
        {
            return;
        }

        IEnumerable<string> categoryNames = selectedCategories == null
            ? Enumerable.Empty<string>()
            : selectedCategories
                .OrderBy(category => category)
                .Select(category => category.ToString());

        PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable
        {
            { UseEmbeddedQuestionBankRoomPropertyKey, isUsingEmbeddedQuestionBank },
            { EmbeddedQuestionCategoriesRoomPropertyKey, string.Join(",", categoryNames) }
        });
    }

    private void NotifyBankChanged()
    {
        BankChanged?.Invoke(this);
    }
}

public static class QuestionSpreadsheetReader
{
    public static List<QuizQuestion> Read(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("The selected question file does not exist.", path);
        }

        string extension = Path.GetExtension(path).ToLowerInvariant();

        return extension switch
        {
            ".xlsx" => ReadXlsx(path),
            ".csv" => ReadCsv(path),
            _ => throw new InvalidDataException("Only .xlsx and .csv question files are supported.")
        };
    }

    internal static List<QuizQuestion> ReadEmbedded(
        string path,
        ISet<string> selectedCategoryNames)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("The selected question file does not exist.", path);
        }

        if (selectedCategoryNames == null || selectedCategoryNames.Count == 0)
        {
            return new List<QuizQuestion>();
        }

        string extension = Path.GetExtension(path).ToLowerInvariant();

        return extension switch
        {
            ".xlsx" => ReadEmbeddedXlsx(path, selectedCategoryNames),
            ".csv" => ReadEmbeddedCsv(path, selectedCategoryNames),
            _ => throw new InvalidDataException("Only .xlsx and .csv question files are supported.")
        };
    }

    internal static List<QuizQuestion> ReadEmbedded(
        byte[] workbookData,
        string sourcePath,
        ISet<string> selectedCategoryNames)
    {
        if (workbookData == null || workbookData.Length == 0)
        {
            throw new InvalidDataException("The embedded question workbook is empty.");
        }

        if (selectedCategoryNames == null || selectedCategoryNames.Count == 0)
        {
            return new List<QuizQuestion>();
        }

        string extension = Path.GetExtension(sourcePath).ToLowerInvariant();

        if (extension == ".xlsx")
        {
            using MemoryStream workbookStream = new MemoryStream(workbookData, false);
            return ReadEmbeddedXlsx(workbookStream, selectedCategoryNames);
        }

        if (extension == ".csv")
        {
            string workbookText = System.Text.Encoding.UTF8.GetString(workbookData);
            return ReadEmbeddedCsv(
                workbookText.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None),
                selectedCategoryNames);
        }

        throw new InvalidDataException("Only .xlsx and .csv question files are supported.");
    }

    private static List<QuizQuestion> ReadXlsx(string path)
    {
        using FileStream fileStream = File.OpenRead(path);
        using ZipArchive archive = new ZipArchive(fileStream, ZipArchiveMode.Read);

        List<string> sharedStrings = ReadSharedStrings(archive);
        ZipArchiveEntry worksheetEntry = archive.GetEntry("xl/worksheets/sheet1.xml") ??
            archive.Entries.FirstOrDefault(entry =>
                entry.FullName.StartsWith("xl/worksheets/", StringComparison.OrdinalIgnoreCase) &&
                entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));

        if (worksheetEntry == null)
        {
            throw new InvalidDataException("The workbook does not contain a worksheet.");
        }

        using Stream worksheetStream = worksheetEntry.Open();
        XDocument worksheetDocument = XDocument.Load(worksheetStream);
        XNamespace spreadsheetNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        List<QuizQuestion> importedQuestions = new List<QuizQuestion>();
        bool isFirstRow = true;

        foreach (XElement row in worksheetDocument.Descendants(spreadsheetNamespace + "row"))
        {
            if (isFirstRow)
            {
                isFirstRow = false;
                continue;
            }

            string[] values = new string[6];

            foreach (XElement cell in row.Elements(spreadsheetNamespace + "c"))
            {
                string cellReference = cell.Attribute("r")?.Value;
                int columnIndex = GetColumnIndex(cellReference);

                if (columnIndex >= 0 && columnIndex < values.Length)
                {
                    values[columnIndex] = GetCellValue(cell, spreadsheetNamespace, sharedStrings);
                }
            }

            TryAddQuestion(values, importedQuestions);
        }

        return importedQuestions;
    }

    private static List<QuizQuestion> ReadEmbeddedXlsx(
        string path,
        ISet<string> selectedCategoryNames)
    {
        using FileStream fileStream = File.OpenRead(path);
        return ReadEmbeddedXlsx(fileStream, selectedCategoryNames);
    }

    private static List<QuizQuestion> ReadEmbeddedXlsx(
        Stream workbookStream,
        ISet<string> selectedCategoryNames)
    {
        using ZipArchive archive = new ZipArchive(workbookStream, ZipArchiveMode.Read);

        List<string> sharedStrings = ReadSharedStrings(archive);
        ZipArchiveEntry worksheetEntry = archive.GetEntry("xl/worksheets/sheet1.xml") ??
            archive.Entries.FirstOrDefault(entry =>
                entry.FullName.StartsWith("xl/worksheets/", StringComparison.OrdinalIgnoreCase) &&
                entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));

        if (worksheetEntry == null)
        {
            throw new InvalidDataException("The workbook does not contain a worksheet.");
        }

        using Stream worksheetStream = worksheetEntry.Open();
        XDocument worksheetDocument = XDocument.Load(worksheetStream);
        XNamespace spreadsheetNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        List<QuizQuestion> importedQuestions = new List<QuizQuestion>();
        bool isFirstRow = true;

        foreach (XElement row in worksheetDocument.Descendants(spreadsheetNamespace + "row"))
        {
            if (isFirstRow)
            {
                isFirstRow = false;
                continue;
            }

            string[] values = new string[7];

            foreach (XElement cell in row.Elements(spreadsheetNamespace + "c"))
            {
                string cellReference = cell.Attribute("r")?.Value;
                int columnIndex = GetColumnIndex(cellReference);

                if (columnIndex >= 0 && columnIndex < values.Length)
                {
                    values[columnIndex] = GetCellValue(cell, spreadsheetNamespace, sharedStrings);
                }
            }

            TryAddEmbeddedQuestion(values, selectedCategoryNames, importedQuestions);
        }

        return importedQuestions;
    }

    private static List<string> ReadSharedStrings(ZipArchive archive)
    {
        ZipArchiveEntry sharedStringsEntry = archive.GetEntry("xl/sharedStrings.xml");

        if (sharedStringsEntry == null)
        {
            return new List<string>();
        }

        using Stream sharedStringsStream = sharedStringsEntry.Open();
        XDocument sharedStringsDocument = XDocument.Load(sharedStringsStream);
        XNamespace spreadsheetNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

        return sharedStringsDocument
            .Descendants(spreadsheetNamespace + "si")
            .Select(item => string.Concat(item.Descendants(spreadsheetNamespace + "t").Select(text => text.Value)))
            .ToList();
    }

    private static string GetCellValue(
        XElement cell,
        XNamespace spreadsheetNamespace,
        List<string> sharedStrings)
    {
        string cellType = cell.Attribute("t")?.Value;

        if (cellType == "inlineStr")
        {
            return string.Concat(
                cell.Descendants(spreadsheetNamespace + "t").Select(text => text.Value));
        }

        string value = cell.Element(spreadsheetNamespace + "v")?.Value ?? string.Empty;

        if (cellType == "s" && int.TryParse(value, out int sharedStringIndex) &&
            sharedStringIndex >= 0 && sharedStringIndex < sharedStrings.Count)
        {
            return sharedStrings[sharedStringIndex];
        }

        return value;
    }

    private static List<QuizQuestion> ReadCsv(string path)
    {
        string[] rows = File.ReadAllLines(path);
        List<QuizQuestion> importedQuestions = new List<QuizQuestion>();

        for (int rowIndex = 1; rowIndex < rows.Length; rowIndex++)
        {
            List<string> values = ParseCsvRow(rows[rowIndex]);
            string[] questionValues = new string[6];

            for (int valueIndex = 0; valueIndex < questionValues.Length && valueIndex < values.Count; valueIndex++)
            {
                questionValues[valueIndex] = values[valueIndex];
            }

            TryAddQuestion(questionValues, importedQuestions);
        }

        return importedQuestions;
    }

    private static List<QuizQuestion> ReadEmbeddedCsv(
        string path,
        ISet<string> selectedCategoryNames)
    {
        return ReadEmbeddedCsv(File.ReadAllLines(path), selectedCategoryNames);
    }

    private static List<QuizQuestion> ReadEmbeddedCsv(
        IEnumerable<string> rows,
        ISet<string> selectedCategoryNames)
    {
        List<QuizQuestion> importedQuestions = new List<QuizQuestion>();
        bool isFirstRow = true;

        foreach (string row in rows)
        {
            if (isFirstRow)
            {
                isFirstRow = false;
                continue;
            }

            List<string> values = ParseCsvRow(row);
            string[] embeddedQuestionValues = new string[7];

            for (int valueIndex = 0;
                 valueIndex < embeddedQuestionValues.Length && valueIndex < values.Count;
                 valueIndex++)
            {
                embeddedQuestionValues[valueIndex] = values[valueIndex];
            }

            TryAddEmbeddedQuestion(
                embeddedQuestionValues,
                selectedCategoryNames,
                importedQuestions);
        }

        return importedQuestions;
    }

    private static List<string> ParseCsvRow(string row)
    {
        List<string> values = new List<string>();
        System.Text.StringBuilder currentValue = new System.Text.StringBuilder();
        bool isInsideQuotes = false;

        for (int index = 0; index < row.Length; index++)
        {
            char currentCharacter = row[index];

            if (currentCharacter == '"')
            {
                if (isInsideQuotes && index + 1 < row.Length && row[index + 1] == '"')
                {
                    currentValue.Append(currentCharacter);
                    index++;
                    continue;
                }

                isInsideQuotes = !isInsideQuotes;
                continue;
            }

            if (currentCharacter == ',' && !isInsideQuotes)
            {
                values.Add(currentValue.ToString());
                currentValue.Clear();
                continue;
            }

            currentValue.Append(currentCharacter);
        }

        values.Add(currentValue.ToString());
        return values;
    }

    private static void TryAddQuestion(string[] values, List<QuizQuestion> destination)
    {
        if (values.Length < 5 || string.IsNullOrWhiteSpace(values[0]))
        {
            return;
        }

        string[] options = new string[4];

        for (int optionIndex = 0; optionIndex < options.Length; optionIndex++)
        {
            options[optionIndex] = values[optionIndex + 1]?.Trim();

            if (string.IsNullOrWhiteSpace(options[optionIndex]))
            {
                return;
            }
        }

        destination.Add(new QuizQuestion
        {
            Prompt = values[0].Trim(),
            Options = options,
            CorrectOptionIndex = ParseCorrectOption(values.Length > 5 ? values[5] : null, options)
        });
    }

    private static void TryAddEmbeddedQuestion(
        string[] values,
        ISet<string> selectedCategoryNames,
        List<QuizQuestion> destination)
    {
        if (values.Length < 7 || string.IsNullOrWhiteSpace(values[0]) ||
            !selectedCategoryNames.Contains(values[0].Trim()))
        {
            return;
        }

        string[] questionValues = new string[6];
        Array.Copy(values, 1, questionValues, 0, questionValues.Length);
        TryAddQuestion(questionValues, destination);
    }

    private static int ParseCorrectOption(string value, string[] options)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return -1;
        }

        string trimmedValue = value.Trim();

        if (int.TryParse(trimmedValue, out int numericOption) &&
            numericOption >= 1 && numericOption <= options.Length)
        {
            return numericOption - 1;
        }

        if (trimmedValue.Length == 1)
        {
            char letterOption = char.ToUpperInvariant(trimmedValue[0]);

            if (letterOption >= 'A' && letterOption < 'A' + options.Length)
            {
                return letterOption - 'A';
            }
        }

        for (int optionIndex = 0; optionIndex < options.Length; optionIndex++)
        {
            if (string.Equals(options[optionIndex], trimmedValue, StringComparison.OrdinalIgnoreCase))
            {
                return optionIndex;
            }
        }

        return -1;
    }

    private static int GetColumnIndex(string cellReference)
    {
        if (string.IsNullOrWhiteSpace(cellReference))
        {
            return -1;
        }

        int columnIndex = 0;
        int characterIndex = 0;

        while (characterIndex < cellReference.Length && char.IsLetter(cellReference[characterIndex]))
        {
            columnIndex = (columnIndex * 26) +
                (char.ToUpperInvariant(cellReference[characterIndex]) - 'A' + 1);
            characterIndex++;
        }

        return columnIndex - 1;
    }
}