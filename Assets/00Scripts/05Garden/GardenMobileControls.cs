using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DefaultExecutionOrder(-90)]
[DisallowMultipleComponent]
public sealed class GardenMobileControls : MonoBehaviour
{
    private const int ControlsSortingOrder = 50;

    private readonly HashSet<int> actionTouchIds = new HashSet<int>();

    private GameObject controlsRoot;
    private RectTransform joystickTransform;
    private RectTransform joystickKnobTransform;
    private RectTransform actionButtonTransform;
    private TextMeshProUGUI actionButtonLabel;
    private GardenGameManager gardenManager;
    private int joystickTouchId = -1;
    private int lookTouchId = -1;
    private string actionLabel;

    public bool IsActive { get; private set; }
    public Vector2 Movement { get; private set; }
    public Vector2 LookDelta { get; private set; }
    public Vector2 ActionTargetScreenPosition { get; private set; }

    private void Awake()
    {
        if (!MobileGameplayControls.ShouldShowForCurrentDevice())
        {
            enabled = false;
            return;
        }

        IsActive = true;
        Input.multiTouchEnabled = true;
        ResetActionTarget();
        CreateControls();
    }

    public void Configure(
        GardenGameManager manager,
        GardenLocalPlayerController playerController)
    {
        gardenManager = manager;
        playerController?.SetMobileControls(this);
        RefreshActionLabel();
    }

    private void Update()
    {
        if (!IsActive || controlsRoot == null)
        {
            return;
        }

        LookDelta = Vector2.zero;
        ClampActionTargetToScreen();
        RefreshActionLabel();

        for (int touchIndex = 0; touchIndex < Input.touchCount; touchIndex++)
        {
            ProcessTouch(Input.GetTouch(touchIndex));
        }
    }

    private void OnDestroy()
    {
        if (controlsRoot != null)
        {
            Destroy(controlsRoot);
        }
    }

    private void ProcessTouch(Touch touch)
    {
        if (touch.fingerId == joystickTouchId)
        {
            UpdateJoystick(touch.position);

            if (IsTouchEnding(touch.phase))
            {
                ResetJoystick();
            }

            return;
        }

        if (actionTouchIds.Contains(touch.fingerId))
        {
            if (IsTouchEnding(touch.phase))
            {
                actionTouchIds.Remove(touch.fingerId);
            }

            return;
        }

        if (touch.fingerId == lookTouchId)
        {
            SetActionTarget(touch.position);

            if (touch.phase == TouchPhase.Moved)
            {
                LookDelta += touch.deltaPosition;
            }

            if (IsTouchEnding(touch.phase))
            {
                lookTouchId = -1;
            }

            return;
        }

        if (touch.phase != TouchPhase.Began)
        {
            return;
        }

        if (IsInside(joystickTransform, touch.position))
        {
            joystickTouchId = touch.fingerId;
            UpdateJoystick(touch.position);
            return;
        }

        if (IsInside(actionButtonTransform, touch.position))
        {
            actionTouchIds.Add(touch.fingerId);
            gardenManager?.TryInteractAtScreenPosition(ActionTargetScreenPosition);
            return;
        }

        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(touch.fingerId))
        {
            return;
        }

        if (lookTouchId < 0)
        {
            lookTouchId = touch.fingerId;
            SetActionTarget(touch.position);
        }
    }

    private void UpdateJoystick(Vector2 screenPosition)
    {
        if (joystickTransform == null ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                joystickTransform,
                screenPosition,
                null,
                out Vector2 localPosition))
        {
            return;
        }

        float radius = Mathf.Min(joystickTransform.rect.width, joystickTransform.rect.height) * 0.5f;

        if (radius <= Mathf.Epsilon)
        {
            return;
        }

        Movement = Vector2.ClampMagnitude(localPosition / radius, 1f);

        if (joystickKnobTransform != null)
        {
            joystickKnobTransform.anchoredPosition = Movement * (radius * 0.5f);
        }
    }

    private void ResetJoystick()
    {
        joystickTouchId = -1;
        Movement = Vector2.zero;

        if (joystickKnobTransform != null)
        {
            joystickKnobTransform.anchoredPosition = Vector2.zero;
        }
    }

    private void ResetActionTarget()
    {
        ActionTargetScreenPosition = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
    }

    private void SetActionTarget(Vector2 screenPosition)
    {
        ActionTargetScreenPosition = screenPosition;
        ClampActionTargetToScreen();
    }

    private void ClampActionTargetToScreen()
    {
        if (Screen.width <= 0 || Screen.height <= 0)
        {
            return;
        }

        ActionTargetScreenPosition = new Vector2(
            Mathf.Clamp(ActionTargetScreenPosition.x, 0f, Screen.width),
            Mathf.Clamp(ActionTargetScreenPosition.y, 0f, Screen.height));
    }

    private void RefreshActionLabel()
    {
        if (actionButtonLabel == null)
        {
            return;
        }

        string nextActionLabel = gardenManager != null
            ? gardenManager.GetMobileActionLabel()
            : "ACTION";

        if (nextActionLabel == actionLabel)
        {
            return;
        }

        actionLabel = nextActionLabel;
        actionButtonLabel.text = actionLabel;
    }

    private void CreateControls()
    {
        controlsRoot = new GameObject(
            "Garden Mobile Controls",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster));

        Canvas canvas = controlsRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.overrideSorting = true;
        canvas.sortingOrder = ControlsSortingOrder;

        CanvasScaler canvasScaler = controlsRoot.GetComponent<CanvasScaler>();
        canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        canvasScaler.referenceResolution = new Vector2(1920f, 1080f);
        canvasScaler.matchWidthOrHeight =
            MobileScreenPresentation.GetResponsiveMatchWidthOrHeight();

        Sprite controlSprite = Resources.GetBuiltinResource<Sprite>("UI/Skin/Knob.psd");

        joystickTransform = CreateControlImage(
            "Garden Movement Joystick",
            new Vector2(0.13f, 0.18f),
            new Vector2(220f, 220f),
            new Color(0.04f, 0.14f, 0.09f, 0.38f),
            controlSprite);
        joystickKnobTransform = CreateControlImage(
            "Garden Joystick Knob",
            new Vector2(0.5f, 0.5f),
            new Vector2(96f, 96f),
            new Color(0.85f, 1f, 0.88f, 0.58f),
            controlSprite,
            joystickTransform);
        actionButtonTransform = CreateControlImage(
            "Garden Action Button",
            new Vector2(0.86f, 0.18f),
            new Vector2(170f, 170f),
            new Color(0.18f, 0.52f, 0.25f, 0.62f),
            controlSprite);
        actionButtonLabel = CreateButtonLabel(actionButtonTransform);
        RefreshActionLabel();
    }

    private static TextMeshProUGUI CreateButtonLabel(RectTransform buttonTransform)
    {
        GameObject labelObject = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        RectTransform labelTransform = labelObject.GetComponent<RectTransform>();
        labelTransform.SetParent(buttonTransform, false);
        labelTransform.anchorMin = Vector2.zero;
        labelTransform.anchorMax = Vector2.one;
        labelTransform.offsetMin = Vector2.zero;
        labelTransform.offsetMax = Vector2.zero;

        TextMeshProUGUI text = labelObject.GetComponent<TextMeshProUGUI>();
        text.font = TMP_Settings.defaultFontAsset;
        text.alignment = TextAlignmentOptions.Center;
        text.fontSize = 24f;
        text.color = new Color(1f, 1f, 1f, 0.94f);
        text.enableWordWrapping = true;
        text.raycastTarget = false;
        return text;
    }

    private RectTransform CreateControlImage(
        string name,
        Vector2 anchor,
        Vector2 size,
        Color color,
        Sprite controlSprite,
        Transform parent = null)
    {
        GameObject controlObject = new GameObject(name, typeof(RectTransform), typeof(Image));
        RectTransform controlTransform = controlObject.GetComponent<RectTransform>();
        controlTransform.SetParent(parent != null ? parent : controlsRoot.transform, false);
        controlTransform.anchorMin = anchor;
        controlTransform.anchorMax = anchor;
        controlTransform.pivot = new Vector2(0.5f, 0.5f);
        controlTransform.anchoredPosition = Vector2.zero;
        controlTransform.sizeDelta = size;

        Image image = controlObject.GetComponent<Image>();
        image.sprite = controlSprite;
        image.color = color;
        image.raycastTarget = false;
        return controlTransform;
    }

    private static bool IsInside(RectTransform controlTransform, Vector2 screenPosition)
    {
        return controlTransform != null &&
            RectTransformUtility.RectangleContainsScreenPoint(controlTransform, screenPosition, null);
    }

    private static bool IsTouchEnding(TouchPhase phase)
    {
        return phase == TouchPhase.Ended || phase == TouchPhase.Canceled;
    }
}