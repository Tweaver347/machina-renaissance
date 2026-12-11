using UnityEngine;

namespace Machina.Game
{
    /// <summary>
    /// Lets the prototype run from any scene, including a brand-new empty one: if no
    /// <see cref="DuelDirector"/> exists when a scene loads, one is created and builds the arena.
    /// </summary>
    public static class GameBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Object.FindAnyObjectByType<DuelDirector>() != null) return;
            new GameObject("Machina Duel").AddComponent<DuelDirector>();
        }
    }
}
