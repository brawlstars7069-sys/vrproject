using Unity.Netcode;
using UnityEngine;

namespace MageArena.Multiplayer
{
    /// <summary>
    /// Placed on the single-player Player in NordicFortressScene: automatically disables it
    /// when entering the scene in a multiplayer session so NetworkMagePlayer instances take over cleanly.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class SinglePlayerFallbackGuard : MonoBehaviour
    {
        private void Awake()
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                gameObject.SetActive(false);
            }
        }
    }
}
