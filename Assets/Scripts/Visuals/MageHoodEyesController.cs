using UnityEngine;

namespace MageArena.Visuals
{
    /// <summary>
    /// Drives the iconic pitch-black hooded void and glowing eyes with horizontal anamorphic
    /// light flare (Crimson-Red for default/Red team, Ice-Cyan for Blue team).
    /// Attached to the Mage root; automatically follows the Head bone and hides cleanly in 1P view.
    /// </summary>
    public class MageHoodEyesController : MonoBehaviour
    {
        [Header("Eye & Flare References")]
        [SerializeField] private Renderer voidMaskRenderer;
        [SerializeField] private Renderer shadowVeilRenderer;
        [SerializeField] private Renderer leftEyeCore;
        [SerializeField] private Renderer rightEyeCore;
        [SerializeField] private Renderer whiteCoreQuadRenderer;
        [SerializeField] private Renderer flareQuadRenderer;
        [SerializeField] private bool startBlueTeam;

        [Header("Subtle Living Pulse")]
        [SerializeField] private float pulseSpeed = 2.1f;
        [SerializeField] private float pulseAmount = 0.12f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private MaterialPropertyBlock _flareMpb;
        private MaterialPropertyBlock _coreMpb;
        private bool _isBlue;
        private bool _isVisible = true;
        private float _phase;

        private static readonly Color RedFlareHdr = new Color(2.35f, 0.14f, 0.10f, 0.88f);
        private static readonly Color BlueFlareHdr = new Color(0.14f, 2.25f, 2.10f, 0.88f);
        private static readonly Color RedCoreHdr = new Color(3.45f, 2.55f, 2.40f, 0.94f);
        private static readonly Color BlueCoreHdr = new Color(2.40f, 3.40f, 3.30f, 0.94f);

        public void AssignRenderers(
            Renderer voidMask, Renderer shadowVeil,
            Renderer leftCore, Renderer rightCore,
            Renderer whiteCoreQuad, Renderer flareQuad)
        {
            voidMaskRenderer = voidMask;
            shadowVeilRenderer = shadowVeil;
            leftEyeCore = leftCore;
            rightEyeCore = rightCore;
            whiteCoreQuadRenderer = whiteCoreQuad;
            flareQuadRenderer = flareQuad;
        }

        private void Awake()
        {
            _flareMpb = new MaterialPropertyBlock();
            _coreMpb = new MaterialPropertyBlock();
            _phase = Random.Range(0f, 6.28f);
            _isBlue = startBlueTeam;
            ApplyColors(1f);
        }

        public void SetBlueTeam(bool isBlue)
        {
            _isBlue = isBlue;
            if (_flareMpb == null) _flareMpb = new MaterialPropertyBlock();
            if (_coreMpb == null) _coreMpb = new MaterialPropertyBlock();
            ApplyColors(1f);
        }

        public void SetVisible(bool visible)
        {
            _isVisible = visible;
            if (voidMaskRenderer != null) voidMaskRenderer.enabled = visible;
            if (shadowVeilRenderer != null) shadowVeilRenderer.enabled = visible;
            if (leftEyeCore != null) leftEyeCore.enabled = visible;
            if (rightEyeCore != null) rightEyeCore.enabled = visible;
            if (whiteCoreQuadRenderer != null) whiteCoreQuadRenderer.enabled = visible;
            if (flareQuadRenderer != null) flareQuadRenderer.enabled = visible;
        }

        private void Update()
        {
            if (!_isVisible) return;
            float t = Time.time * pulseSpeed + _phase;
            float pulse = 1f + Mathf.Sin(t) * pulseAmount + Mathf.Sin(t * 2.7f) * (pulseAmount * 0.35f);
            ApplyColors(pulse);
        }

        public void ApplyColors(float intensityMult)
        {
            if (_flareMpb == null) _flareMpb = new MaterialPropertyBlock();
            if (_coreMpb == null) _coreMpb = new MaterialPropertyBlock();

            Color baseFlare = _isBlue ? BlueFlareHdr : RedFlareHdr;
            Color flare = baseFlare * intensityMult;
            flare.a = baseFlare.a;

            Color baseCore = _isBlue ? BlueCoreHdr : RedCoreHdr;
            Color core = baseCore * intensityMult;
            core.a = baseCore.a;

            if (flareQuadRenderer != null)
            {
                flareQuadRenderer.GetPropertyBlock(_flareMpb);
                _flareMpb.SetColor(BaseColorId, flare);
                _flareMpb.SetColor(ColorId, flare);
                flareQuadRenderer.SetPropertyBlock(_flareMpb);
            }
            if (whiteCoreQuadRenderer != null)
            {
                whiteCoreQuadRenderer.GetPropertyBlock(_coreMpb);
                _coreMpb.SetColor(BaseColorId, core);
                _coreMpb.SetColor(ColorId, core);
                whiteCoreQuadRenderer.SetPropertyBlock(_coreMpb);
            }
            if (leftEyeCore != null)
            {
                leftEyeCore.GetPropertyBlock(_coreMpb);
                _coreMpb.SetColor(BaseColorId, core);
                _coreMpb.SetColor(ColorId, core);
                leftEyeCore.SetPropertyBlock(_coreMpb);
            }
            if (rightEyeCore != null)
            {
                rightEyeCore.GetPropertyBlock(_coreMpb);
                _coreMpb.SetColor(BaseColorId, core);
                _coreMpb.SetColor(ColorId, core);
                rightEyeCore.SetPropertyBlock(_coreMpb);
            }
        }
    }
}
