using UnityEngine;

namespace Machina.Game
{
    /// <summary>
    /// Lets the prototype run from any scene, including a brand-new empty one: if the scene has
    /// neither a <see cref="DuelDirector"/> nor a <see cref="MainMenu"/>, the main menu is built.
    /// Drop a DuelDirector into a scene to skip straight to training while iterating on combat.
    /// </summary>
    public static class GameBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Object.FindAnyObjectByType<DuelDirector>() != null) return;
            if (Object.FindAnyObjectByType<MainMenu>() != null) return;
            new GameObject("Machina Main Menu").AddComponent<MainMenu>();
        }
    }
}
