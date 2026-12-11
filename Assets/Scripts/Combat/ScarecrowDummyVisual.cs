using System.Text;
using UnityEngine;
using MageArena.Magic;

namespace MageArena.Combat
{
    public class ScarecrowDummyVisual : MonoBehaviour
    {
        [SerializeField] private CombatTarget target;
        [SerializeField] private Transform visualRoot;
        [SerializeField] private TextMesh statusLabel;
        [SerializeField] private Renderer statusOrbRenderer;

        private float _wobbleTimer;
        private Quaternion _baseRot;

        private void Awake()
        {
            if (target == null) target = GetComponent<CombatTarget>();
            if (visualRoot == null) visualRoot = transform;
            _baseRot = visualRoot.localRotation;

            if (target != null)
            {
                target.OnDamagePopup += HandleHit;
            }
        }

        private void OnDestroy()
        {
            if (target != null)
            {
                target.OnDamagePopup -= HandleHit;
            }
        }

        private void HandleHit(DamagePopupInfo info, Vector3 pos)
        {
            _wobbleTimer = 0.25f;
        }

        private void Update()
        {
            if (_wobbleTimer > 0f)
            {
                _wobbleTimer -= Time.deltaTime;
                float angle = Mathf.Sin(_wobbleTimer * 48f) * 10f * (_wobbleTimer / 0.25f);
                visualRoot.localRotation = _baseRot * Quaternion.Euler(angle, 0f, angle * 0.5f);
            }
            else
            {
                visualRoot.localRotation = Quaternion.Lerp(visualRoot.localRotation, _baseRot, 12f * Time.deltaTime);
            }

            if (statusLabel != null && Camera.main != null)
            {
                statusLabel.transform.rotation = Quaternion.LookRotation(statusLabel.transform.position - Camera.main.transform.position);
            }

            UpdateStatusReadout();
        }

        private void UpdateStatusReadout()
        {
            if (target == null || target.Model == null) return;
            var m = target.Model;
            var cfg = target.MatrixConfig;

            var sb = new StringBuilder();
            Color orbColor = new Color(0.5f, 0.5f, 0.5f);

            if (m.PrimaryStatus != PrimaryStatusType.None)
            {
                switch (m.PrimaryStatus)
                {
                    case PrimaryStatusType.Wet:
                        sb.Append($"МОКРЫЙ ({m.PrimaryTimer:0.0}с)");
                        orbColor = cfg != null ? cfg.waterColor : Color.cyan;
                        break;
                    case PrimaryStatusType.Burning:
                        sb.Append($"ГОРЕНИЕ {m.BurnDps:0}/с ({m.PrimaryTimer:0.0}с)");
                        orbColor = cfg != null ? cfg.flameColor : Color.red;
                        break;
                    case PrimaryStatusType.Electrified:
                        sb.Append($"ЭЛЕКТРИЗОВАН ({m.PrimaryTimer:0.0}с)");
                        orbColor = cfg != null ? cfg.stormColor : Color.magenta;
                        break;
                }
            }

            if (m.HasScald)
            {
                if (sb.Length > 0) sb.Append("\n");
                sb.Append($"ОЖОГ {m.ScaldDps:0}/с ({m.ScaldTimer:0.0}с)");
                orbColor = new Color(1f, 0.55f, 0.2f);
            }

            if (m.IsStunned)
            {
                if (sb.Length > 0) sb.Append("\n");
                sb.Append($"ОГЛУШЁН ({m.StunTimer:0.0}с)");
            }

            if (m.ExternalSlowTimer > 0f)
            {
                if (sb.Length > 0) sb.Append("\n");
                sb.Append($"ЗАМЕДЛЕН -{(m.GetMaxSlowPercent(cfg) * 100f):0}%");
            }

            if (statusLabel != null)
            {
                statusLabel.text = sb.Length > 0 ? sb.ToString() : "МАНЕКЕН (БЕССМЕРТНЫЙ)";
                statusLabel.color = sb.Length > 0 ? orbColor : Color.white;
            }

            if (statusOrbRenderer != null)
            {
                statusOrbRenderer.sharedMaterial = SpellVfxHelper.GetColorMaterial(orbColor, sb.Length > 0);
            }
        }
    }
}
