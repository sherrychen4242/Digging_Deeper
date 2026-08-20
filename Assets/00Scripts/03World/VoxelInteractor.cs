using Photon.Pun;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(NetworkPlayerController))]
[RequireComponent(typeof(PhotonView))]
public sealed class VoxelInteractor : MonoBehaviourPun
{
    private const float EarthDebrisAimDistance = 100f;

    [SerializeField] private float maximumTargetDistance = 5f;
    [SerializeField] private LayerMask targetLayers = ~0;

    private NetworkPlayerController playerController;
    private PlayerStats playerStats;
    private VoxelSelectionOutline selectionOutline;
    private Vector3Int targetedVoxel;
    private bool hasTarget;
    private float gardenTargetDistanceMultiplier = 1f;
    private bool isQuestionInputBlocked;

    private void Awake()
    {
        playerController = GetComponent<NetworkPlayerController>();
        playerStats = GetComponent<PlayerStats>();
    }

    private void Start()
    {
        if (!photonView.IsMine)
        {
            return;
        }

        selectionOutline = new VoxelSelectionOutline();
    }

    private void Update()
    {
        if (!photonView.IsMine || playerController.LocalPlayerCamera == null)
        {
            return;
        }

        if (playerStats == null)
        {
            playerStats = GetComponent<PlayerStats>();
        }

        ProceduralVoxelWorld world = ProceduralVoxelWorld.Instance;

        if (Time.timeScale <= Mathf.Epsilon)
        {
            SetTarget(false, default, default, world);
            return;
        }

        if (playerStats != null && !playerStats.IsAlive)
        {
            SetTarget(false, default, default, world);
            return;
        }

        if (isQuestionInputBlocked)
        {
            SetTarget(false, default, default, world);
            return;
        }

        if (world == null || !world.IsGenerated)
        {
            SetTarget(false, default, default, world);
            return;
        }

        if (GamepadUiCursor.IsUiCursorActive)
        {
            SetTarget(false, default, default, world);
            return;
        }

        Ray ray = playerController.LocalPlayerCamera.ViewportPointToRay(
            new Vector3(0.5f, 0.5f, 0f));

        Vector3Int voxelPosition = default;
        Vector3 highlightPosition = default;
        bool hitVoxel = Physics.Raycast(
            ray,
            out RaycastHit hit,
            maximumTargetDistance * gardenTargetDistanceMultiplier,
            targetLayers,
            QueryTriggerInteraction.Ignore) &&
            world.TryGetVoxelFromHit(hit, out voxelPosition);

        if (hitVoxel)
        {
            highlightPosition = hit.collider != null
                ? hit.collider.bounds.center
                : world.GetVoxelCenter(voxelPosition);
        }

        SetTarget(hitVoxel, voxelPosition, highlightPosition, world);

        Gamepad gamepad = Gamepad.current;
        MobileGameplayControls mobileControls = playerController.MobileControls;
        bool isUsingMobileControls = mobileControls != null && mobileControls.IsActive;
        bool isPointerOverUi = IsPointerOverUi();
        bool usedMouseDig = !isUsingMobileControls && Input.GetMouseButtonDown(0);
        bool usedMouseFire = !isUsingMobileControls && Input.GetMouseButtonDown(1);
        bool usedLeftTrigger = gamepad?.leftTrigger.wasPressedThisFrame == true;
        bool usedRightTrigger = gamepad?.rightTrigger.wasPressedThisFrame == true;
        bool usedMobileDig = mobileControls?.DigPressedThisFrame == true;
        bool usedMobileFire = mobileControls?.FirePressedThisFrame == true;

        if (usedMouseDig || usedMouseFire)
        {
            playerController.NotifyKeyboardMouseInput();
        }

        if (usedLeftTrigger || usedRightTrigger)
        {
            playerController.NotifyGamepadInput();
        }

        if ((usedMouseFire || usedMobileFire || usedRightTrigger) &&
            (usedMobileFire || !isPointerOverUi))
        {
            Transform launchPoint = playerController.EarthDebrisLaunchPoint;
            Vector3 earthDebrisOrigin = launchPoint != null ? launchPoint.position : ray.origin;
            Vector3 aimPoint = usedRightTrigger &&
                playerController.TryGetLockedTargetAimPoint(out Vector3 lockedAimPoint)
                ? lockedAimPoint
                : GetEarthDebrisAimPoint(ray);
            Vector3 earthDebrisDirection = aimPoint - earthDebrisOrigin;

            world.RequestFireEarthDebris(
                earthDebrisOrigin,
                earthDebrisDirection.sqrMagnitude > Mathf.Epsilon
                    ? earthDebrisDirection.normalized
                    : ray.direction);
        }

        if (!hasTarget ||
            (!usedMouseDig && !usedLeftTrigger && !usedMobileDig) ||
            (!usedMobileDig && isPointerOverUi))
        {
            return;
        }

        world.RequestDestroyVoxel(targetedVoxel);
    }

    public void SetGardenTargetDistanceMultiplier(float multiplier)
    {
        gardenTargetDistanceMultiplier = Mathf.Max(0f, multiplier);
    }

    public void SetQuestionInputBlocked(bool isBlocked)
    {
        isQuestionInputBlocked = isBlocked;
    }

    private void SetTarget(bool canTarget, Vector3Int voxelPosition, Vector3 highlightPosition, ProceduralVoxelWorld world)
    {
        hasTarget = canTarget;

        if (selectionOutline == null)
        {
            return;
        }

        selectionOutline.SetVisible(canTarget);

        if (!canTarget)
        {
            return;
        }

        targetedVoxel = voxelPosition;
        selectionOutline.SetPosition(highlightPosition);
    }

    private static bool IsPointerOverUi()
    {
        return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }

    private Vector3 GetEarthDebrisAimPoint(Ray centerAimRay)
    {
        RaycastHit[] hits = Physics.RaycastAll(
            centerAimRay,
            EarthDebrisAimDistance,
            targetLayers,
            QueryTriggerInteraction.Ignore);
        float closestDistance = float.PositiveInfinity;
        Vector3 aimPoint = default;

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null ||
                hit.collider.GetComponentInParent<NetworkPlayerController>() == playerController ||
                hit.distance >= closestDistance)
            {
                continue;
            }

            closestDistance = hit.distance;
            aimPoint = hit.point;
        }

        return closestDistance < float.PositiveInfinity
            ? aimPoint
            : centerAimRay.GetPoint(EarthDebrisAimDistance);
    }

    private void OnDestroy()
    {
        selectionOutline?.Dispose();
    }
}

public sealed class VoxelSelectionOutline
{
    private static readonly Vector3[] Corners =
    {
        new Vector3(-0.51f, -0.51f, -0.51f),
        new Vector3(0.51f, -0.51f, -0.51f),
        new Vector3(0.51f, 0.51f, -0.51f),
        new Vector3(-0.51f, 0.51f, -0.51f),
        new Vector3(-0.51f, -0.51f, 0.51f),
        new Vector3(0.51f, -0.51f, 0.51f),
        new Vector3(0.51f, 0.51f, 0.51f),
        new Vector3(-0.51f, 0.51f, 0.51f)
    };

    private static readonly int[,] Edges =
    {
        { 0, 1 }, { 1, 2 }, { 2, 3 }, { 3, 0 },
        { 4, 5 }, { 5, 6 }, { 6, 7 }, { 7, 4 },
        { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 }
    };

    private readonly GameObject outlineObject;
    private readonly Material outlineMaterial;

    public VoxelSelectionOutline()
    {
        outlineObject = new GameObject("VoxelSelectionOutline");
        outlineMaterial = CreateOutlineMaterial();

        for (int edgeIndex = 0; edgeIndex < Edges.GetLength(0); edgeIndex++)
        {
            GameObject edgeObject = new GameObject($"Edge_{edgeIndex}");
            edgeObject.transform.SetParent(outlineObject.transform, false);

            LineRenderer lineRenderer = edgeObject.AddComponent<LineRenderer>();
            lineRenderer.material = outlineMaterial;
            lineRenderer.useWorldSpace = false;
            lineRenderer.positionCount = 2;
            lineRenderer.startWidth = 0.025f;
            lineRenderer.endWidth = 0.025f;
            lineRenderer.startColor = new Color(1f, 0.88f, 0.05f);
            lineRenderer.endColor = new Color(1f, 0.88f, 0.05f);
            lineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lineRenderer.receiveShadows = false;
            lineRenderer.SetPosition(0, Corners[Edges[edgeIndex, 0]]);
            lineRenderer.SetPosition(1, Corners[Edges[edgeIndex, 1]]);
        }

        SetVisible(false);
    }

    public void SetPosition(Vector3 position)
    {
        outlineObject.transform.position = position;
    }

    public void SetVisible(bool isVisible)
    {
        outlineObject.SetActive(isVisible);
    }

    public void Dispose()
    {
        if (outlineObject != null)
        {
            Object.Destroy(outlineObject);
        }

        if (outlineMaterial != null)
        {
            Object.Destroy(outlineMaterial);
        }
    }

    private static Material CreateOutlineMaterial()
    {
        Shader shader = Shader.Find("Sprites/Default");

        if (shader == null)
        {
            shader = Shader.Find("Universal Render Pipeline/Unlit");
        }

        return new Material(shader);
    }
}