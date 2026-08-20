using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DefaultExecutionOrder(-200)]
public sealed class MobileScreenPresentation : MonoBehaviour
{
    private const float ReferenceAspectRatio = 16f / 9f;

    private int lastScreenWidth = -1;
    private int lastScreenHeight = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void CreateForMobileDevices()
    {
        if (!MobileGameplayControls.ShouldShowForCurrentDevice())
        {
            return;
        }

        GameObject presentationObject = new GameObject(nameof(MobileScreenPresentation));
        DontDestroyOnLoad(presentationObject);
        presentationObject.AddComponent<MobileScreenPresentation>();
    }

    public static float GetResponsiveMatchWidthOrHeight()
    {
        if (Screen.width <= 0 || Screen.height <= 0)
        {
            return 1f;
        }

        float screenAspectRatio = (float)Screen.width / Screen.height;
        return screenAspectRatio >= ReferenceAspectRatio ? 1f : 0f;
    }

    private void Awake()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        RefreshCanvasScalers();
    }

    private void Update()
    {
        if (Screen.width == lastScreenWidth && Screen.height == lastScreenHeight)
        {
            return;
        }

        RefreshCanvasScalers();
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode loadSceneMode)
    {
        lastScreenWidth = -1;
        lastScreenHeight = -1;
        RefreshCanvasScalers();
    }

    private void RefreshCanvasScalers()
    {
        lastScreenWidth = Screen.width;
        lastScreenHeight = Screen.height;
        float matchWidthOrHeight = GetResponsiveMatchWidthOrHeight();

        foreach (CanvasScaler canvasScaler in FindObjectsByType<CanvasScaler>(
                     FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            Canvas canvas = canvasScaler.GetComponent<Canvas>();

            if (canvas == null || canvas.renderMode == RenderMode.WorldSpace ||
                canvasScaler.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize)
            {
                continue;
            }

            canvasScaler.matchWidthOrHeight = matchWidthOrHeight;
        }

        Canvas.ForceUpdateCanvases();
    }
}