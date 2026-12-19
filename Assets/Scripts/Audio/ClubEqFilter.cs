using System;
using UnityEngine;

namespace MageArena.Audio
{
    /// <summary>
    /// Real-time zero-allocation 3-band Biquad Equalizer (Low Shelf 110Hz, Mid Peaking 1kHz, High Shelf 6kHz)
    /// attached directly to the Night Club speaker AudioSources.
    /// Also computes real-time RMS & bass beat energy so the LED dancefloor & stage lights react to live music!
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class ClubEqFilter : MonoBehaviour
    {
        private const float LowFreq = 110f;
        private const float MidFreq = 1000f;
        private const float HighFreq = 6000f;
        private const float MidQ = 0.85f;
        private const float ShelfSlope = 0.9f;

        private struct BiquadCoeffs
        {
            public float b0, b1, b2, a1, a2;
        }

        private struct BiquadState
        {
            public float z1, z2;
        }

        private float _sampleRate = 48000f;
        private float _bassDb;
        private float _midDb;
        private float _trebleDb;

        private BiquadCoeffs _lowC;
        private BiquadCoeffs _midC;
        private BiquadCoeffs _highC;

        // Per-channel filter memory (supports up to 8 surround channels cleanly)
        private readonly BiquadState[] _lowS = new BiquadState[8];
        private readonly BiquadState[] _midS = new BiquadState[8];
        private readonly BiquadState[] _highS = new BiquadState[8];

        // Simple 1-pole low-pass detector for live bass beat energy
        private float _bassEnvState;
        private volatile float _rmsEnergy;
        private volatile float _bassEnergy;

        public float BassDb => _bassDb;
        public float MidDb => _midDb;
        public float TrebleDb => _trebleDb;
        public float CurrentRmsEnergy => _rmsEnergy;
        public float CurrentBassEnergy => _bassEnergy;

        private void Awake()
        {
            _sampleRate = Mathf.Max(22050f, AudioSettings.outputSampleRate);
            RecomputeCoefficients();
        }

        public void SetGains(float bassDb, float midDb, float trebleDb)
        {
            float b = Mathf.Clamp(bassDb, -12f, 12f);
            float m = Mathf.Clamp(midDb, -12f, 12f);
            float t = Mathf.Clamp(trebleDb, -12f, 12f);
            if (Mathf.Approximately(b, _bassDb) && Mathf.Approximately(m, _midDb) && Mathf.Approximately(t, _trebleDb))
                return;
            _bassDb = b;
            _midDb = m;
            _trebleDb = t;
            RecomputeCoefficients();
        }

        private void RecomputeCoefficients()
        {
            float sr = _sampleRate > 1000f ? _sampleRate : 48000f;
            _lowC = ComputeLowShelf(sr, LowFreq, _bassDb, ShelfSlope);
            _midC = ComputePeaking(sr, MidFreq, _midDb, MidQ);
            _highC = ComputeHighShelf(sr, HighFreq, _trebleDb, ShelfSlope);
        }

        private static BiquadCoeffs Identity()
        {
            return new BiquadCoeffs { b0 = 1f, b1 = 0f, b2 = 0f, a1 = 0f, a2 = 0f };
        }

        private static BiquadCoeffs ComputeLowShelf(float sr, float freq, float gainDb, float slope)
        {
            if (Mathf.Abs(gainDb) < 0.05f) return Identity();
            double A = Math.Pow(10.0, gainDb / 40.0);
            double w0 = 2.0 * Math.PI * freq / sr;
            double cosW = Math.Cos(w0);
            double sinW = Math.Sin(w0);
            double alpha = sinW * 0.5 * Math.Sqrt((A + 1.0 / A) * (1.0 / slope - 1.0) + 2.0);
            double twoSqrtAAlpha = 2.0 * Math.Sqrt(A) * alpha;

            double b0 = A * ((A + 1.0) - (A - 1.0) * cosW + twoSqrtAAlpha);
            double b1 = 2.0 * A * ((A - 1.0) - (A + 1.0) * cosW);
            double b2 = A * ((A + 1.0) - (A - 1.0) * cosW - twoSqrtAAlpha);
            double a0 = (A + 1.0) + (A - 1.0) * cosW + twoSqrtAAlpha;
            double a1 = -2.0 * ((A - 1.0) + (A + 1.0) * cosW);
            double a2 = (A + 1.0) + (A - 1.0) * cosW - twoSqrtAAlpha;

            return Normalize(b0, b1, b2, a0, a1, a2);
        }

        private static BiquadCoeffs ComputePeaking(float sr, float freq, float gainDb, float q)
        {
            if (Mathf.Abs(gainDb) < 0.05f) return Identity();
            double A = Math.Pow(10.0, gainDb / 40.0);
            double w0 = 2.0 * Math.PI * freq / sr;
            double cosW = Math.Cos(w0);
            double sinW = Math.Sin(w0);
            double alpha = sinW / (2.0 * q);

            double b0 = 1.0 + alpha * A;
            double b1 = -2.0 * cosW;
            double b2 = 1.0 - alpha * A;
            double a0 = 1.0 + alpha / A;
            double a1 = -2.0 * cosW;
            double a2 = 1.0 - alpha / A;

            return Normalize(b0, b1, b2, a0, a1, a2);
        }

        private static BiquadCoeffs ComputeHighShelf(float sr, float freq, float gainDb, float slope)
        {
            if (Mathf.Abs(gainDb) < 0.05f) return Identity();
            double A = Math.Pow(10.0, gainDb / 40.0);
            double w0 = 2.0 * Math.PI * freq / sr;
            double cosW = Math.Cos(w0);
            double sinW = Math.Sin(w0);
            double alpha = sinW * 0.5 * Math.Sqrt((A + 1.0 / A) * (1.0 / slope - 1.0) + 2.0);
            double twoSqrtAAlpha = 2.0 * Math.Sqrt(A) * alpha;

            double b0 = A * ((A + 1.0) + (A - 1.0) * cosW + twoSqrtAAlpha);
            double b1 = -2.0 * A * ((A - 1.0) + (A + 1.0) * cosW);
            double b2 = A * ((A + 1.0) + (A - 1.0) * cosW - twoSqrtAAlpha);
            double a0 = (A + 1.0) - (A - 1.0) * cosW + twoSqrtAAlpha;
            double a1 = 2.0 * ((A - 1.0) - (A + 1.0) * cosW);
            double a2 = (A + 1.0) - (A - 1.0) * cosW - twoSqrtAAlpha;

            return Normalize(b0, b1, b2, a0, a1, a2);
        }

        private static BiquadCoeffs Normalize(double b0, double b1, double b2, double a0, double a1, double a2)
        {
            double invA0 = 1.0 / a0;
            return new BiquadCoeffs
            {
                b0 = (float)(b0 * invA0),
                b1 = (float)(b1 * invA0),
                b2 = (float)(b2 * invA0),
                a1 = (float)(a1 * invA0),
                a2 = (float)(a2 * invA0),
            };
        }

        private static float StepBiquad(float x, in BiquadCoeffs c, ref BiquadState s)
        {
            float y = c.b0 * x + s.z1;
            s.z1 = c.b1 * x - c.a1 * y + s.z2;
            s.z2 = c.b2 * x - c.a2 * y;
            return y;
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            if (data == null || data.Length == 0 || channels <= 0) return;

            // Snapshot coefficients once per DSP block for lock-free thread safety
            BiquadCoeffs low = _lowC;
            BiquadCoeffs mid = _midC;
            BiquadCoeffs high = _highC;

            int chCount = channels < 8 ? channels : 8;
            float sumSq = 0f;
            float bassSq = 0f;
            float bassState = _bassEnvState;
            const float lpAlpha = 0.022f; // ~165Hz low-pass for kick/bass beat detection

            for (int i = 0; i < data.Length; i += channels)
            {
                float mono = 0f;
                for (int ch = 0; ch < chCount; ch++)
                {
                    float s = data[i + ch];
                    s = StepBiquad(s, in low, ref _lowS[ch]);
                    s = StepBiquad(s, in mid, ref _midS[ch]);
                    s = StepBiquad(s, in high, ref _highS[ch]);

                    // Gentle soft-clipping limiter so +12dB bass boost sounds warm and never harshly clips!
                    if (s > 0.96f) s = 0.96f + 0.04f * (float)Math.Tanh((s - 0.96f) * 8.0);
                    else if (s < -0.96f) s = -0.96f + 0.04f * (float)Math.Tanh((s + 0.96f) * 8.0);

                    data[i + ch] = s;
                    mono += s;
                }

                mono /= chCount;
                sumSq += mono * mono;
                bassState += lpAlpha * (mono - bassState);
                bassSq += bassState * bassState;
            }

            _bassEnvState = bassState;
            int frames = data.Length / channels;
            if (frames > 0)
            {
                _rmsEnergy = Mathf.Clamp01(Mathf.Sqrt(sumSq / frames) * 2.4f);
                _bassEnergy = Mathf.Clamp01(Mathf.Sqrt(bassSq / frames) * 4.2f);
            }
        }
    }
}
