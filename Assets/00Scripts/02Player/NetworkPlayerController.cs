using Photon.Pun;
using TMPro;
using UnityEngine;

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PhotonView))]
public sealed class NetworkPlayerController : MonoBehaviourPun
{
    private const float NameTagVerticalOffset = 0.35f;
    private const float NameTagFontSize = 4f;
    private const float MaximumMoveStepDistance = 0.2f;
    private static Camera cachedViewerCamera;

    [Header("Movement")]
    [SerializeField] private float movementSpeed = 5f;
    [SerializeField] private float mouseSensitivity = 150f;
    [SerializeField] private float gravity = -20f;
    [SerializeField] private float maxLookAngle = 60f;

    [Header("Jumping")]
    [SerializeField] private float jumpHeight = 3f;
    [SerializeField] private int maximumJumpCount = 3;

    [Header("Respawning")]
    [SerializeField] private float fallRespawnY = -20f;

    [Header("Local Components")]
    [SerializeField] private Camera localPlayerCamera;

    public Camera LocalPlayerCamera => localPlayerCamera;

    private CharacterController characterController;
    private PlayerStats playerStats;
    private float verticalVelocity;
    private int jumpsUsed;
    private float cameraPitch;
    private float gardenMovementSpeedMultiplier = 1f;
    private bool isQuestionInputBlocked;
    private Transform nameTagTransform;
    private TextMeshPro nameTagText;

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        playerStats = GetComponent<PlayerStats>();

        if (playerStats == null)
        {
            playerStats = gameObject.AddComponent<PlayerStats>();
            photonView.RefreshRpcMonoBehaviourCache();
        }

        if (GetComponent<VoxelInteractor>() == null)
        {
            gameObject.AddComponent<VoxelInteractor>();
        }

        CreateNameTag();

        if (!photonView.IsMine)
        {
            DisableLocalComponents();
        }
    }

    private void Start()
    {
        if (!photonView.IsMine || isQuestionInputBlocked)
        {
            return;
        }

        if (localPlayerCamera != null)
        {
            cameraPitch = NormalizeAngle(localPlayerCamera.transform.localEulerAngles.x);
            cachedViewerCamera = localPlayerCamera;
        }

        characterController.detectCollisions = true;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void Update()
    {
        // A client may only process input for the player object it owns.
        if (!photonView.IsMine)
        {
            return;
        }

        if (playerStats != null && !playerStats.IsAlive)
        {
            return;
        }

        if (playerStats != null && transform.position.y < fallRespawnY)
        {
            playerStats.RequestFallRespawn();
            return;
        }

        if (isQuestionInputBlocked)
        {
            return;
        }

        if (playerStats != null &&
            (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)))
        {
            playerStats.RequestUseWater();
        }

        RotatePlayer();
        MovePlayer();

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void LateUpdate()
    {
        UpdateNameTag();
    }

    private void RotatePlayer()
    {
        float mouseX = Input.GetAxis("Mouse X");
        float mouseY = Input.GetAxis("Mouse Y");

        float rotationAmount =
            mouseX *
            mouseSensitivity *
            Time.deltaTime;

        transform.Rotate(UnityEngine.Vector3.up, rotationAmount);

        if (localPlayerCamera == null)
        {
            return;
        }

        float pitchAmount =
            mouseY *
            mouseSensitivity *
            Time.deltaTime;

        cameraPitch = Mathf.Clamp(cameraPitch - pitchAmount, -maxLookAngle, maxLookAngle);
        localPlayerCamera.transform.localRotation = UnityEngine.Quaternion.Euler(cameraPitch, 0f, 0f);
    }

    private void MovePlayer()
    {
        float horizontalInput = Input.GetAxisRaw("Horizontal");
        float verticalInput = Input.GetAxisRaw("Vertical");

        UnityEngine.Vector3 horizontalMovement =
            transform.right * horizontalInput +
            transform.forward * verticalInput;

        horizontalMovement = UnityEngine.Vector3.ClampMagnitude(horizontalMovement, 1f);

        if (characterController.isGrounded && verticalVelocity <= 0f)
        {
            verticalVelocity = -2f;
            jumpsUsed = 0;
        }

        if (Input.GetKeyDown(KeyCode.Space) && jumpsUsed < maximumJumpCount)
        {
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            jumpsUsed++;
        }

        verticalVelocity += gravity * Time.deltaTime;

        UnityEngine.Vector3 finalMovement =
            horizontalMovement * (movementSpeed * gardenMovementSpeedMultiplier) +
            UnityEngine.Vector3.up * verticalVelocity;

        Vector3 frameDisplacement = finalMovement * Time.deltaTime;
        float displacementMagnitude = frameDisplacement.magnitude;

        if (displacementMagnitude <= Mathf.Epsilon)
        {
            return;
        }

        int stepCount = Mathf.Max(1, Mathf.CeilToInt(displacementMagnitude / MaximumMoveStepDistance));
        Vector3 stepDisplacement = frameDisplacement / stepCount;

        for (int stepIndex = 0; stepIndex < stepCount; stepIndex++)
        {
            characterController.Move(stepDisplacement);
        }
    }

    public void RespawnAt(Vector3 position)
    {
        if (characterController == null)
        {
            transform.position = position;
            return;
        }

        bool wasEnabled = characterController.enabled;
        characterController.enabled = false;
        transform.position = position;
        verticalVelocity = 0f;
        jumpsUsed = 0;
        characterController.enabled = wasEnabled;
    }

    public void SetGardenMovementSpeedMultiplier(float multiplier)
    {
        gardenMovementSpeedMultiplier = Mathf.Max(0f, multiplier);
    }

    public void SetQuestionInputBlocked(bool isBlocked)
    {
        isQuestionInputBlocked = isBlocked;
    }

    private void DisableLocalComponents()
    {
        if (localPlayerCamera != null)
        {
            localPlayerCamera.gameObject.SetActive(false);
        }
    }

    private void CreateNameTag()
    {
        GameObject nameTagObject = new GameObject("PlayerNameTag");
        nameTagObject.transform.SetParent(transform, false);
        nameTagTransform = nameTagObject.transform;
        nameTagTransform.localPosition = GetNameTagLocalPosition();

        nameTagText = nameTagObject.AddComponent<TextMeshPro>();
        nameTagText.text = GetPlayerDisplayName();
        nameTagText.fontSize = NameTagFontSize;
        nameTagText.alignment = TextAlignmentOptions.Center;
        nameTagText.color = Color.white;
        nameTagText.outlineWidth = 0.2f;
        nameTagText.enableWordWrapping = false;
        nameTagText.raycastTarget = false;

        if (photonView.IsMine)
        {
            nameTagObject.SetActive(false);
        }
    }

    private void UpdateNameTag()
    {
        if (nameTagTransform == null || !nameTagTransform.gameObject.activeSelf)
        {
            return;
        }

        nameTagTransform.localPosition = GetNameTagLocalPosition();

        string displayName = GetPlayerDisplayName();

        if (nameTagText != null && nameTagText.text != displayName)
        {
            nameTagText.text = displayName;
        }

        Camera viewerCamera = GetViewerCamera();

        if (viewerCamera == null)
        {
            return;
        }

        Vector3 directionToCamera =
            viewerCamera.transform.position -
            nameTagTransform.position;

        if (directionToCamera.sqrMagnitude <= Mathf.Epsilon)
        {
            return;
        }

        nameTagTransform.rotation = Quaternion.LookRotation(directionToCamera.normalized);
    }

    private Vector3 GetNameTagLocalPosition()
    {
        float verticalPosition =
            characterController.center.y +
            (characterController.height * 0.5f) +
            NameTagVerticalOffset;

        return Vector3.up * verticalPosition;
    }

    private string GetPlayerDisplayName()
    {
        if (photonView.Owner != null && !string.IsNullOrWhiteSpace(photonView.Owner.NickName))
        {
            return photonView.Owner.NickName;
        }

        return "Miner";
    }

    private static Camera GetViewerCamera()
    {
        if (cachedViewerCamera != null && cachedViewerCamera.isActiveAndEnabled)
        {
            return cachedViewerCamera;
        }

        cachedViewerCamera = FindFirstObjectByType<Camera>();
        return cachedViewerCamera;
    }

    private static float NormalizeAngle(float angle)
    {
        if (angle > 180f)
        {
            angle -= 360f;
        }

        return angle;
    }
}