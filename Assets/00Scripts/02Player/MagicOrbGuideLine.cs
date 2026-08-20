using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class MagicOrbGuideLine : MonoBehaviour
{
    private const float StartHeightOffset = 0.3f;
    private const float EndHeightOffset = 0.3f;
    private const float DashLength = 0.42f;
    private const float DashGap = 0.28f;
    private const float DashWidth = 0.045f;
    private const int MaximumDashCount = 64;

    private readonly List<LineRenderer> dashes = new List<LineRenderer>(MaximumDashCount);

    private GameObject guideRoot;
    private Material guideMaterial;

    private void Awake()
    {
        CreateGuide();
    }

    private void LateUpdate()
    {
        ProceduralVoxelWorld world = ProceduralVoxelWorld.Instance;

        if (world == null || !world.TryGetMagicOrbGuidePosition(out Vector3 orbPosition))
        {
            SetVisibleDashCount(0);
            return;
        }

        Vector3 start = transform.position + (Vector3.up * StartHeightOffset);
        Vector3 end = orbPosition + (Vector3.up * EndHeightOffset);
        Vector3 direction = end - start;
        float distance = direction.magnitude;

        if (distance <= Mathf.Epsilon)
        {
            SetVisibleDashCount(0);
            return;
        }

        Vector3 normalizedDirection = direction / distance;
        float dashStride = DashLength + DashGap;
        int dashCount = Mathf.Clamp(
            Mathf.CeilToInt(distance / dashStride),
            1,
            MaximumDashCount);
        float actualStride = distance / dashCount;
        float actualDashLength = Mathf.Min(DashLength, actualStride * 0.65f);

        EnsureDashCount(dashCount);

        for (int dashIndex = 0; dashIndex < dashCount; dashIndex++)
        {
            float dashStartDistance = dashIndex * actualStride;
            LineRenderer dash = dashes[dashIndex];
            dash.gameObject.SetActive(true);
            dash.SetPosition(0, start + (normalizedDirection * dashStartDistance));
            dash.SetPosition(
                1,
                start + (normalizedDirection * Mathf.Min(distance, dashStartDistance + actualDashLength)));
        }

        SetVisibleDashCount(dashCount);
    }

    private void OnDestroy()
    {
        if (guideRoot != null)
        {
            Destroy(guideRoot);
        }

        if (guideMaterial != null)
        {
            Destroy(guideMaterial);
        }
    }

    private void CreateGuide()
    {
        guideRoot = new GameObject("Magic Orb Guide Line");
        guideMaterial = CreateGuideMaterial();
    }

    private void EnsureDashCount(int requiredDashCount)
    {
        while (dashes.Count < requiredDashCount)
        {
            GameObject dashObject = new GameObject($"Guide Dash {dashes.Count + 1}");
            dashObject.transform.SetParent(guideRoot.transform, false);

            LineRenderer dash = dashObject.AddComponent<LineRenderer>();
            dash.material = guideMaterial;
            dash.useWorldSpace = true;
            dash.positionCount = 2;
            dash.startWidth = DashWidth;
            dash.endWidth = DashWidth;
            dash.startColor = new Color(1f, 0.85f, 0.05f, 0.55f);
            dash.endColor = new Color(1f, 0.85f, 0.05f, 0.55f);
            dash.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            dash.receiveShadows = false;
            dashes.Add(dash);
        }
    }

    private void SetVisibleDashCount(int visibleDashCount)
    {
        for (int dashIndex = 0; dashIndex < dashes.Count; dashIndex++)
        {
            bool shouldBeVisible = dashIndex < visibleDashCount;

            if (dashes[dashIndex].gameObject.activeSelf != shouldBeVisible)
            {
                dashes[dashIndex].gameObject.SetActive(shouldBeVisible);
            }
        }
    }

    private static Material CreateGuideMaterial()
    {
        Shader shader = Shader.Find("Hidden/Internal-Colored");

        if (shader == null)
        {
            shader = Shader.Find("Sprites/Default");
        }

        Material material = new Material(shader);

        if (shader.name == "Hidden/Internal-Colored")
        {
            material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            material.SetInt("_ZWrite", 0);
            material.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Overlay;
        }

        return material;
    }
}