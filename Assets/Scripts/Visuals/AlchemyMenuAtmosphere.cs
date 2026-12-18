using UnityEngine;

namespace MageArena.Visuals
{
    /// <summary>
    /// Subtle, living dark-fantasy flicker for candles, lanterns, and potion glow lights
    /// in the Alchemy Main Menu scene.
    /// </summary>
    public class AlchemyMenuLightFlicker : MonoBehaviour
    {
        [SerializeField] private Light targetLight;
        [SerializeField] private float baseIntensity = 3.5f;
        [SerializeField] private float flickerAmplitude = 0.35f;
        [SerializeField] private float flickerSpeed = 4.2f;
        [SerializeField] private float phaseOffset;

        public void Configure(Light lightComp, float intensity, float amplitude, float speed, float phase)
        {
            targetLight = lightComp;
            baseIntensity = intensity;
            flickerAmplitude = amplitude;
            flickerSpeed = speed;
            phaseOffset = phase;
        }

        private void Reset()
        {
            targetLight = GetComponent<Light>();
            if (targetLight != null) baseIntensity = targetLight.intensity;
        }

        private void Update()
        {
            if (targetLight == null) return;
            float t = Time.time * flickerSpeed + phaseOffset;
            float n = (Mathf.PerlinNoise(t, phaseOffset * 0.37f) - 0.5f) * 2f;
            float gentleWave = Mathf.Sin(t * 0.65f) * 0.35f;
            targetLight.intensity = Mathf.Max(0.2f, baseIntensity + (n * 0.75f + gentleWave * 0.25f) * flickerAmplitude);
        }
    }
}
