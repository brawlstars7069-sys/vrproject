using UnityEngine;

namespace MageArena.World
{
    public enum RavenState
    {
        Perched,
        TakeOff,
        Circling,
        Landing
    }

    /// <summary>
    /// Modern Unity 6 AI controller for Living Birds ravens/crows.
    /// Supports perched idle behaviors (watch, peck, preen, ruffle, caw),
    /// player & spell startle reactions with flock chain-reaction,
    /// graceful banking flight around arena landmarks, and smooth perch landings.
    /// </summary>
    public class RavenAI : MonoBehaviour
    {
        [Header("Behavior Mode")]
        [SerializeField] private bool soarOnly = false;
        [SerializeField] private Transform startingPerch;
        [SerializeField] private RavenFlockManager flock;

        [Header("Detection & Reactivity")]
        [SerializeField] private float startleWalkDistance = 8.5f;
        [SerializeField] private float startleChainRadius = 6.5f;
        [SerializeField] private float minFlightDuration = 7.5f;
        [SerializeField] private float maxFlightDuration = 14.5f;

        [Header("Flight Tuning")]
        [SerializeField] private float flySpeed = 6.8f;
        [SerializeField] private float takeOffSpeed = 8.0f;
        [SerializeField] private float turnSpeed = 2.6f;
        [SerializeField] private float orbitHeightOffset = 0f;
        [SerializeField] private float orbitRadiusBias = 0f;

        [Header("Audio")]
        [SerializeField] private AudioClip[] cawClips;
        [SerializeField] private AudioClip[] flyAwayClips;
        [SerializeField] private float cawVolume = 0.62f;
        [SerializeField] private float flyAwayVolume = 0.78f;

        [Header("Visuals")]
        [SerializeField] private ParticleSystem featherBurst;

        private Animator _animator;
        private AudioSource _audio;
        private RavenState _state = RavenState.Perched;
        private Transform _currentPerch;
        private Transform _targetPerch;

        private float _idleTimer;
        private float _idleActionCooldown;
        private float _flightTimer;
        private float _cawCooldown;
        private float _orbitAngle;
        private float _orbitDir = 1f;
        private float _orbitRadius;
        private float _orbitHeight;
        private Vector3 _velocity;
        private Vector3 _takeOffTarget;
        private float _currentBank;

        private static readonly int IsFlyingHash = Animator.StringToHash("IsFlying");
        private static readonly int TurnHash = Animator.StringToHash("Turn");
        private static readonly int IdleActionHash = Animator.StringToHash("IdleAction");
        private static readonly int LandingHash = Animator.StringToHash("Landing");
        private static readonly int WorriedHash = Animator.StringToHash("Worried");

        public RavenState CurrentState => _state;

        public void Configure(
            RavenFlockManager manager, Transform perch, bool alwaysSoar,
            AudioClip[] caws, AudioClip[] flyAways, float heightOffset, float radiusBias)
        {
            flock = manager;
            startingPerch = perch;
            soarOnly = alwaysSoar;
            cawClips = caws;
            flyAwayClips = flyAways;
            orbitHeightOffset = heightOffset;
            orbitRadiusBias = radiusBias;
        }

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _audio = GetComponent<AudioSource>();
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
            }
            _audio.spatialBlend = 1.0f;
            _audio.minDistance = 4f;
            _audio.maxDistance = 48f;
            _audio.rolloffMode = AudioRolloffMode.Logarithmic;
            _audio.dopplerLevel = 0.2f;
            _audio.spread = 20f;
            _audio.playOnAwake = false;

            // Automatic Resources fallback so ravens ALWAYS have authentic caw & wing-flap one-shots on every map!
            if (cawClips == null || cawClips.Length == 0 || cawClips[0] == null)
            {
                cawClips = new[]
                {
                    Resources.Load<AudioClip>("Audio/Ravens/crow1"),
                    Resources.Load<AudioClip>("Audio/Ravens/crow2"),
                };
            }
            if (flyAwayClips == null || flyAwayClips.Length == 0 || flyAwayClips[0] == null)
            {
                flyAwayClips = new[]
                {
                    Resources.Load<AudioClip>("Audio/Ravens/flyAway1"),
                    Resources.Load<AudioClip>("Audio/Ravens/flyAway2"),
                };
            }

            // Remove any legacy collider/rigidbody from old Unity 4 prefab so arrows/spells don't snag birds weirdly
            var rb = GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = true;
                rb.useGravity = false;
            }
        }

        private void Start()
        {
            if (flock == null) flock = RavenFlockManager.Instance;
            if (flock != null) flock.RegisterRaven(this);

            _orbitAngle = Random.Range(0f, Mathf.PI * 2f);
            _orbitDir = Random.value > 0.5f ? 1f : -1f;
            _orbitRadius = GetDesiredOrbitRadius();
            _orbitHeight = GetDesiredOrbitHeight();
            _cawCooldown = Random.Range(4f, 12f);
            _idleActionCooldown = Random.Range(1.5f, 4.5f);

            if (soarOnly)
            {
                EnterState(RavenState.Circling);
            }
            else if (startingPerch != null)
            {
                _currentPerch = startingPerch;
                if (flock != null) flock.ClaimPerch(_currentPerch);
                transform.position = _currentPerch.position;
                transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                EnterState(RavenState.Perched);
            }
            else
            {
                EnterState(RavenState.Circling);
            }
        }

        private void Update()
        {
            if (Time.timeScale <= 0.001f) return;

            if (_cawCooldown > 0f) _cawCooldown -= Time.deltaTime;

            switch (_state)
            {
                case RavenState.Perched:
                    UpdatePerched();
                    break;
                case RavenState.TakeOff:
                    UpdateTakeOff();
                    break;
                case RavenState.Circling:
                    UpdateCircling();
                    break;
                case RavenState.Landing:
                    UpdateLanding();
                    break;
            }
        }

        public void Startle(Vector3 threatPos, bool propagateToNeighbors = true)
        {
            if (soarOnly || _state == RavenState.TakeOff) return;
            if (_state == RavenState.Circling)
            {
                // Keep flying longer when startled again
                _flightTimer = Mathf.Max(_flightTimer, Random.Range(5f, 9f));
                return;
            }

            if (_currentPerch != null && flock != null)
            {
                flock.ReleasePerch(_currentPerch);
                _currentPerch = null;
            }
            if (_targetPerch != null && flock != null)
            {
                flock.ReleasePerch(_targetPerch);
                _targetPerch = null;
            }

            Vector3 away = transform.position - threatPos;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = Random.insideUnitSphere;
            away.y = 0f;
            away.Normalize();

            _takeOffTarget = transform.position + away * Random.Range(6f, 10f) + Vector3.up * Random.Range(6.5f, 10.5f);
            _velocity = (away + Vector3.up * 0.9f).normalized * takeOffSpeed;

            // Play BOTH sharp panicked raven caw AND rapid wing-flap burst in 3D space when startled!
            PlayRandomClip(flyAwayClips, flyAwayVolume);
            PlayRandomClip(cawClips, cawVolume);
            if (featherBurst != null) featherBurst.Play();

            EnterState(RavenState.TakeOff);

            if (propagateToNeighbors && flock != null)
            {
                flock.AlertArea(transform.position, startleChainRadius);
            }
        }

        private void EnterState(RavenState next)
        {
            _state = next;
            switch (next)
            {
                case RavenState.Perched:
                    _currentBank = 0f;
                    _idleTimer = Random.Range(5f, 12f);
                    _idleActionCooldown = Random.Range(1.2f, 3.5f);
                    if (_animator != null)
                    {
                        _animator.SetBool(IsFlyingHash, false);
                        _animator.SetFloat(TurnHash, 0f);
                    }
                    break;

                case RavenState.TakeOff:
                    _flightTimer = Random.Range(minFlightDuration, maxFlightDuration);
                    if (_animator != null)
                    {
                        _animator.SetBool(IsFlyingHash, true);
                        _animator.SetFloat(TurnHash, 0f);
                    }
                    break;

                case RavenState.Circling:
                    _orbitRadius = GetDesiredOrbitRadius();
                    _orbitHeight = GetDesiredOrbitHeight();
                    if (_animator != null)
                    {
                        _animator.SetBool(IsFlyingHash, true);
                    }
                    break;

                case RavenState.Landing:
                    if (_animator != null)
                    {
                        _animator.SetBool(IsFlyingHash, true);
                        _animator.SetTrigger(LandingHash);
                    }
                    break;
            }
        }

        private void UpdatePerched()
        {
            // Keep bird level on its perch
            Vector3 e = transform.eulerAngles;
            transform.rotation = Quaternion.Euler(0f, e.y, 0f);

            // Check closest player proximity (supports singleplayer AND multiplayer!)
            Transform nearestPlayer = flock != null ? flock.GetClosestPlayerTransform(transform.position) : null;
            if (nearestPlayer != null)
            {
                float dist = Vector3.Distance(transform.position, nearestPlayer.position);
                if (dist < startleWalkDistance)
                {
                    Startle(nearestPlayer.position, propagateToNeighbors: true);
                    return;
                }
                else if (dist < startleWalkDistance + 3.0f && _animator != null)
                {
                    // Nervous twitch when player gets somewhat close
                    if (Random.value < Time.deltaTime * 0.6f)
                    {
                        _animator.SetTrigger(WorriedHash);
                        // Slowly look toward player
                        Vector3 lookDir = nearestPlayer.position - transform.position;
                        lookDir.y = 0f;
                        if (lookDir.sqrMagnitude > 0.1f)
                        {
                            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookDir), Time.deltaTime * 4f);
                        }
                    }
                }
            }

            // Periodic idle animation (peck, preen, ruffle, watch, caw)
            _idleActionCooldown -= Time.deltaTime;
            if (_idleActionCooldown <= 0f)
            {
                _idleActionCooldown = Random.Range(2.4f, 5.5f);
                int action = Random.Range(0, 6);
                if (_animator != null)
                {
                    _animator.SetInteger(IdleActionHash, action);
                }
                if (action == 5 && _cawCooldown <= 0f)
                {
                    _cawCooldown = Random.Range(8f, 18f);
                    PlayRandomClip(cawClips, cawVolume);
                }
                // Occasional subtle turn on perch
                if (Random.value > 0.55f)
                {
                    transform.Rotate(0f, Random.Range(-35f, 35f), 0f, Space.World);
                }
            }

            // Occasionally take off naturally even if unprovoked so the sky stays alive
            _idleTimer -= Time.deltaTime;
            if (_idleTimer <= 0f && Random.value < 0.35f)
            {
                Vector3 fakeThreat = transform.position - transform.forward * 2f;
                Startle(fakeThreat, propagateToNeighbors: false);
            }
            else if (_idleTimer <= 0f)
            {
                _idleTimer = Random.Range(5f, 11f);
            }
        }

        private void UpdateTakeOff()
        {
            Vector3 toTarget = _takeOffTarget - transform.position;
            if (toTarget.sqrMagnitude < 2.2f)
            {
                Vector3 center = flock != null ? flock.FlockCenter : Vector3.zero;
                Vector3 rel = transform.position - center;
                _orbitAngle = Mathf.Atan2(rel.z, rel.x);
                EnterState(RavenState.Circling);
                return;
            }

            Vector3 desiredVel = toTarget.normalized * takeOffSpeed;
            _velocity = Vector3.Lerp(_velocity, desiredVel, Time.deltaTime * 3.8f);
            transform.position += _velocity * Time.deltaTime;
            FaceVelocity(_velocity, bankFactor: 0.35f);
        }

        private void UpdateCircling()
        {
            Vector3 center = flock != null ? flock.FlockCenter : new Vector3(0f, 11f, 6f);
            float angularSpeed = (flySpeed / Mathf.Max(5f, _orbitRadius)) * _orbitDir;
            _orbitAngle += angularSpeed * Time.deltaTime;

            float waveY = Mathf.Sin(Time.time * 0.7f + _orbitAngle) * 1.4f;
            Vector3 targetPos = new Vector3(
                center.x + Mathf.Cos(_orbitAngle) * _orbitRadius,
                _orbitHeight + waveY,
                center.z + Mathf.Sin(_orbitAngle) * _orbitRadius);

            Vector3 toTarget = targetPos - transform.position;
            Vector3 desiredVel = toTarget.normalized * flySpeed;
            _velocity = Vector3.Lerp(_velocity, desiredVel, Time.deltaTime * turnSpeed);
            transform.position += _velocity * Time.deltaTime;
            FaceVelocity(_velocity, bankFactor: 1.0f);

            // Occasional atmospheric caw in flight
            if (_cawCooldown <= 0f && Random.value < Time.deltaTime * 0.25f)
            {
                _cawCooldown = Random.Range(10f, 22f);
                PlayRandomClip(cawClips, cawVolume * 0.85f);
            }

            if (soarOnly) return;

            _flightTimer -= Time.deltaTime;
            if (_flightTimer <= 0f && flock != null)
            {
                Vector3 avoidPos = flock.PlayerTransform != null ? flock.PlayerTransform.position : Vector3.zero;
                Transform freePerch = flock.FindFreePerchAwayFrom(avoidPos, minAvoidDist: 8.5f);
                if (freePerch != null)
                {
                    _targetPerch = freePerch;
                    flock.ClaimPerch(_targetPerch);
                    EnterState(RavenState.Landing);
                }
                else
                {
                    _flightTimer = Random.Range(4f, 7f);
                }
            }
        }

        private void UpdateLanding()
        {
            if (_targetPerch == null)
            {
                EnterState(RavenState.Circling);
                return;
            }

            Vector3 toPerch = _targetPerch.position - transform.position;
            float dist = toPerch.magnitude;

            if (dist < 0.22f)
            {
                transform.position = _targetPerch.position;
                Vector3 flatFwd = _velocity;
                flatFwd.y = 0f;
                if (flatFwd.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(flatFwd);
                _currentPerch = _targetPerch;
                _targetPerch = null;
                EnterState(RavenState.Perched);
                return;
            }

            float approachSpeed = Mathf.Lerp(2.2f, flySpeed, Mathf.Clamp01(dist / 6f));
            Vector3 desiredVel = toPerch.normalized * approachSpeed;
            _velocity = Vector3.Lerp(_velocity, desiredVel, Time.deltaTime * 5.0f);
            transform.position += _velocity * Time.deltaTime;

            FaceVelocity(_velocity, bankFactor: Mathf.Clamp01(dist / 5f) * 0.5f);
        }

        private void FaceVelocity(Vector3 vel, float bankFactor)
        {
            if (vel.sqrMagnitude < 0.01f) return;
            Quaternion targetRot = Quaternion.LookRotation(vel.normalized, Vector3.up);
            float signedTurn = Vector3.SignedAngle(transform.forward, vel.normalized, Vector3.up);
            float targetBank = Mathf.Clamp(-signedTurn * 1.4f * bankFactor, -36f, 36f);
            _currentBank = Mathf.Lerp(_currentBank, targetBank, Time.deltaTime * 5f);

            Quaternion bankRot = targetRot * Quaternion.Euler(0f, 0f, _currentBank);
            transform.rotation = Quaternion.Slerp(transform.rotation, bankRot, Time.deltaTime * 5.5f);

            if (_animator != null)
            {
                float normTurn = Mathf.Clamp(signedTurn / 35f, -1f, 1f);
                _animator.SetFloat(TurnHash, normTurn, 0.15f, Time.deltaTime);
            }
        }

        private float GetDesiredOrbitRadius()
        {
            float minR = flock != null ? flock.MinOrbitRadius : 9f;
            float maxR = flock != null ? flock.MaxOrbitRadius : 21f;
            return Mathf.Clamp(Random.Range(minR, maxR) + orbitRadiusBias, 6f, 28f);
        }

        private float GetDesiredOrbitHeight()
        {
            float baseH = flock != null ? flock.FlockCenter.y : 11f;
            return baseH + orbitHeightOffset + Random.Range(-1.8f, 2.6f);
        }

        private void PlayRandomClip(AudioClip[] clips, float vol)
        {
            if (_audio == null || clips == null || clips.Length == 0) return;
            float finalVol = vol * MageArena.UI.GameSettings.EffectsVolume;
            if (finalVol <= 0.0005f) return;
            AudioClip clip = clips[Random.Range(0, clips.Length)];
            if (clip != null)
            {
                _audio.pitch = Random.Range(0.90f, 1.12f);
                _audio.PlayOneShot(clip, finalVol);
            }
        }
    }
}
