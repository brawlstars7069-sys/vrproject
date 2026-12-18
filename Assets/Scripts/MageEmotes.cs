using MageArena.Movement;
using MageArena.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MageArena
{
    // Encoded in the two high bits of NetAnimFlags. Zero is normal locomotion.
    internal enum MageEmote : byte { None, MiddleFinger, Shaka, Skier }

    internal sealed class MageEmotes
    {
        internal MageEmote Active { get; private set; }
        private EmoteWheel _wheel;
        private Vector3 _anchor, _from, _to;
        private float _transition, _skiStart;

        // Fade from the actual sampled pose, including when switching during a fade.
        private Vector3 Weights => Vector3.Lerp(_from, _to, Mathf.SmoothStep(0f, 1f,
            (Time.time - _transition) / (Active == MageEmote.None ? .12f : .36f)));

        internal EmotePose Pose => Active == MageEmote.None && Time.time - _transition >= .12f
            ? default : new EmotePose(Weights, Time.time - _skiStart);

        internal void Play(MageEmote next)
        {
            if (next == Active) return;
            _from = Weights;
            _to = Vector3.zero;
            if (next != MageEmote.None) _to[(int)next - 1] = 1f;
            _transition = Time.time;
            if (next == MageEmote.Skier) _skiStart = Time.time;
            Active = next;
        }

        internal bool LeftAnchor(Vector3 position) => (position - _anchor).sqrMagnitude > .0009f;

        // These are the game's bindings, not Keyboard.anyKey: chat / unused keys, B,
        // Escape and look deltas must never end an emote.
        private static bool OtherAction(Keyboard k, Mouse m) =>
            k.wKey.isPressed || k.aKey.isPressed || k.sKey.isPressed || k.dKey.isPressed ||
            k.wKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame ||
            k.spaceKey.wasPressedThisFrame || k.leftShiftKey.wasPressedThisFrame ||
            k.leftCtrlKey.wasPressedThisFrame || k.cKey.wasPressedThisFrame ||
            k.qKey.wasPressedThisFrame || k.rKey.wasPressedThisFrame || k.fKey.wasPressedThisFrame ||
            k.digit1Key.wasPressedThisFrame || k.digit2Key.wasPressedThisFrame || k.digit3Key.wasPressedThisFrame ||
            k.tabKey.wasPressedThisFrame || k.vKey.wasPressedThisFrame ||
            (m != null && (m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame || m.leftButton.isPressed));

        internal bool ReadInput(MageMovementController player)
        {
            var k = Keyboard.current;
            bool open = _wheel != null && _wheel.gameObject.activeSelf;
            if (k == null || !player.IsCursorLocked || Time.timeScale == 0f || k.escapeKey.wasPressedThisFrame)
            {
                CloseWheel();
                return open;
            }
            if (!open && !k.bKey.wasPressedThisFrame && Active == MageEmote.None) return false;

            var mouse = Mouse.current;
            if (OtherAction(k, mouse))
            {
                Play(MageEmote.None);
                CloseWheel();
                return open;
            }
            return Select(player.transform.position, player.IsGrounded && !player.IsStunned &&
                !player.IsMantling && player.HorizontalSpeed <= .08f, k.bKey.wasPressedThisFrame,
                k.bKey.isPressed, mouse != null ? mouse.delta.ReadValue() : Vector2.zero);
        }

        private bool Select(Vector3 position, bool canPlay, bool pressed, bool held, Vector2 delta)
        {
            bool open = _wheel != null && _wheel.gameObject.activeSelf;
            if (!open && pressed && held)
            {
                if (_wheel == null) _wheel = EmoteWheel.Create();
                _wheel.Open();
                return true;
            }
            if (!open) return false;

            // A relative pointer avoids unlocking the OS cursor, a camera jump on release,
            // or stealing cursor ownership from the pause menu.
            _wheel.Move(delta);
            if (!held)
            {
                MageEmote chosen = _wheel.Selection;
                CloseWheel();
                if (chosen != MageEmote.None && canPlay)
                {
                    _anchor = position;
                    Play(chosen);
                }
            }
            return true;
        }

        internal void CloseWheel()
        {
            if (_wheel != null && _wheel.gameObject.activeSelf) _wheel.gameObject.SetActive(false);
        }

        internal void Reset()
        {
            CloseWheel();
            Active = MageEmote.None;
            _from = _to = Vector3.zero;
        }

        internal void Dispose()
        {
            if (_wheel != null) Object.Destroy(_wheel.transform.parent.gameObject);
        }
    }
}
