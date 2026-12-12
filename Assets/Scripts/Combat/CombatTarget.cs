using System;
using UnityEngine;
using MageArena.Magic;
using MageArena.Movement;

namespace MageArena.Combat
{
    public class CombatTarget : MonoBehaviour
    {
        [Header("Configuration")]
        [SerializeField] private ElementMatrixConfig matrixConfig;
        [SerializeField] private float maxHp = 100f;
        [SerializeField] private bool isImmortal = false;
        [SerializeField] private bool isPlayer = false;
        [SerializeField] private Vector3 popupOffset = new Vector3(0f, 2.2f, 0f);

        private MageMovementController _movement;
        private float _respawnTimer;

        public ElementalStatusModel Model { get; private set; }
        public ElementMatrixConfig MatrixConfig => matrixConfig;
        public bool IsPlayer => isPlayer;
        public bool IsImmortal => isImmortal;
        public ulong OwnerClientId { get; set; } = ulong.MaxValue;
        public bool IsNetworkControlled { get; set; }
        public ulong LastAttackerClientId { get; set; } = ulong.MaxValue;
        public Vector3 CenterPosition => transform.position + Vector3.up * 1.0f;
        public Vector3 PopupAnchor => transform.position + popupOffset;

        public event Action<DamagePopupInfo, Vector3> OnDamagePopup;

        public void SyncHpFromServer(float hp)
        {
            if (Model != null) Model.ForceSetHp(hp);
        }

        private void Awake()
        {
            _movement = GetComponent<MageMovementController>();
            float hp = matrixConfig != null && isPlayer ? matrixConfig.playerMaxHp : maxHp;
            Model = new ElementalStatusModel(hp, isImmortal);
            Model.OnPopup += HandlePopup;
        }

        private void OnDestroy()
        {
            if (Model != null)
            {
                Model.OnPopup -= HandlePopup;
            }
        }

        public void SetConfig(ElementMatrixConfig cfg)
        {
            matrixConfig = cfg;
        }

        private void Update()
        {
            if (Model == null) return;

            Model.Tick(Time.deltaTime, matrixConfig, 0.5f);

            if (_movement != null)
            {
                _movement.ExternalSpeedMultiplier = Model.GetSpeedMultiplier(matrixConfig);
                // Keep movement stun synchronized if debuffs were cleansed
                if (!Model.IsStunned && _movement.IsStunned && !_movement.IsInSelfTornado)
                {
                    _movement.ClearStun();
                }
            }

            if (!isImmortal && !IsNetworkControlled && Model.CurrentHp <= 0f)
            {
                _respawnTimer += Time.deltaTime;
                if (_respawnTimer >= 1.5f)
                {
                    _respawnTimer = 0f;
                    Model.ResetHealth();
                    Model.RemoveAllDebuffs();
                }
            }
        }

        public void ApplyStun(float duration)
        {
            if (duration <= 0f || Model == null || Model.IsInvulnerable) return;
            Model.ApplyStun(duration);
            if (_movement != null)
            {
                _movement.ApplyStun(duration);
            }
        }

        public void ApplyAimKick()
        {
            if (_movement == null || matrixConfig == null) return;
            float kick = matrixConfig.electrifiedAimKickDegrees;
            _movement.ApplyAimKick(UnityEngine.Random.Range(-kick, kick), UnityEngine.Random.Range(-kick, kick));
        }

        public void ApplyPull(Vector3 pullAcceleration)
        {
            if (Model != null && Model.IsInvulnerable) return;
            if (_movement != null)
            {
                _movement.ApplyPullForce(pullAcceleration);
            }
        }

        public void ApplyUpwardLaunch(float upwardSpeed)
        {
            if (Model != null && Model.IsInvulnerable) return;
            if (_movement != null)
            {
                _movement.ApplyVerticalLaunch(upwardSpeed);
            }
        }

        private void HandlePopup(DamagePopupInfo info)
        {
            OnDamagePopup?.Invoke(info, PopupAnchor);
            if (!isPlayer)
            {
                FloatingDamageSpawner.SpawnGlobal(PopupAnchor, info);
            }
        }
    }
}
