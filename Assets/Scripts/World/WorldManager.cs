using UnityEngine;
using UnityEngine.SceneManagement;

public class WorldManager : MonoBehaviour
{
    [SerializeField] private string loginSceneName = "Login";

    private void Awake()
    {
        Application.runInBackground = true;
    }

    private void OnEnable()
    {
        Client.TCP.OnDisconnect += OnDisconnected;
    }

    private void OnDisable()
    {
        Client.TCP.OnDisconnect -= OnDisconnected;
    }

    private void Start()
    {
        if (!GameSession.IsLoggedIn)
        {
            SceneManager.LoadScene(loginSceneName);
        }
    }

    private void OnDisconnected()
    {
        GameSession.Clear();
        SceneManager.LoadScene(loginSceneName);
    }
}
