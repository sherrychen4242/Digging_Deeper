using UnityEngine;

public abstract class Singleton<T> : MonoBehaviour where T : MonoBehaviour
{
    private static T instance;
    public static T Instance 
    { 
        get => instance;
        private set => instance = value;
    }
    
    protected virtual void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning($"Duplicate {typeof(T).Name} detected. Destroying duplicate on {gameObject.name}");
            Destroy(gameObject);
            return;
        }
        Instance = this as T;
        Debug.Log($"{typeof(T).Name} Singleton Instance set to {gameObject.name}");
    }

    protected virtual void OnDestroy()
    {
        if (Instance == this)
        {
            Debug.Log($"{typeof(T).Name} Singleton Instance cleared");
            Instance = null;
        }
    }

    protected virtual void OnApplicationQuit()
    {
        Instance = null;
        Destroy(gameObject);
    }
}

public abstract class PersistentSingleton<T>: Singleton<T> where T: MonoBehaviour
{
    protected override void Awake()
    {
        // For persistent singletons, check if instance exists BEFORE calling base
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning($"Duplicate Persistent {typeof(T).Name} found on {gameObject.name} and destroyed. The persistent instance is on {Instance.gameObject.name}");
            Destroy(gameObject);
            return;
        }
        
        // Mark as persistent BEFORE calling base.Awake to ensure it survives
        DontDestroyOnLoad(gameObject);
        Debug.Log($"DontDestroyOnLoad called on {typeof(T).Name} ({gameObject.name})");
        
        base.Awake();
    }
}
