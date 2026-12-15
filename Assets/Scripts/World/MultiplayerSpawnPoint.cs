using UnityEngine;

namespace MageArena.World
{
    /// <summary>
    /// Marks a balanced multiplayer spawn position (1..6) facing the central citadel.
    /// Ready to be consumed directly by future networking (Netcode / Mirror / FishNet).
    /// </summary>
    public class MultiplayerSpawnPoint : MonoBehaviour
    {
        [Range(1, 6)]
        [SerializeField] private int spawnIndex = 1;
        [SerializeField] private string zoneLabel = "North-East Village";
        [Tooltip("0 = Any / FFA, 1 = Red Team, 2 = Blue Team")]
        [SerializeField] private int teamId = 0;

        public int SpawnIndex => spawnIndex;
        public string ZoneLabel => zoneLabel;
        public int TeamId => teamId;

        public void Configure(int index, string label, int team = 0)
        {
            spawnIndex = Mathf.Clamp(index, 1, 6);
            zoneLabel = label;
            teamId = Mathf.Clamp(team, 0, 2);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.25f, 0.90f, 1.0f, 0.85f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.9f, 0.5f);
            Gizmos.DrawLine(transform.position + Vector3.up * 1.1f, transform.position + Vector3.up * 1.1f + transform.forward * 2.0f);
        }
    }
}
