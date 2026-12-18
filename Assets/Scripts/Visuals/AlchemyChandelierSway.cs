using UnityEngine;

namespace MageArena.Visuals
{
    /// <summary>
    /// Gentle pendulum sway for the hanging medieval chandelier.
    /// Pivots from the ceiling mount point so both the chandelier body and its child
    /// warm candle light swing smoothly left-right together in the mountain draft.
    /// </summary>
    public class AlchemyChandelierSway : MonoBehaviour
    {
        [SerializeField] private float swingAngleDeg = 4.2f;
        [SerializeField] private float swingSpeed = 0.78f;
        [SerializeField] private float secondaryPitchDeg = 0.85f;
        [SerializeField] private float secondarySpeed = 0.53f;

        private Quaternion _baseLocalRot;
        private bool _initialized;

        public void Configure(float angleDeg, float speed, float pitchDeg = 0.85f)
        {
            swingAngleDeg = angleDeg;
            swingSpeed = speed;
            secondaryPitchDeg = pitchDeg;
        }

        private void Awake()
        {
            _baseLocalRot = transform.localRotation;
            _initialized = true;
        }

        private void Update()
        {
            if (!_initialized)
            {
                _baseLocalRot = transform.localRotation;
                _initialized = true;
            }

            float t = Time.time;
            float rollZ = Mathf.Sin(t * swingSpeed) * swingAngleDeg;
            float pitchX = Mathf.Sin(t * secondarySpeed + 1.15f) * secondaryPitchDeg;
            transform.localRotation = _baseLocalRot * Quaternion.Euler(pitchX, 0f, rollZ);
        }
    }
}
