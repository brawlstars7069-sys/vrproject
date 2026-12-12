using UnityEngine;

namespace MageArena.World
{
    /// <summary>
    /// Subtle organic warm firelight flicker for fortress braziers and wall torches.
    /// </summary>
    [RequireComponent(typeof(Light))]
    public class TorchFlameFlicker : MonoBehaviour
    {
        [SerializeField] private float baseIntensity = 4.2f;
        [SerializeField] private float intensityVariance = 0.65f;
        [SerializeField] private float flickerSpeed = 6.5f;

        private Light _light;
        private float _seed;

        private void Awake()
        {
            _light = GetComponent<Light>();
            _seed = Random.Range(0f, 100f);
        }

        private void Update()
        {
            if (_light == null) return;
            float n = Mathf.PerlinNoise(_seed, Time.time * flickerSpeed);
            float n2 = Mathf.PerlinNoise(_seed + 31.7f, Time.time * flickerSpeed * 2.1f);
            float wave = (n * 0.68f + n2 * 0.32f) * 2f - 1f;
            _light.intensity = Mathf.Max(0.2f, baseIntensity + wave * intensityVariance);
        }
    }
}
