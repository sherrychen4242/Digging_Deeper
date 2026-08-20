using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterController))]
public sealed class GardenLocalPlayerController : MonoBehaviour
{
    private const float Gravity = -20f;
    private const float GroundedVerticalVelocity = -2f;
    private static readonly int IsMovingHash = Animator.StringToHash("IsMoving");
    private static readonly int IsPlowingHash = Animator.StringToHash("IsPlowing");
    private static readonly int IsWateringHash = Animator.StringToHash("IsWatering");
    private static readonly int IsHarvestingHash = Animator.StringToHash("IsHarvesting");
    private static readonly int IsPlantingHash = Animator.StringToHash("IsPlanting");

    [Header("Third-Person View")]
    [SerializeField] private Transform cameraPositionTransform;
    [SerializeField, Min(0.1f)] private float defaultCameraDistance = 6f;
    [SerializeField, Min(0.01f)] private float lookSensitivity = 2f;
    [SerializeField, Range(1f, 89f)] private float maximumLookAngle = 80f;
    [SerializeField, Range(-89f, 89f)] private float initialLookPitch = 25f;

    [Header("Movement")]
    [SerializeField, Min(1f)] private float turnSpeed = 540f;

    [Header("Touch")]
    [SerializeField, Min(0.01f)] private float touchLookSensitivity = 0.18f;

    [Header("Gamepad")]
    [SerializeField, Range(0.01f, 0.95f)] private float gamepadStickDeadzone = 0.15f;
    [SerializeField, Min(1f)] private float gamepadLookSpeed = 180f;

    [Header("Worm Animation")]
    [SerializeField] private Animator wormAnimator;

    private static GardenLocalPlayerController activeController;

    private CharacterController characterController;
    private Camera playerCamera;
    private Vector2 minimumPosition;
    private Vector2 maximumPosition;
    private float movementSpeed = 4f;
    private float verticalVelocity;
    private float cameraDistance;
    private float cameraPitch;
    private float cameraYaw;
    private GardenMobileControls mobileControls;

    public float InteractionDistance { get; private set; } = 3f;
    public static bool IsGamepadCameraOrbitActive =>
        activeController != null && activeController.isActiveAndEnabled &&
        Gamepad.current != null && Gamepad.current.rightShoulder.isPressed;

    private void Awake()
    {
        activeController = this;
        characterController = GetComponent<CharacterController>();
        defaultCameraDistance = Mathf.Max(0.1f, defaultCameraDistance);
        lookSensitivity = Mathf.Max(0.01f, lookSensitivity);
        maximumLookAngle = Mathf.Clamp(maximumLookAngle, 1f, 89f);
        initialLookPitch = Mathf.Clamp(initialLookPitch, -maximumLookAngle, maximumLookAngle);
        turnSpeed = Mathf.Max(1f, turnSpeed);
        touchLookSensitivity = Mathf.Max(0.01f, touchLookSensitivity);
        gamepadStickDeadzone = Mathf.Clamp(gamepadStickDeadzone, 0.01f, 0.95f);
        gamepadLookSpeed = Mathf.Max(1f, gamepadLookSpeed);

        if (wormAnimator == null)
        {
            wormAnimator = GetComponentInChildren<Animator>(true);
        }

        SetAnimatorBool(IsMovingHash, false);
    }

    public void Configure(
        Camera cameraToFollow,
        Vector2 minimumWorldPosition,
        Vector2 maximumWorldPosition,
        float moveSpeed,
        float interactionDistance)
    {
        playerCamera = cameraToFollow;
        minimumPosition = Vector2.Min(minimumWorldPosition, maximumWorldPosition);
        maximumPosition = Vector2.Max(minimumWorldPosition, maximumWorldPosition);
        movementSpeed = Mathf.Max(0.1f, moveSpeed);
        InteractionDistance = Mathf.Max(0.1f, interactionDistance);
        ClampToGardenBounds();
        InitializeCameraOrbit();
        UpdateCameraTransform();
    }

    public void Teleport(Vector3 worldPosition)
    {
        if (characterController == null)
        {
            transform.position = worldPosition;
            return;
        }

        bool wasEnabled = characterController.enabled;
        characterController.enabled = false;
        transform.position = worldPosition;
        verticalVelocity = 0f;
        characterController.enabled = wasEnabled;
        ClampToGardenBounds();
        UpdateCameraTransform();
    }

    public void PlayPlowingAnimation()
    {
        PlayActionAnimation(IsPlowingHash);
    }

    public void PlayWateringAnimation()
    {
        PlayActionAnimation(IsWateringHash);
    }

    public void PlayHarvestingAnimation()
    {
        PlayActionAnimation(IsHarvestingHash);
    }

    public void PlayPlantingAnimation()
    {
        PlayActionAnimation(IsPlantingHash);
    }

    public void SetMobileControls(GardenMobileControls controls)
    {
        mobileControls = controls;
    }

    private void Update()
    {
        if (characterController == null)
        {
            SetAnimatorBool(IsMovingHash, false);
            return;
        }

        UpdateCameraOrbit();

        Vector2 movementInput = new Vector2(
            Input.GetAxisRaw("Horizontal"),
            Input.GetAxisRaw("Vertical"));

        if (mobileControls != null && mobileControls.IsActive)
        {
            movementInput += mobileControls.Movement;
        }

        movementInput = Vector2.ClampMagnitude(movementInput, 1f);
        float horizontalInput = movementInput.x;
        float verticalInput = movementInput.y;
        Vector3 cameraForward = playerCamera != null
            ? Quaternion.Euler(0f, cameraYaw, 0f) * Vector3.forward
            : transform.forward;
        cameraForward = Vector3.ProjectOnPlane(cameraForward, Vector3.up);

        if (cameraForward.sqrMagnitude <= Mathf.Epsilon)
        {
            cameraForward = Vector3.forward;
        }

        cameraForward.Normalize();
        Vector3 cameraRight = Vector3.Cross(Vector3.up, cameraForward).normalized;
        Vector3 horizontalMovement = cameraRight * horizontalInput + cameraForward * verticalInput;
        horizontalMovement = Vector3.ClampMagnitude(horizontalMovement, 1f);
        bool isMoving = horizontalMovement.sqrMagnitude > Mathf.Epsilon;
        SetAnimatorBool(IsMovingHash, isMoving);

        if (isMoving)
        {
            Quaternion targetRotation = Quaternion.LookRotation(horizontalMovement, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation,
                targetRotation,
                turnSpeed * Time.deltaTime);
        }

        if (characterController.isGrounded && verticalVelocity <= 0f)
        {
            verticalVelocity = GroundedVerticalVelocity;
        }

        verticalVelocity += Gravity * Time.deltaTime;
        characterController.Move(
            (horizontalMovement * movementSpeed + Vector3.up * verticalVelocity) * Time.deltaTime);

        ClampToGardenBounds();
    }

    private void LateUpdate()
    {
        UpdateCameraTransform();
    }

    private void UpdateCameraOrbit()
    {
        bool isMouseOrbiting = Input.GetMouseButton(1);
        Gamepad gamepad = Gamepad.current;
        bool isGamepadOrbiting = gamepad != null && gamepad.rightShoulder.isPressed;
        Vector2 touchLookDelta = mobileControls != null && mobileControls.IsActive
            ? mobileControls.LookDelta
            : Vector2.zero;
        bool isTouchOrbiting = touchLookDelta.sqrMagnitude > Mathf.Epsilon;

        if (!isMouseOrbiting && !isGamepadOrbiting && !isTouchOrbiting)
        {
            return;
        }

        float yaw = isMouseOrbiting ? Input.GetAxis("Mouse X") * lookSensitivity : 0f;
        float pitch = isMouseOrbiting ? Input.GetAxis("Mouse Y") * lookSensitivity : 0f;
        yaw += touchLookDelta.x * touchLookSensitivity;
        pitch += touchLookDelta.y * touchLookSensitivity;

        if (isGamepadOrbiting)
        {
            Vector2 stickInput = gamepad.rightStick.ReadValue();

            if (stickInput.sqrMagnitude >= gamepadStickDeadzone * gamepadStickDeadzone)
            {
                yaw += stickInput.x * gamepadLookSpeed * Time.deltaTime;
                pitch += stickInput.y * gamepadLookSpeed * Time.deltaTime;
            }
        }

        cameraYaw += yaw;
        cameraPitch = Mathf.Clamp(cameraPitch - pitch, -maximumLookAngle, maximumLookAngle);
    }

    private void PlayActionAnimation(int triggerHash)
    {
        if (wormAnimator == null)
        {
            return;
        }

        wormAnimator.ResetTrigger(IsPlowingHash);
        wormAnimator.ResetTrigger(IsWateringHash);
        wormAnimator.ResetTrigger(IsHarvestingHash);
        wormAnimator.ResetTrigger(IsPlantingHash);
        wormAnimator.SetTrigger(triggerHash);
    }

    private void ClampToGardenBounds()
    {
        if (characterController == null)
        {
            return;
        }

        float horizontalRadius = characterController.radius;
        float minimumX = minimumPosition.x + horizontalRadius;
        float maximumX = maximumPosition.x - horizontalRadius;
        float minimumZ = minimumPosition.y + horizontalRadius;
        float maximumZ = maximumPosition.y - horizontalRadius;
        Vector3 clampedPosition = transform.position;
        clampedPosition.x = minimumX <= maximumX
            ? Mathf.Clamp(clampedPosition.x, minimumX, maximumX)
            : (minimumPosition.x + maximumPosition.x) * 0.5f;
        clampedPosition.z = minimumZ <= maximumZ
            ? Mathf.Clamp(clampedPosition.z, minimumZ, maximumZ)
            : (minimumPosition.y + maximumPosition.y) * 0.5f;

        if ((clampedPosition - transform.position).sqrMagnitude <= Mathf.Epsilon)
        {
            return;
        }

        bool wasEnabled = characterController.enabled;
        characterController.enabled = false;
        transform.position = clampedPosition;
        characterController.enabled = wasEnabled;
    }

    private void UpdateCameraTransform()
    {
        if (playerCamera == null || cameraDistance <= Mathf.Epsilon)
        {
            return;
        }

        Vector3 cameraOffset =
            Quaternion.Euler(cameraPitch, cameraYaw, 0f) * Vector3.back * cameraDistance;
        Vector3 cameraPosition = transform.position + cameraOffset;
        Vector3 lookDirection = GetCameraLookTarget() - cameraPosition;

        if (lookDirection.sqrMagnitude <= Mathf.Epsilon)
        {
            return;
        }

        playerCamera.transform.SetPositionAndRotation(
            cameraPosition,
            Quaternion.LookRotation(lookDirection, Vector3.up));
    }

    private void InitializeCameraOrbit()
    {
        Vector3 cameraOffset = cameraPositionTransform != null
            ? cameraPositionTransform.position - transform.position
            : Quaternion.Euler(initialLookPitch, transform.eulerAngles.y, 0f) *
                Vector3.back * defaultCameraDistance;

        if (cameraOffset.sqrMagnitude <= Mathf.Epsilon)
        {
            cameraOffset = Quaternion.Euler(initialLookPitch, transform.eulerAngles.y, 0f) *
                Vector3.back * defaultCameraDistance;
        }

        cameraDistance = cameraOffset.magnitude;
        cameraPitch = Mathf.Clamp(
            Mathf.Asin(Mathf.Clamp(cameraOffset.y / cameraDistance, -1f, 1f)) * Mathf.Rad2Deg,
            -maximumLookAngle,
            maximumLookAngle);
        cameraYaw = Mathf.Atan2(-cameraOffset.x, -cameraOffset.z) * Mathf.Rad2Deg;
    }

    private Vector3 GetCameraLookTarget()
    {
        return characterController != null
            ? characterController.bounds.center
            : transform.position;
    }

    private void SetAnimatorBool(int parameterHash, bool value)
    {
        if (wormAnimator != null)
        {
            wormAnimator.SetBool(parameterHash, value);
        }
    }

    private void OnDestroy()
    {
        if (activeController == this)
        {
            activeController = null;
        }
    }
}