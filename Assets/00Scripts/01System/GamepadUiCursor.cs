using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
public sealed class GamepadUiCursor : MonoBehaviour
{
    private const float StickDeadzone = 0.1f;
    private const float CursorSpeed = 900f;

    private static GamepadUiCursor instance;
    private static bool wasUiElementClickedThisFrame;

    private readonly List<RaycastResult> raycastResults = new List<RaycastResult>();
    private Vector2 cursorPosition;
    private bool hasCursorPosition;

    public static bool IsUiCursorActive =>
        Gamepad.current != null && Cursor.lockState != CursorLockMode.Locked;
    public static bool WasUiElementClickedThisFrame => wasUiElementClickedThisFrame;
    public static Vector2 CursorPosition => instance != null && instance.hasCursorPosition
        ? instance.cursorPosition
        : new Vector2(Input.mousePosition.x, Input.mousePosition.y);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureInstance()
    {
        if (instance != null)
        {
            return;
        }

        GameObject cursorObject = new GameObject("Gamepad UI Cursor");
        instance = cursorObject.AddComponent<GamepadUiCursor>();
        DontDestroyOnLoad(cursorObject);
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void Update()
    {
        wasUiElementClickedThisFrame = false;
        Gamepad gamepad = Gamepad.current;

        if (gamepad == null || !IsUiCursorActive)
        {
            hasCursorPosition = false;
            return;
        }

        EnsureCursorPosition();

        Vector2 stickInput = gamepad.rightStick.ReadValue();

        if (!GardenLocalPlayerController.IsGamepadCameraOrbitActive &&
            stickInput.sqrMagnitude > StickDeadzone * StickDeadzone)
        {
            cursorPosition += stickInput * CursorSpeed * Time.unscaledDeltaTime;
            cursorPosition.x = Mathf.Clamp(cursorPosition.x, 0f, Screen.width);
            cursorPosition.y = Mathf.Clamp(cursorPosition.y, 0f, Screen.height);
            Mouse.current?.WarpCursorPosition(cursorPosition);
        }

        if (gamepad.buttonSouth.wasPressedThisFrame)
        {
            wasUiElementClickedThisFrame = ClickUiAtCursorPosition();
        }
    }

    private void EnsureCursorPosition()
    {
        if (hasCursorPosition)
        {
            return;
        }

        cursorPosition = Mouse.current != null
            ? Mouse.current.position.ReadValue()
            : Input.mousePosition;
        cursorPosition.x = Mathf.Clamp(cursorPosition.x, 0f, Screen.width);
        cursorPosition.y = Mathf.Clamp(cursorPosition.y, 0f, Screen.height);
        hasCursorPosition = true;
    }

    private bool ClickUiAtCursorPosition()
    {
        EventSystem eventSystem = EventSystem.current;

        if (eventSystem == null)
        {
            return false;
        }

        PointerEventData pointerEventData = new PointerEventData(eventSystem)
        {
            button = PointerEventData.InputButton.Left,
            clickCount = 1,
            position = cursorPosition
        };
        raycastResults.Clear();
        eventSystem.RaycastAll(pointerEventData, raycastResults);

        if (raycastResults.Count == 0)
        {
            return false;
        }

        RaycastResult hit = raycastResults[0];
        pointerEventData.pointerCurrentRaycast = hit;
        pointerEventData.pointerPressRaycast = hit;
        GameObject target = ExecuteEvents.GetEventHandler<IPointerDownHandler>(hit.gameObject);

        if (target == null)
        {
            return true;
        }

        eventSystem.SetSelectedGameObject(target, pointerEventData);
        ExecuteEvents.Execute(target, pointerEventData, ExecuteEvents.pointerDownHandler);
        ExecuteEvents.Execute(target, pointerEventData, ExecuteEvents.pointerUpHandler);
        ExecuteEvents.Execute(target, pointerEventData, ExecuteEvents.pointerClickHandler);
        return true;
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
        }
    }
}