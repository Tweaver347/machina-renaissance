using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Machina.Game
{
    /// <summary>
    /// Moves between the main menu and the training duel. Everything in this prototype is built
    /// at runtime, so a "screen change" clears every root object in the active scene, waits one
    /// frame for the destroys to finish, then builds the next screen. No scenes need to be in
    /// Build Settings.
    /// </summary>
    public static class GameFlow
    {
        public static void ToMainMenu() => Switch(() => new GameObject("Machina Main Menu").AddComponent<MainMenu>());
        public static void ToTraining() => Switch(() => new GameObject("Machina Duel").AddComponent<DuelDirector>());

        static void Switch(Action build)
        {
            Time.timeScale = 1f;
            foreach (var go in SceneManager.GetActiveScene().GetRootGameObjects())
                UnityEngine.Object.Destroy(go);
            new GameObject("Screen Change").AddComponent<ScreenChange>().Build = build;
        }

        sealed class ScreenChange : MonoBehaviour
        {
            public Action Build;

            IEnumerator Start()
            {
                yield return null; // let last screen's objects (camera, sun, arena) finish being destroyed
                Build?.Invoke();
                Destroy(gameObject);
            }
        }
    }
}
