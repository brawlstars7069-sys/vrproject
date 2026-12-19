using System;
using UnityEngine;
using MageArena.Audio;
using MageArena.Magic;
using MageArena.Movement;
using MageArena.Visuals;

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
        private bool _isSingleplayerDead;
        private MageRagdollCorpse _singleplayerCorpse;

        public ElementalStatusModel Model { get; private set; }
        public ElementMatrixConfig MatrixConfig => matrixConfig;
        public bool IsPlayer => isPlayer;
        public bool IsImmortal => isImmortal;
        public ulong OwnerClientId { get; set; } = ulong.MaxValue;
        public bool IsNetworkControlled { get; set; }
        public ulong LastAttackerClientId { get; set; } = ulong.MaxValue;
        public Vector3 LastHitImpulse { get; private set; }
        public Vector3 LastHitTorque { get; private set; }
        public Vector3 CenterPosition => transform.position + Vector3.up * 1.0f;
        public Vector3 PopupAnchor => transform.position + popupOffset;

        public event Action<DamagePopupInfo, Vector3> OnDamagePopup;
        public event Action<Vector3, float, float> OnTornadoTrapped;
        public event Action<float, float> OnScreenShakeRequested;
        public event Action<float> OnStunApplied;

        public void RecordDeathImpulse(Vector3 impulse, Vector3 torque)
        {
            LastHitImpulse = impulse;
            LastHitTorque = torque;
        }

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

            if (GetComponent<StatusBodyVfxController>() == null)
            {
                gameObject.AddComponent<StatusBodyVfxController>();
            }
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
                if (isPlayer && !_isSingleplayerDead)
                {
                    _isSingleplayerDead = true;
                    _respawnTimer = 0f;
                    MatchAnnouncerAudio.Play(AnnouncerLine.Suicide);
                    var vs = GetComponentInChildren<MageVisualSync>(true);
                    if (_singleplayerCorpse != null) Destroy(_singleplayerCorpse.gameObject);
                    _singleplayerCorpse = MageRagdollCorpse.SpawnFromVisual(vs, LastHitImpulse, LastHitTorque);
                    if (vs != null) vs.gameObject.SetActive(false);
                    var arms = GetComponentInChildren<MageFPSArmsController>(true);
                    if (arms != null) arms.gameObject.SetActive(false);
                    if (_movement != null) _movement.enabled = false;
                    var cc = GetComponent<CharacterController>();
                    if (cc != null) cc.enabled = false;
                    var sc = GetComponent<SpellCasterController>();
                    if (sc != null) sc.AcceptLocalInput = false;
                }

                _respawnTimer += Time.deltaTime;
                float respawnWait = isPlayer ? 3.0f : 1.5f;
                if (_respawnTimer >= respawnWait)
                {
                    _respawnTimer = 0f;
                    Model.ResetHealth();
                    Model.RemoveAllDebuffs();
                    if (_isSingleplayerDead)
                    {
                        _isSingleplayerDead = false;
                        if (_singleplayerCorpse != null)
                        {
                            Destroy(_singleplayerCorpse.gameObject);
                            _singleplayerCorpse = null;
                        }
                        var vs = GetComponentInChildren<MageVisualSync>(true);
                        if (vs != null) vs.gameObject.SetActive(true);
                        var arms = GetComponentInChildren<MageFPSArmsController>(true);
                        if (arms != null) arms.gameObject.SetActive(true);
                        var cc = GetComponent<CharacterController>();
                        if (cc != null) cc.enabled = true;
                        if (_movement != null) _movement.enabled = true;
                        var sc = GetComponent<SpellCasterController>();
                        if (sc != null) sc.AcceptLocalInput = true;
                    }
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
            OnStunApplied?.Invoke(duration);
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

        public void ApplyTornadoTrap(Vector3 tornadoCenter, float liftHeight = 4.8f, float holdDuration = 2.0f)
        {
            if (Model != null && Model.IsInvulnerable) return;
            Model?.ApplyStun(0.45f + holdDuration);
            if (_movement != null && _movement.enabled)
            {
                _movement.StartEnemyTornadoTrap(tornadoCenter, liftHeight, holdDuration);
            }
            OnTornadoTrapped?.Invoke(tornadoCenter, liftHeight, holdDuration);
        }

        public void ApplyScreenShake(float intensity, float duration)
        {
            if (_movement != null && _movement.enabled)
            {
                _movement.ApplyScreenShake(intensity, duration);
            }
            OnScreenShakeRequested?.Invoke(intensity, duration);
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
