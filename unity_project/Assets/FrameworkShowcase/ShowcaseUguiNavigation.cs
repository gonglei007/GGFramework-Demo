using UnityEngine;
using UnityEngine.SceneManagement;

namespace GGFramework.Demo
{
    public sealed class ShowcaseUguiNavigation : MonoBehaviour
    {
        public const string ScenePath = "Assets/FrameworkShowcase/Scenes/UguiDemo.unity";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        public static void Open() => SceneManager.LoadScene(ScenePath, LoadSceneMode.Single);
        public static void ReturnToStartup() => SceneManager.LoadScene(StartupShowcase.ScenePath, LoadSceneMode.Single);

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != ScenePath) return;
            SingletonLifetime.IsQuitting = false;
            new GameObject("Showcase return").AddComponent<ShowcaseUguiNavigation>();
        }

        private void OnGUI()
        {
            if (GUI.Button(new Rect(Screen.width - 152, 12, 140, 32), "Back to startup"))
                ReturnToStartup();
        }
    }
}
