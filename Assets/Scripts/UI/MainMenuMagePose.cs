using UnityEngine;

namespace MageArena.UI
{
    /// <summary>
    /// Keeps the Mage showcase character in an evocative battle-ready spellcasting pose on the Main Menu,
    /// with a gentle floating arcane orb hovering near the right hand and subtle pulsing point light.
    /// </summary>
    public class MainMenuMagePose : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private Transform arcaneOrb;
        [SerializeField] private Light arcaneLight;
        [SerializeField] private float orbBaseIntensity = 1.9f;

        private Vector3 _orbBaseLocalPos;
        private Light _torchLight;
        private float _torchBaseIntensity;

        private void Awake()
        {
            if (animator == null) animator = GetComponent<Animator>();
            if (arcaneOrb != null) _orbBaseLocalPos = arcaneOrb.localPosition;

            var torchGo = GameObject.Find("MenuTorchLight");
            if (torchGo != null)
            {
                _torchLight = torchGo.GetComponent<Light>();
                if (_torchLight != null) _torchBaseIntensity = _torchLight.intensity;
            }

            ApplyHeroPose();
        }

        private void Start()
        {
            ApplyHeroPose();
        }

        private void ApplyHeroPose()
        {
            if (animator == null || animator.runtimeAnimatorController == null) return;
            animator.enabled = true;
            animator.SetFloat("Speed", 0f);
            animator.SetBool("IsGrounded", true);
            animator.SetBool("IsCrouching", false);
            animator.SetBool("IsSliding", false);
            animator.SetBool("IsMantling", false);
            animator.SetBool("IsStunned", false);
            animator.SetBool("IsChanneling", true);
            if (animator.layerCount > 1)
            {
                animator.Play("CastChannel", 1, 0.25f);
            }
        }

        private void Update()
        {
            float t = Time.time;

            if (arcaneOrb != null)
            {
                float bob = Mathf.Sin(t * 2.1f) * 0.04f;
                arcaneOrb.localPosition = _orbBaseLocalPos + new Vector3(0f, bob, 0f);
                arcaneOrb.Rotate(new Vector3(0f, 32f, 0f) * Time.deltaTime, Space.Self);
            }

            if (arcaneLight != null)
            {
                arcaneLight.intensity = orbBaseIntensity + Mathf.Sin(t * 3.2f) * 0.45f;
            }

            if (_torchLight != null)
            {
                float flicker = Mathf.PerlinNoise(t * 7.5f, 1.3f) * 0.65f + Mathf.Sin(t * 14f) * 0.12f;
                _torchLight.intensity = _torchBaseIntensity + flicker;
            }
        }
    }
}
