using System.Collections.Generic;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // The microphone for talking with Piko: while it is on, it listens and hands over each thing the learner says as a
    // 16 kHz WAV, cut where they stop talking. Quiet room noise is learned and ignored. While Piko speaks or thinks it
    // is held, so he does not hear himself.
    sealed class PikoMicrophone
    {
        public const int Rate = 16000;
        const int Frame = Rate / 50;                         // 20 ms
        const float MinimumLevel = .012f, Above = 2.5f;
        float loudest, loudestSince;
        const int StartFrames = 8, EndFrames = 40, PreRollFrames = 15, ShortestFrames = 20, LongestFrames = 50 * 10;

        AudioClip clip;
        string device;
        int read;
        float floor = .005f;
        readonly List<float> pending = new List<float>();
        readonly Queue<float[]> preRoll = new Queue<float[]>();
        readonly List<float> speech = new List<float>();
        int loud, quiet, calibrating;
        bool speaking;

        public bool On => clip != null;
        public bool Speaking => speaking;
        public bool Held { get; set; }
        public float Level { get; private set; }

        public static bool Available => Microphone.devices != null && Microphone.devices.Length > 0;

        public bool Start()
        {
            if (On) return true;
            if (!Available) return false;
            // The microphone Windows uses by default (a headset when one is chosen in Sound settings) first; one that
            // gives only silence (muted, switched off) is replaced by the next after two seconds.
            tried = -1;
            return Open(null);
        }

        int tried, silentFrames;
        public string DeviceName => device ?? "default";

        bool Open(string name)
        {
            if (clip != null) { Microphone.End(device); Object.Destroy(clip); clip = null; }
            device = name;
            clip = Microphone.Start(device, true, 20, Rate);
            Debug.Log("Piko microphone: listening on " + (device ?? "the Windows default") + " (all: " + string.Join(", ", Microphone.devices) + ")");
            loudest = 0; loudestSince = Time.realtimeSinceStartup; silentFrames = 0;
            read = 0; Reset();
            // The first second only learns how loud the room is.
            calibrating = 50; floor = 0; recent.Clear();
            return clip != null;
        }

        public void Stop()
        {
            if (clip != null) { Microphone.End(device); Object.Destroy(clip); }
            clip = null; Reset();
        }

        void Reset()
        {
            pending.Clear(); preRoll.Clear(); speech.Clear();
            loud = quiet = 0; speaking = false; Level = 0;
        }

        // Called every frame: a finished utterance as WAV bytes, or null.
        public byte[] Poll()
        {
            if (clip == null) return null;
            int position = Microphone.GetPosition(device);
            if (position < 0 || position == read) return null;
            int count = position >= read ? position - read : clip.samples - read + position;
            var samples = new float[count];
            if (position >= read) clip.GetData(samples, read);
            else
            {
                var tail = new float[clip.samples - read]; clip.GetData(tail, read);
                var head = new float[position]; if (position > 0) clip.GetData(head, 0);
                tail.CopyTo(samples, 0); head.CopyTo(samples, tail.Length);
            }
            read = position;
            if (Held) { Reset(); return null; }
            pending.AddRange(samples);
            byte[] finished = null;
            while (pending.Count >= Frame && finished == null)
            {
                var frame = pending.GetRange(0, Frame).ToArray();
                pending.RemoveRange(0, Frame);
                finished = Take(frame);
            }
            return finished;
        }

        // The room's level: a low point (the 20th percentile) of the last three seconds, so steady noise and short
        // sounds (a fan, the monitor's beeps) do not count as someone talking.
        readonly Queue<float> recent = new Queue<float>();
        readonly List<float> sorted = new List<float>();
        int voicedFrames, frameCount;

        float RoomLevel(float level)
        {
            if (level < 1e-5f) return floor;   // the microphone's first silent buffers say nothing about the room
            recent.Enqueue(level);
            while (recent.Count > 150) recent.Dequeue();
            if (frameCount++ % 10 != 0 && floor > 0) return floor;
            if (recent.Count == 0) return floor;
            sorted.Clear(); sorted.AddRange(recent); sorted.Sort();
            return sorted[sorted.Count / 5];
        }

        // A high-pass filter (300 Hz, second order) for measuring loudness only: speech is above it, the hum of a fan,
        // a motor or a computer is below it and does not keep the microphone "hearing" forever.
        double x1, x2, y1, y2;
        static readonly double[] HighPass = MakeHighPass(300, Rate);

        static double[] MakeHighPass(double cutoff, double rate)
        {
            double w = 2 * Mathf.PI * cutoff / rate, alpha = System.Math.Sin(w) / (2 * .7071), cos = System.Math.Cos(w), a0 = 1 + alpha;
            return new[] { (1 + cos) / 2 / a0, -(1 + cos) / a0, (1 + cos) / 2 / a0, -2 * cos / a0, (1 - alpha) / a0 };
        }

        byte[] Take(float[] frame)
        {
            double sum = 0;
            var h = HighPass;
            foreach (var s in frame)
            {
                double y = h[0] * s + h[1] * x1 + h[2] * x2 - h[3] * y1 - h[4] * y2;
                x2 = x1; x1 = s; y2 = y1; y1 = y;
                sum += y * y;
            }
            float level = Mathf.Sqrt((float)(sum / frame.Length));
            silentFrames = level < 1e-6f ? silentFrames + 1 : -100000;
            if (silentFrames > 100 && tried + 1 < Microphone.devices.Length)
            {
                Debug.Log("Piko microphone: " + (device ?? "the default microphone") + " gives only silence (muted?), trying the next one.");
                tried++;
                Open(Microphone.devices[tried]);
                return null;
            }
            Level = level;
            loudest = Mathf.Max(loudest, level);
            if (Time.realtimeSinceStartup - loudestSince > 5)
            {
                Debug.Log("Piko microphone: loudest " + loudest.ToString("0.000") + " in 5 s, speech above " + Mathf.Max(MinimumLevel, floor * Above).ToString("0.000"));
                loudest = 0; loudestSince = Time.realtimeSinceStartup;
            }
            floor = RoomLevel(level);
            if (calibrating > 0)
            {
                if (--calibrating == 0) Debug.Log("Piko microphone: room level " + floor.ToString("0.0000") + ", speech above " + Mathf.Max(MinimumLevel, floor * Above).ToString("0.0000"));
                return null;
            }
            float threshold = Mathf.Max(MinimumLevel, floor * Above);
            bool voice = level > threshold;
            if (!speaking)
            {
                preRoll.Enqueue(frame);
                while (preRoll.Count > PreRollFrames) preRoll.Dequeue();
                loud = voice ? loud + 1 : 0;
                if (loud < StartFrames) return null;
                speaking = true; quiet = 0; voicedFrames = loud; speech.Clear();
                foreach (var f in preRoll) speech.AddRange(f);
                preRoll.Clear();
                return null;
            }
            speech.AddRange(frame);
            if (voice) voicedFrames++;
            quiet = voice ? 0 : quiet + 1;
            int frames = speech.Count / Frame;
            if (quiet < EndFrames && frames < LongestFrames) return null;
            speaking = false; loud = 0;
            // Too little talking in it (beeps, a knock, a cough) is not a question.
            int spoken = frames - quiet - PreRollFrames;
            bool talk = voicedFrames >= ShortestFrames && voicedFrames >= .35f * Mathf.Max(1, spoken);
            if (!talk) { speech.Clear(); return null; }
            // The silence after the last word is not sent: whisper is quicker on less sound.
            int keep = Mathf.Max(0, speech.Count - Mathf.Max(0, quiet - 10) * Frame);
            var pcm = new byte[keep * 2];
            for (int i = 0; i < keep; i++)
            {
                short value = (short)Mathf.Clamp(speech[i] * 32767f, short.MinValue, short.MaxValue);
                pcm[2 * i] = (byte)value; pcm[2 * i + 1] = (byte)(value >> 8);
            }
            speech.Clear();
            return PikoSpeech.Wav(pcm, Rate);
        }
    }
}
