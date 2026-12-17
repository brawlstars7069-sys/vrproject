using UnityEngine;
using UnityEngine.UI;
using MageArena.Movement;

namespace MageArena.UI
{
    /// <summary>
    /// Legacy movement HUD kept only as a clean stub so existing scene references don't break;
    /// movement state, speed, and control hints are intentionally hidden for an immersive Dark Fantasy HUD.
    /// </summary>
    public class MovementHudUI : MonoBehaviour
    {
        [Header("Target")]
        [SerializeField] private MageMovementController playerMovement;

        [Header("UI References")]
        [SerializeField] private Text stateText;
        [SerializeField] private Text speedText;
        [SerializeField] private Text mantlePromptText;
        [SerializeField] private Image slideCooldownFill;

        private void Awake()
        {
            var sp = transform.Find("StatusPanel");
            if (sp != null) sp.gameObject.SetActive(false);
            var hp = transform.Find("ControlsHintPanel");
            if (hp != null) hp.gameObject.SetActive(false);
            if (stateText != null) stateText.gameObject.SetActive(false);
            if (speedText != null) speedText.gameObject.SetActive(false);
            if (mantlePromptText != null) mantlePromptText.gameObject.SetActive(false);
            if (slideCooldownFill != null) slideCooldownFill.gameObject.SetActive(false);
            enabled = false;
        }
    }
}
