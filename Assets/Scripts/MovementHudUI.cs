using UnityEngine;
using UnityEngine.UI;
using MageArena.Movement;

namespace MageArena.UI
{
    public class MovementHudUI : MonoBehaviour
    {
        [Header("Target")]
        [SerializeField] private MageMovementController playerMovement;

        [Header("UI References")]
        [SerializeField] private Text stateText;
        [SerializeField] private Text speedText;
        [SerializeField] private Text mantlePromptText;
        [SerializeField] private Image slideCooldownFill;

        private void Start()
        {
            if (playerMovement == null)
            {
                playerMovement = FindAnyObjectByType<MageMovementController>();
            }
        }

        private void Update()
        {
            if (playerMovement == null) return;

            MovementState state = playerMovement.CurrentState;

            if (stateText != null)
            {
                stateText.text = state.ToString().ToUpperInvariant();
                stateText.color = GetStateColor(state);
            }

            if (speedText != null)
            {
                speedText.text = $"{playerMovement.HorizontalSpeed:0.0} m/s";
            }

            if (slideCooldownFill != null)
            {
                float fill = playerMovement.SlideCooldownNormalized;
                slideCooldownFill.fillAmount = fill;
                slideCooldownFill.rectTransform.anchorMax = new Vector2(fill, 1f);
            }

            if (mantlePromptText != null)
            {
                mantlePromptText.gameObject.SetActive(playerMovement.CanMantle);
            }
        }

        private static Color GetStateColor(MovementState state)
        {
            switch (state)
            {
                case MovementState.Sprint: return new Color(0.35f, 0.85f, 1f);
                case MovementState.Slide: return new Color(1f, 0.65f, 0.2f);
                case MovementState.Mantle: return new Color(0.45f, 1f, 0.55f);
                case MovementState.Air: return new Color(0.8f, 0.7f, 1f);
                case MovementState.Crouch: return new Color(0.95f, 0.9f, 0.45f);
                default: return Color.white;
            }
        }
    }
}
