using UnityEngine;

public class GameManager : MonoBehaviour
{
    private static GameManager instance;
    public static GameManager Instance
    {
        get
        {
            if (instance == null) instance = FindAnyObjectByType<GameManager>();
            return instance;
        }
        private set => instance = value;
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;

        // Ensure windowed 1280x720 and background execution for dual-instance multiplayer
        Application.runInBackground = true;
        if (!Application.isEditor && !GameSettings.HasDisplay)
        {
            Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
        }
    }
}
