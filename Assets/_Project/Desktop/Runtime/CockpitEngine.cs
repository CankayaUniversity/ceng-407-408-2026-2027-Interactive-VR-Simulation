using System;
using System.Collections.Generic;
using UnityEngine;
using WorkplaceStudio.Core;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Desktop
{
    // The synthesized sounds of the cockpit and the spinning propeller disc. It listens to the checklist session, lives
    // on the rig's GameObject while the lesson runs and takes its sources, clips, material and texture with it.
    public sealed class CockpitEngine : MonoBehaviour
    {
        const int SampleRate = 44100, TextureSize = 128;
        const float IdleRpm = 1000f, FullRpm = 2300f, StarterSeconds = .9f, RampSeconds = 1.5f, GyroSeconds = 3f;
        const float DiscRadius = .95f, DiscNose = .05f, DiscDegreesPerSecond = 2520f;
        const float IdleVolume = .32f, FullVolume = .55f, GyroHoldVolume = .06f;

        CockpitRig rig;
        AudioSource effects, engine, gyroHold;
        readonly List<Object> owned = new List<Object>();
        AudioClip engineLoop, starter, gyroUp, gyroLoop, click, friction;
        float rpm, idleAt = -1f, rampFrom, rampStart = -1f, gyroLoopAt = -1f;

        public AudioSource EngineSource => engine;
        public Transform PropDisc { get; private set; }
        // 0 = stopped: silent, the disc hidden. The sound is pitched by the revolutions and gets louder with them.
        public float Rpm
        {
            get => rpm;
            set { idleAt = -1f; rampStart = -1f; Apply(value); }
        }

        public static CockpitEngine Attach(CockpitRig rig, Transform aircraft)
        {
            var engine = rig.gameObject.AddComponent<CockpitEngine>();
            engine.Build(rig, aircraft);
            return engine;
        }

        public void Click() => Play(click, .3f);
        public void Friction() => Play(friction, .3f);
        public void Starter() => Play(starter, .5f);
        public void GyroSpinUp()
        {
            Play(gyroUp, .12f);
            gyroLoopAt = Time.time + GyroSeconds;
        }

        // Back to the cold start: no engine, no whine, no pending change.
        public void Silence()
        {
            idleAt = rampStart = gyroLoopAt = -1f;
            Apply(0);
            if (gyroHold != null) gyroHold.Stop();
            if (effects != null) effects.Stop();
        }

        void Build(CockpitRig owner, Transform aircraft)
        {
            rig = owner;
            var random = new System.Random(27);
            engineLoop = MakeFrom("Engine loop", 2f, EngineSamples(random));
            starter = Make("Starter", StarterSeconds, StarterSample);
            gyroUp = Make("Gyro spin-up", GyroSeconds, t => Sweep(t, GyroSeconds, 180f, 900f) * .5f * Mathf.Clamp01((GyroSeconds - t) / .2f));
            gyroLoop = Make("Gyro hold", 1f, t => Mathf.Sin(2 * Mathf.PI * 900f * t));
            click = Make("Cockpit click", .025f, t => Mathf.Sin(2 * Mathf.PI * 1800f * t) * Mathf.Exp(-t * 220f) * .8f);
            friction = MakeFrom("Cockpit friction", .16f, FrictionSamples(random));
            effects = Source(false, 1f, null);
            engine = Source(true, 0f, engineLoop);
            gyroHold = Source(true, GyroHoldVolume, gyroLoop);
            BuildDisc(aircraft);
            rig.Session.Performed += OnPerformed;
        }

        AudioSource Source(bool loop, float volume, AudioClip clip)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false; source.spatialBlend = 0; source.loop = loop; source.volume = volume; source.clip = clip;
            return source;
        }

        AudioClip Make(string name, float seconds, Func<float, float> sample) => MakeFrom(name, seconds, count =>
        {
            var data = new float[count];
            for (int i = 0; i < count; i++) data[i] = Mathf.Clamp(sample(i / (float)SampleRate), -1f, 1f);
            return data;
        });

        AudioClip MakeFrom(string name, float seconds, Func<int, float[]> data)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt(SampleRate * seconds));
            var clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(data(count), 0);
            owned.Add(clip);
            return clip;
        }

        // Four cylinders at 1000 RPM fire at 33.3 Hz. The loop is 2 s long, so the pitch is snapped to 33.5 Hz (67 whole
        // cycles): the loop point has no click. Six harmonics at 1/n, low-passed noise at about 10 % of the tone's
        // level and a slow swell. The noise runs 0.1 s past the loop and that tail is crossfaded into the head, so the
        // filter's state at the end carries on into the start (it used to begin at 0 and end anywhere: a tick).
        static Func<int, float[]> EngineSamples(System.Random random) => count =>
        {
            const float Fundamental = 33.5f, NoiseWeight = .3f;
            int fade = SampleRate / 10;
            var noise = new float[count + fade];
            float low = 0;
            for (int i = 0; i < 4000; i++) low += ((float)random.NextDouble() * 2 - 1 - low) * .05f;
            for (int i = 0; i < noise.Length; i++)
            {
                low += ((float)random.NextDouble() * 2 - 1 - low) * .05f;
                noise[i] = low;
            }
            var data = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate, tone = 0;
                for (int n = 1; n <= 6; n++) tone += Mathf.Sin(2 * Mathf.PI * Fundamental * n * t) / n;
                float grain = noise[i];
                if (i < fade)
                {
                    // Equal power: the head fades in from the tail's continuation, which is the last sample's neighbour.
                    float k = i / (float)fade * Mathf.PI / 2;
                    grain = noise[i] * Mathf.Sin(k) + noise[count + i] * Mathf.Cos(k);
                }
                float swell = 1 + .06f * Mathf.Sin(2 * Mathf.PI * 3f * t);
                data[i] = Mathf.Clamp((tone * .3f + grain * NoiseWeight) * swell, -1f, 1f);
            }
            return data;
        };

        static float StarterSample(float t)
        {
            float hum = Sweep(t, StarterSeconds, 380f, 520f);
            float rattle = .5f + .5f * Mathf.Sin(2 * Mathf.PI * 6f * t);
            return hum * (.35f + .35f * rattle) * Mathf.Clamp01(t / .03f) * Mathf.Clamp01((StarterSeconds - t) / .08f);
        }

        // A tone whose frequency runs linearly from `from` to `to` over `length`: the phase is the integral.
        static float Sweep(float t, float length, float from, float to) =>
            Mathf.Sin(2 * Mathf.PI * (from * t + (to - from) * t * t / (2 * length)));

        // 160 ms of band-limited noise: a one-pole low pass minus a slower one, shaped by an envelope.
        static Func<int, float[]> FrictionSamples(System.Random random) => count =>
        {
            var data = new float[count];
            float fast = 0, slow = 0;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate, white = (float)random.NextDouble() * 2 - 1;
                fast += (white - fast) * .35f;
                slow += (white - slow) * .04f;
                float envelope = Mathf.Clamp01(t / .01f) * Mathf.Clamp01((.16f - t) / .06f);
                data[i] = (fast - slow) * envelope * .7f;
            }
            return data;
        };

        void BuildDisc(Transform aircraft)
        {
            var airframe = rig.Airframe;
            var template = airframe.GetComponentInChildren<Renderer>(true);
            var mesh = GameObject.CreatePrimitive(PrimitiveType.Quad);
            mesh.name = "Prop disc";
            Destroy(mesh.GetComponent<Collider>());
            var texture = BladeTexture();
            owned.Add(texture);
            var material = DetailMaterials.Clear(template != null ? template.sharedMaterial : null, new Color(.08f, .08f, .08f, .22f), .6f, owned, "Prop disc");
            foreach (var property in new[] { "baseColorTexture", "_BaseMap", "_MainTex" })
                if (material.HasProperty(property)) material.SetTexture(property, texture);
            var renderer = mesh.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var disc = mesh.transform;
            disc.SetParent(aircraft, false);
            disc.position = NoseCentre();
            disc.rotation = Quaternion.LookRotation(rig.Forward, rig.Up);
            disc.localScale = Vector3.one * (2f * DiscRadius / Mathf.Max(1e-4f, aircraft.lossyScale.x));
            PropDisc = disc;
            mesh.SetActive(false);
        }

        // The middle of the vertices within 5 cm of the foremost one, drawn back by 5 cm. A mesh that cannot be read
        // gives its box corners instead.
        Vector3 NoseCentre()
        {
            var forward = rig.Forward;
            var points = new List<Vector3>();
            foreach (var filter in rig.Airframe.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (mesh == null) continue;
                if (mesh.isReadable)
                    foreach (var vertex in mesh.vertices) points.Add(filter.transform.TransformPoint(vertex));
                else
                {
                    var box = filter.GetComponent<Renderer>() != null ? filter.GetComponent<Renderer>().bounds : new Bounds(filter.transform.position, Vector3.zero);
                    for (int i = 0; i < 8; i++)
                        points.Add(box.center + Vector3.Scale(box.extents, new Vector3(i % 2 == 0 ? 1 : -1, i / 2 % 2 == 0 ? 1 : -1, i / 4 == 0 ? 1 : -1)));
                }
            }
            if (points.Count == 0) return rig.Airframe.position;
            float front = float.NegativeInfinity;
            foreach (var p in points) front = Mathf.Max(front, Vector3.Dot(p, forward));
            var sum = Vector3.zero;
            int count = 0;
            foreach (var p in points)
                if (Vector3.Dot(p, forward) >= front - DiscNose) { sum += p; count++; }
            return sum / count - forward * DiscNose;
        }

        // 128 px: two opposite blades fade out toward the rim; the rest of the disc is a faint blur.
        static Texture2D BladeTexture()
        {
            var texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false) { name = "Prop disc", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[TextureSize * TextureSize];
            for (int y = 0; y < TextureSize; y++)
                for (int x = 0; x < TextureSize; x++)
                {
                    float dx = (x + .5f) / TextureSize * 2 - 1, dy = (y + .5f) / TextureSize * 2 - 1, r = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = 0;
                    if (r <= 1f)
                    {
                        // The distance to the blade line through the centre, widest at the tip.
                        float across = Mathf.Abs(dx * .5f - dy * .866f), blade = across < .07f + .05f * r ? 1f : 0f;
                        alpha = Mathf.Clamp01((r < .08f ? 1f : blade) * (1f - r * .35f) + (1f - blade) * .25f) * Mathf.Clamp01((1f - r) / .06f);
                    }
                    pixels[y * TextureSize + x] = new Color(1, 1, 1, alpha);
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        void OnPerformed(EquipmentEvent e)
        {
            if (e.EquipmentId != CockpitChecklist.EquipmentId) return;
            switch (e.Action)
            {
                case EquipmentAction.Reset: Silence(); break;
                case EquipmentAction.MasterOn: Click(); GyroSpinUp(); break;
                case EquipmentAction.StartEngine: Starter(); idleAt = Time.time + StarterSeconds; break;
                case EquipmentAction.FullThrottle: Friction(); rampFrom = Mathf.Max(rpm, IdleRpm); rampStart = Time.time; break;
                case EquipmentAction.FlapsTakeoff: Click(); break;
                case EquipmentAction.SetParkingBrake:
                case EquipmentAction.ReleaseParkingBrake:
                case EquipmentAction.FuelBoth:
                case EquipmentAction.MixtureRich:
                case EquipmentAction.CarbHeatCold:
                case EquipmentAction.TrimTakeoff: Friction(); break;
            }
        }

        void Play(AudioClip clip, float volume)
        {
            if (clip != null && effects != null && isActiveAndEnabled) effects.PlayOneShot(clip, volume);
        }

        void Apply(float revolutions)
        {
            rpm = Mathf.Max(0, revolutions);
            bool running = rpm > 0;
            if (PropDisc != null) PropDisc.gameObject.SetActive(running);
            if (!running)
            {
                if (engine.isPlaying) engine.Stop();
                return;
            }
            engine.pitch = rpm / IdleRpm;
            engine.volume = Mathf.Lerp(IdleVolume, FullVolume, Mathf.Clamp01((rpm - IdleRpm) / (FullRpm - IdleRpm)));
            if (!engine.isPlaying) engine.Play();
        }

        // Scaled time throughout, like the flight: the delays and the ramp follow Time.timeScale.
        void Update()
        {
            if (idleAt >= 0 && Time.time >= idleAt) { idleAt = -1f; Apply(IdleRpm); }
            if (rampStart >= 0)
            {
                float k = Mathf.Clamp01((Time.time - rampStart) / RampSeconds);
                Apply(Mathf.Lerp(rampFrom, FullRpm, k));
                if (k >= 1f) rampStart = -1f;
            }
            if (gyroLoopAt >= 0 && Time.time >= gyroLoopAt) { gyroLoopAt = -1f; gyroHold.Play(); }
            if (rpm > 0 && PropDisc != null) PropDisc.Rotate(0, 0, DiscDegreesPerSecond * Time.deltaTime, Space.Self);
        }

        void OnDestroy()
        {
            if (rig != null && rig.Session != null) rig.Session.Performed -= OnPerformed;
            foreach (var source in new[] { effects, engine, gyroHold })
                if (source != null) { source.Stop(); Destroy(source); }
            if (PropDisc != null) Destroy(PropDisc.gameObject);
            foreach (var item in owned) if (item != null) Destroy(item);
            owned.Clear();
        }
    }
}
