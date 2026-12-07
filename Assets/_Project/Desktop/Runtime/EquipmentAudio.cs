using System;
using System.Collections.Generic;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Quiet, locally synthesised equipment sounds. No audio files or network sources:
    // short soft tones for controls, a low motor hum while the bed moves, and alarms
    // or calls that repeat every few seconds instead of sounding continuously.
    public sealed class EquipmentAudio : MonoBehaviour
    {
        const int SampleRate = 44100;
        const float AlarmInterval = 4f, CallInterval = 6f, PumpTickInterval = 2.5f, MotorVolume = .22f;

        EquipmentRig rig;
        AudioSource effects, motor;
        readonly List<AudioClip> clips = new List<AudioClip>();
        readonly Dictionary<string, float> nextRepeat = new Dictionary<string, float>(StringComparer.Ordinal);
        AudioClip click, keyHigh, keyLow, powerOn, powerOff, runStart, runStop, doorOpen, doorClose, setClick, error, confirm, alarm, chime, pumpTick, motorLoop;

        public static EquipmentAudio Create(EquipmentRig rig)
        {
            var audio = rig.gameObject.AddComponent<EquipmentAudio>();
            audio.Initialize(rig);
            return audio;
        }

        void Initialize(EquipmentRig owner)
        {
            rig = owner;
            BuildClips();
            effects = gameObject.AddComponent<AudioSource>();
            effects.playOnAwake = false; effects.spatialBlend = 0; effects.volume = 1;
            motor = gameObject.AddComponent<AudioSource>();
            motor.playOnAwake = false; motor.spatialBlend = 0; motor.loop = true; motor.volume = 0; motor.clip = motorLoop;
            rig.Session.Performed += OnPerformed;
            rig.Session.Rejected += OnRejected;
        }

        void Play(AudioClip clip, float volume)
        {
            if (clip != null && effects != null && isActiveAndEnabled) effects.PlayOneShot(clip, volume);
        }

        void OnRejected(EquipmentRejection rejection) => Play(error, .3f);

        void OnPerformed(EquipmentEvent evt)
        {
            var a = evt.After;
            switch (evt.Action)
            {
                case EquipmentAction.RaiseBackrest:
                case EquipmentAction.LowerBackrest:
                case EquipmentAction.ToggleRail: Play(click, .35f); break; // the motor hum follows the movement
                case EquipmentAction.TogglePower: Play(a.Powered ? powerOn : powerOff, .25f); break;
                case EquipmentAction.ToggleRun: Play(a.Running ? runStart : runStop, .25f); break;
                case EquipmentAction.ToggleDoor: Play(a.DoorOpen ? doorOpen : doorClose, .4f); break;
                case EquipmentAction.ToggleSet: Play(setClick, .35f); break;
                case EquipmentAction.IncreaseRate: Play(keyHigh, .22f); break;
                case EquipmentAction.DecreaseRate: Play(keyLow, .22f); break;
                case EquipmentAction.SilenceAlarm:
                case EquipmentAction.Acknowledge: Play(confirm, .25f); break;
                case EquipmentAction.Reset: Play(keyLow, .2f); break;
                // StartAlarmDemo and Call are heard through the repeating alarm/chime below.
            }
        }

        void Update()
        {
            if (rig == null || rig.Session == null) return;
            float now = Time.unscaledTime;
            foreach (var device in rig.Definitions)
            {
                var s = rig.Session.Read(device.id);
                AudioClip clip = null; float volume = 0, interval = 0; bool immediate = true;
                if (device.kind == "monitor" && s.Powered && s.Alarm != null && !s.AlarmSilenced) { clip = alarm; volume = .26f; interval = AlarmInterval; }
                else if (device.kind == "call" && s.CallActive) { clip = chime; volume = .3f; interval = CallInterval; }
                else if (device.kind == "pump" && s.Running) { clip = pumpTick; volume = .1f; interval = PumpTickInterval; immediate = false; }
                if (clip == null) { nextRepeat.Remove(device.id); continue; }
                if (!nextRepeat.TryGetValue(device.id, out float due))
                {
                    due = immediate ? now : now + interval;
                    nextRepeat[device.id] = due;
                }
                if (now < due) continue;
                Play(clip, volume);
                nextRepeat[device.id] = now + interval;
            }

            // Fade the motor hum in and out with the bed's movement.
            float target = rig.MotorMoving ? MotorVolume : 0;
            motor.volume = Mathf.MoveTowards(motor.volume, target, Time.unscaledDeltaTime * 2f);
            if (motor.volume > 0 && !motor.isPlaying) motor.Play();
            else if (motor.volume <= 0 && motor.isPlaying) motor.Stop();
        }

        void OnDestroy()
        {
            if (rig != null && rig.Session != null)
            {
                rig.Session.Performed -= OnPerformed;
                rig.Session.Rejected -= OnRejected;
            }
            foreach (var clip in clips) if (clip != null) Destroy(clip);
            clips.Clear();
        }

        // ---- Synthesis -------------------------------------------------------------

        void BuildClips()
        {
            var noise = new System.Random(7);
            float Noise() => (float)(noise.NextDouble() * 2 - 1);

            click = Make("Button click", .035f, t => Noise() * Mathf.Exp(-t * 320) * .45f + Sine(t, 2300) * Mathf.Exp(-t * 180) * .35f);
            keyHigh = Make("Key beep high", .06f, t => Sine(t, 1250) * Envelope(t, .06f) * .45f);
            keyLow = Make("Key beep low", .06f, t => Sine(t, 990) * Envelope(t, .06f) * .45f);
            powerOn = Make("Power on", .24f, t => Note(t, 0, .1f, 880) + Note(t, .12f, .1f, 1320));
            powerOff = Make("Power off", .24f, t => Note(t, 0, .1f, 1320) + Note(t, .12f, .1f, 880));
            runStart = Make("Run start", .2f, t => Note(t, 0, .07f, 1047) + Note(t, .11f, .07f, 1047));
            runStop = Make("Run stop", .14f, t => Note(t, 0, .12f, 784));
            doorOpen = Make("Door open", .16f, t => Latch(t, 0, Noise) + Thump(t, .025f, 150));
            doorClose = Make("Door close", .16f, t => Thump(t, 0, 120) + Latch(t, .05f, Noise));
            setClick = Make("Set click", .16f, t => Latch(t, 0, Noise) + Latch(t, .09f, Noise));
            error = Make("Not allowed", .26f, t => Soft(t, 0, .11f, 392) + Soft(t, .13f, .11f, 311));
            confirm = Make("Confirm", .2f, t => Note(t, 0, .08f, 784) + Note(t, .1f, .09f, 1047));
            // Three gentle rising tones, similar in spirit to a medium-priority monitor alarm.
            alarm = Make("Monitor alarm", .7f, t => Soft(t, 0, .16f, 523) + Soft(t, .22f, .16f, 659) + Soft(t, .44f, .16f, 784));
            // Two-tone "ding-dong" nurse-call chime.
            chime = Make("Nurse call chime", 1.5f, t => Bell(t, 0, 659) + Bell(t, .45f, 523));
            pumpTick = Make("Pump motor", .09f, t => (Sine(t, 180) * .6f + Noise() * .15f) * Envelope(t, .09f, .01f, .05f) * .4f);
            // One second loops seamlessly: every partial completes whole cycles and the noise is filtered.
            float filtered = 0;
            motorLoop = Make("Bed motor", 1f, t =>
            {
                filtered += (Noise() - filtered) * .04f;
                float wobble = 1 + .08f * Mathf.Sin(2 * Mathf.PI * 6 * t);
                return (Sine(t, 110) * .45f + Sine(t, 220) * .2f + Sine(t, 330) * .06f + filtered * .5f) * wobble * .5f;
            });
        }

        AudioClip Make(string name, float seconds, Func<float, float> sample)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt(SampleRate * seconds));
            var data = new float[count];
            for (int i = 0; i < count; i++) data[i] = Mathf.Clamp(sample(i / (float)SampleRate), -1f, 1f);
            var clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(data, 0);
            clips.Add(clip);
            return clip;
        }

        static float Sine(float t, float frequency) => Mathf.Sin(2 * Mathf.PI * frequency * t);

        static float Envelope(float t, float length, float attack = .005f, float release = .03f)
        {
            if (t < 0 || t > length) return 0;
            if (t < attack) return t / attack;
            return Mathf.Clamp01((length - t) / release);
        }

        // A short pure tone for device keys.
        static float Note(float t, float start, float length, float frequency) =>
            Sine(t - start, frequency) * Envelope(t - start, length) * .45f;

        // A rounder tone with a quiet second harmonic and slow edges, used for alarms.
        static float Soft(float t, float start, float length, float frequency)
        {
            float local = t - start;
            return (Sine(local, frequency) + .25f * Sine(local, frequency * 2)) * Envelope(local, length, .02f, .06f) * .38f;
        }

        static float Bell(float t, float start, float frequency)
        {
            float local = t - start;
            if (local < 0) return 0;
            float attack = Mathf.Clamp01(local / .004f);
            return (Sine(local, frequency) + .3f * Sine(local, frequency * 2.01f) + .1f * Sine(local, frequency * 3.02f)) * Mathf.Exp(-local * 3.5f) * attack * .35f;
        }

        static float Latch(float t, float start, Func<float> noise)
        {
            float local = t - start;
            if (local < 0 || local > .03f) return 0;
            return (noise() * .5f + Sine(local, 1800) * .3f) * Mathf.Exp(-local * 260);
        }

        static float Thump(float t, float start, float frequency)
        {
            float local = t - start;
            if (local < 0) return 0;
            return Sine(local, frequency) * Mathf.Exp(-local * 32) * Mathf.Clamp01(local / .003f) * .55f;
        }
    }
}
