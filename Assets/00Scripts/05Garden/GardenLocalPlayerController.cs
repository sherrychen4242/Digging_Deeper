using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterController))]
public sealed class GardenLocalPlayerController : MonoBehaviour
{
    private const float Gravity = -20f;
    private const float GroundedVerticalVelocity = -2f;

    [Header("First-Person View")]
    [SerializeField, Min(0.1f)] private float eyeHeight = 1.6f;
    [SerializeField, Min(0.01f)] private float lookSensitivity = 2f;
    [SerializeField, Range(1f, 89f)] private float maximumLookAngle = 80f;
    [SerializeField, Range(-89f, 89f)] private float initialLookPitch = 25f;

    private CharacterController characterController;
    private Camera playerCamera;
    private Vector2 minimumPosition;
    private Vector2 maximumPosition;
    private float movementSpeed = 4f;
    private float verticalVelocity;
    private float lookPitch;

    public float InteractionDistance { get; private set; } = 3f;

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        eyeHeight = Mathf.Max(0.1f, eyeHeight);
        lookSensitivity = Mathf.Max(0.01f, lookSensitivity);
        maximumLookAngle = Mathf.Clamp(maximumLookAngle, 1f, 89f);
        lookPitch = Mathf.Clamp(initialLookPitch, -maximumLookAngle, maximumLookAngle);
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

    private void Update()
    {
        if (characterController == null)
        {
            return;
        }

        UpdateLookRotation();

        float horizontalInput = Input.GetAxisRaw("Horizontal");
        float verticalInput = Input.GetAxisRaw("Vertical");
        Vector3 cameraForward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);

        if (cameraForward.sqrMagnitude <= Mathf.Epsilon)
        {
            cameraForward = Vector3.forward;
        }

        cameraForward.Normalize();
        Vector3 cameraRight = Vector3.Cross(Vector3.up, cameraForward).normalized;
        Vector3 horizontalMovement = cameraRight * horizontalInput + cameraForward * verticalInput;
        horizontalMovement = Vector3.ClampMagnitude(horizontalMovement, 1f);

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

    private void UpdateLookRotation()
    {
        if (!Input.GetMouseButton(1))
        {
            return;
        }

        float yaw = Input.GetAxis("Mouse X") * lookSensitivity;
        float pitch = Input.GetAxis("Mouse Y") * lookSensitivity;
        transform.Rotate(Vector3.up, yaw, Space.World);
        lookPitch = Mathf.Clamp(lookPitch - pitch, -maximumLookAngle, maximumLookAngle);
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
        if (playerCamera == null)
        {
            return;
        }

        Vector3 eyePosition = transform.position + Vector3.up * eyeHeight;
        Quaternion eyeRotation = Quaternion.Euler(lookPitch, transform.eulerAngles.y, 0f);
        playerCamera.transform.SetPositionAndRotation(eyePosition, eyeRotation);
    }
}