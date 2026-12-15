using UnityEngine;

namespace MageArena.Multiplayer
{
    /// <summary>
    /// Pure C# CTF respawn cooldown calculator (shared by server runtime & EditMode tests):
    /// - Starts at 3s for deaths 1, 2, 3.
    /// - After the 3rd death, increases by +3s per death up to a 12s cap (4th->6s, 5th->9s, 6th+->12s).
    /// - Whenever the player's own team flag is away from base (carried or dropped), respawn is locked to 3s.
    /// </summary>
    public static class CtfRespawnCalculator
    {
        public const float BaseRespawnSeconds = 3f;
        public const float EscalationStepSeconds = 3f;
        public const float MaxRespawnSeconds = 12f;
        public const int BaseDeathThreshold = 3;

        public static float ComputeRespawnSeconds(int deathCountSinceReset, bool ownFlagAway)
        {
            if (ownFlagAway) return BaseRespawnSeconds;
            if (deathCountSinceReset <= BaseDeathThreshold) return BaseRespawnSeconds;
            float escalated = BaseRespawnSeconds + (deathCountSinceReset - BaseDeathThreshold) * EscalationStepSeconds;
            return Mathf.Min(MaxRespawnSeconds, escalated);
        }
    }
}
