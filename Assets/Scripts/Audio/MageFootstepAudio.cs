using UnityEngine;
using MageArena.Movement;
using MageArena.Multiplayer;

namespace MageArena.Audio
{
    public enum FootstepSurface
    {
        Grass,
        Stone,
        Wood
    }

    /// <summary>
    /// Spatial 3D surface-aware footstep, landing, and slide audio controller.
    /// Works seamlessly on both the local player and remote multiplayer proxies so players
    /// can clearly hear footsteps (grass vs indoor stone/building vs wood) and pinpoint enemy movement in 3D space.
    /// </summary>
    public class MageFootstepAudio : MonoBehaviour
    {
        [Header("Stride Distances")]
        [SerializeField] private float walkStrideDist = 2.85f;
        [SerializeField] private float sprintStrideDist = 3.15f;
        [SerializeField] private float crouchStrideDist = 2.40f;

        [Header("Volumes")]
        [SerializeField] private float walkVolume = 0.16f;
        [SerializeField] private float sprintVolume = 0.25f;
        [SerializeField] private float crouchVolume = 0.09f;
        [SerializeField] private float landVolume = 0.24f;
        [SerializeField] private float slideVolume = 0.18f;

        private AudioClip[] _grassClips;
        private AudioClip[] _stoneClips;
        private AudioClip[] _woodClips;
        private AudioClip _landGrass;
        private AudioClip _landStone;
        private AudioClip _slideClip;

        private AudioSource _source;
        private MageMovementController _movement;
        private NetworkPlayerController _netPlayer;

        private Vector3 _lastPos;
        private float _strideAccum;
        private bool _wasGrounded = true;
        private bool _wasSliding;
        private float _airTime;
        private bool _initialized;

        public bool IsIndoors { get; private set; }
        public FootstepSurface CurrentSurface { get; private set; } = FootstepSurface.Grass;

        private void Awake()
        {
            _movement = GetComponent<MageMovementController>();
            _netPlayer = GetComponent<NetworkPlayerController>();

            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = false;
            _source.rolloffMode = AudioRolloffMode.Logarithmic;
            _source.dopplerLevel = 0.2f;
            _source.spread = 15f;
            _source.minDistance = 2.0f;
            _source.maxDistance = 30f;

            LoadClips();
        }

        private void OnEnable()
        {
            _lastPos = transform.position;
            _strideAccum = 0f;
            _initialized = true;
        }

        private void LoadClips()
        {
            _grassClips = new[]
            {
                Resources.Load<AudioClip>("Audio/Footsteps/step_grass_01"),
                Resources.Load<AudioClip>("Audio/Footsteps/step_grass_02"),
                Resources.Load<AudioClip>("Audio/Footsteps/step_grass_03"),
                Resources.Load<AudioClip>("Audio/Footsteps/step_grass_04"),
            };
            _stoneClips = new[]
            {
                Resources.Load<AudioClip>("Audio/Footsteps/step_stone_01"),
                Resources.Load<AudioClip>("Audio/Footsteps/step_stone_02"),
                Resources.Load<AudioClip>("Audio/Footsteps/step_stone_03"),
                Resources.Load<AudioClip>("Audio/Footsteps/step_stone_04"),
            };
            _woodClips = new[]
            {
                Resources.Load<AudioClip>("Audio/Footsteps/step_wood_01"),
                Resources.Load<AudioClip>("Audio/Footsteps/step_wood_02"),
                Resources.Load<AudioClip>("Audio/Footsteps/step_wood_03"),
            };
            _landGrass = Resources.Load<AudioClip>("Audio/Footsteps/land_grass");
            _landStone = Resources.Load<AudioClip>("Audio/Footsteps/land_stone");
            _slideClip = Resources.Load<AudioClip>("Audio/Footsteps/slide_scrape");
        }

        private void Update()
        {
            if (!_initialized || Time.timeScale <= 0.001f) return;

            bool isRemoteProxy = _netPlayer != null && _netPlayer.IsSpawned && !_netPlayer.IsOwner;
            if (isRemoteProxy && _netPlayer.IsDead.Value)
            {
                _lastPos = transform.position;
                return;
            }

            // Remote players are 100% 3D spatialized so you can pinpoint direction & distance;
            // local player keeps subtle 3D grounding (0.25) so your own boots feel centered beneath you.
            _source.spatialBlend = isRemoteProxy ? 1.0f : 0.25f;

            bool grounded;
            bool sliding;
            bool crouching;
            bool sprinting;
            float horizSpeed;

            if (!isRemoteProxy && _movement != null && _movement.enabled)
            {
                MovementState st = _movement.CurrentState;
                grounded = _movement.IsGrounded && st != MovementState.Mantle;
                sliding = st == MovementState.Slide;
                crouching = st == MovementState.Crouch;
                sprinting = st == MovementState.Sprint;
                horizSpeed = _movement.HorizontalSpeed;
            }
            else if (isRemoteProxy)
            {
                byte flags = _netPlayer.NetAnimFlags.Value;
                grounded = (flags & (1 << 0)) != 0;
                sliding = (flags & (1 << 1)) != 0;
                crouching = (flags & (1 << 2)) != 0;
                horizSpeed = _netPlayer.NetSpeed.Value;
                sprinting = horizSpeed > 7.8f && !crouching && !sliding;
            }
            else
            {
                _lastPos = transform.position;
                return;
            }

            Vector3 curPos = transform.position;
            Vector3 delta = curPos - _lastPos;
            _lastPos = curPos;

            // Teleport / respawn guard
            if (delta.sqrMagnitude > 9f)
            {
                _strideAccum = 0f;
                return;
            }

            // Detect indoor ceiling + ground surface regularly
            if (Time.frameCount % 8 == 0)
            {
                UpdateEnvironmentProbe();
            }

            // Landing thud
            if (!grounded)
            {
                _airTime += Time.deltaTime;
            }
            else if (!_wasGrounded && _airTime > 0.18f)
            {
                UpdateEnvironmentProbe();
                AudioClip land = CurrentSurface == FootstepSurface.Grass ? _landGrass : _landStone;
                if (land != null)
                {
                    _source.maxDistance = 28f;
                    _source.pitch = Random.Range(0.92f, 1.08f);
                    _source.PlayOneShot(land, landVolume * Mathf.Clamp01(_airTime * 1.8f) * MageArena.UI.GameSettings.EffectsVolume);
                }
                _airTime = 0f;
                _strideAccum = 0f;
            }
            else
            {
                _airTime = 0f;
            }
            _wasGrounded = grounded;

            // Slide scrape one-shot
            if (sliding && !_wasSliding && _slideClip != null)
            {
                _source.maxDistance = 30f;
                _source.pitch = Random.Range(0.94f, 1.06f);
                _source.PlayOneShot(_slideClip, slideVolume * MageArena.UI.GameSettings.EffectsVolume);
            }
            _wasSliding = sliding;

            // Stride-based footstep triggering
            if (grounded && !sliding && horizSpeed > 0.45f)
            {
                float flatStep = new Vector2(delta.x, delta.z).magnitude;
                _strideAccum += flatStep;

                float strideLen = crouching ? crouchStrideDist : (sprinting ? sprintStrideDist : walkStrideDist);
                if (_strideAccum >= strideLen)
                {
                    _strideAccum -= strideLen;
                    PlayFootstep(crouching, sprinting);
                }
            }
            else
            {
                _strideAccum = Mathf.Min(_strideAccum, 0.5f);
            }
        }

        private void PlayFootstep(bool crouching, bool sprinting)
        {
            UpdateEnvironmentProbe();

            AudioClip[] bank = CurrentSurface switch
            {
                FootstepSurface.Stone => _stoneClips,
                FootstepSurface.Wood => _woodClips,
                _ => _grassClips
            };

            if (bank == null || bank.Length == 0) return;
            AudioClip clip = bank[Random.Range(0, bank.Length)];
            if (clip == null) return;

            float vol = (crouching ? crouchVolume : (sprinting ? sprintVolume : walkVolume)) * MageArena.UI.GameSettings.EffectsVolume;
            _source.maxDistance = crouching ? 12f : (sprinting ? 36f : 24f);
            _source.pitch = sprinting ? Random.Range(1.02f, 1.14f) : Random.Range(0.90f, 1.06f);
            _source.PlayOneShot(clip, vol);
        }

        private void UpdateEnvironmentProbe()
        {
            Vector3 origin = transform.position + Vector3.up * 0.45f;

            // 1. Check ceiling overhead to know if player is inside a building / fortress hall
            IsIndoors = Physics.Raycast(transform.position + Vector3.up * 1.4f, Vector3.up, out RaycastHit ceilHit, 9.0f, ~0, QueryTriggerInteraction.Ignore)
                        && !ceilHit.collider.transform.IsChildOf(transform);

            // 2. Check ground surface directly underneath boots
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 1.35f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.transform.IsChildOf(transform)) return;

                if (hit.collider is TerrainCollider)
                {
                    CurrentSurface = FootstepSurface.Grass;
                    return;
                }

                string n = hit.collider.gameObject.name.ToLowerInvariant();
                var rend = hit.collider.GetComponent<Renderer>();
                string matName = (rend != null && rend.sharedMaterial != null) ? rend.sharedMaterial.name.ToLowerInvariant() : "";
                string combined = n + " " + matName;

                if (combined.Contains("wood") || combined.Contains("plank") || combined.Contains("crate") ||
                    combined.Contains("box") || combined.Contains("barrel") || combined.Contains("board") ||
                    combined.Contains("bridge") || combined.Contains("porch"))
                {
                    CurrentSurface = FootstepSurface.Wood;
                }
                else if (combined.Contains("grass") || combined.Contains("terrain") || combined.Contains("dirt") ||
                         combined.Contains("mud") || combined.Contains("ground") || combined.Contains("soil"))
                {
                    CurrentSurface = IsIndoors ? FootstepSurface.Stone : FootstepSurface.Grass;
                }
                else
                {
                    // Castle floors, stairs, roofs, stone towers, walls, ramps, ruins
                    CurrentSurface = FootstepSurface.Stone;
                }
            }
        }
    }
}
