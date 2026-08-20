using System.Collections.Generic;
using System.Runtime.InteropServices;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
public sealed class MobileGameplayControls : MonoBehaviour
{
    private const int ControlsSortingOrder = 50;
    private const float MinimumActiveTimeScale = 0.001f;

    public bool IsActive { get; private set; }
    public Vector2 Movement { get; private set; }
    public Vector2 LookDelta { get; private set; }
    public bool DigPressedThisFrame { get; private set; }
    public bool JumpPressedThisFrame { get; private set; }
    public bool FirePressedThisFrame { get; private set; }
    public bool UseWaterPressedThisFrame { get; private set; }

    private readonly HashSet<int> actionTouchIds = new HashSet<int>();

    private GameObject controlsRoot;
    private RectTransform joystickTransform;
    private RectTransform joystickKnobTransform;
    private RectTransform fireButtonTransform;
    private RectTransform jumpButtonTransform;
    private RectTransform digButtonTransform;
    private RectTransform waterButtonTransform;
    private int joystickTouchId = -1;
    private int lookTouchId = -1;

    public static bool ShouldShowForCurrentDevice()
    {
        if (Application.isMobilePlatform || SystemInfo.deviceType == DeviceType.Handheld)
        {
            return true;
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        return IsMobileWebGlBrowser() != 0;
#else
        return false;
#endif
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")]
    private static extern int IsMobileWebGlBrowser();
#endif

    private void Awake()
    {
        if (!ShouldShowForCurrentDevice())
        {
            enabled = false;
            return;
        }

        IsActive = true;
        Input.multiTouchEnabled = true;
        CreateControls();
    }

    private void Update()
    {
        if (!IsActive || controlsRoot == null)
        {
            return;
        }

        bool canAcceptInput = Time.timeScale > MinimumActiveTimeScale &&
            !MatchSummaryOverlay.IsSummaryVisible;

        if (controlsRoot.activeSelf != canAcceptInput)
        {
            controlsRoot.SetActive(canAcceptInput);
        }

        ClearFrameInput();

        if (!canAcceptInput)
        {
            ResetTouches();
            return;
        }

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

        if (TryPressActionButton(touch.position))
        {
            actionTouchIds.Add(touch.fingerId);
            return;
        }

        if (lookTouchId < 0)
        {
            lookTouchId = touch.fingerId;
        }
    }

    private bool TryPressActionButton(Vector2 screenPosition)
    {
        if (IsInside(fireButtonTransform, screenPosition))
        {
            FirePressedThisFrame = true;
            return true;
        }

        if (IsInside(jumpButtonTransform, screenPosition))
        {
            JumpPressedThisFrame = true;
            return true;
        }

        if (IsInside(digButtonTransform, screenPosition))
        {
            DigPressedThisFrame = true;
            return true;
        }

        if (IsInside(waterButtonTransform, screenPosition))
        {
            UseWaterPressedThisFrame = true;
            return true;
        }

        return false;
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

    private void ClearFrameInput()
    {
        LookDelta = Vector2.zero;
        DigPressedThisFrame = false;
        JumpPressedThisFrame = false;
        FirePressedThisFrame = false;
        UseWaterPressedThisFrame = false;
    }

    private void ResetTouches()
    {
        actionTouchIds.Clear();
        lookTouchId = -1;
        ResetJoystick();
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

    private void CreateControls()
    {
        controlsRoot = new GameObject(
            "Mobile Gameplay Controls",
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
            "Movement Joystick",
            new Vector2(0.13f, 0.18f),
            new Vector2(220f, 220f),
            new Color(0.04f, 0.08f, 0.12f, 0.35f),
            controlSprite);
        joystickKnobTransform = CreateControlImage(
            "Joystick Knob",
            new Vector2(0.5f, 0.5f),
            new Vector2(96f, 96f),
            new Color(0.9f, 0.95f, 1f, 0.5f),
            controlSprite,
            joystickTransform);

        fireButtonTransform = CreateButton(
            "Fire Button",
            "FIRE",
            new Vector2(0.87f, 0.16f),
            new Color(0.87f, 0.3f, 0.12f, 0.52f),
            controlSprite);
        jumpButtonTransform = CreateButton(
            "Jump Button",
            "JUMP",
            new Vector2(0.72f, 0.11f),
            new Color(0.18f, 0.45f, 0.86f, 0.52f),
            controlSprite);
        digButtonTransform = CreateButton(
            "Dig Button",
            "DIG",
            new Vector2(0.7f, 0.32f),
            new Color(0.5f, 0.3f, 0.1f, 0.52f),
            controlSprite);
        waterButtonTransform = CreateButton(
            "Water Button",
            "WATER",
            new Vector2(0.89f, 0.84f),
            new Color(0.12f, 0.65f, 0.72f, 0.52f),
            controlSprite);
    }

    private RectTransform CreateButton(
        string name,
        string label,
        Vector2 anchor,
        Color color,
        Sprite controlSprite)
    {
        RectTransform buttonTransform = CreateControlImage(
            name,
            anchor,
            new Vector2(150f, 150f),
            color,
            controlSprite);

        GameObject labelObject = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        RectTransform labelTransform = labelObject.GetComponent<RectTransform>();
        labelTransform.SetParent(buttonTransform, false);
        labelTransform.anchorMin = Vector2.zero;
        labelTransform.anchorMax = Vector2.one;
        labelTransform.offsetMin = Vector2.zero;
        labelTransform.offsetMax = Vector2.zero;

        TextMeshProUGUI text = labelObject.GetComponent<TextMeshProUGUI>();
        text.font = TMP_Settings.defaultFontAsset;
        text.text = label;
        text.alignment = TextAlignmentOptions.Center;
        text.fontSize = 26f;
        text.color = new Color(1f, 1f, 1f, 0.9f);
        text.raycastTarget = false;
        return buttonTransform;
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