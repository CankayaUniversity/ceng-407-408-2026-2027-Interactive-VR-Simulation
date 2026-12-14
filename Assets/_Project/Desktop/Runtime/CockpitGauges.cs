using System;
using System.Collections.Generic;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // The needles, the cards and the panel lights of a recognized cockpit. Angles are degrees clockwise as the pilot
    // sees them; a dial turns about the line from the pilot's eye through its own origin, so it stays flat to the eye
    // whatever way the model's own gauge faces.
    public sealed class CockpitGauges
    {
        sealed class Dial
        {
            public Transform Node;
            // Toward the eye, in the airframe's frame: a positive turn about it is clockwise for the pilot.
            public Vector3 Axis;
            public Quaternion Model;
            // A needle's clock angle in the model; a card turns from its model pose, so none.
            public float ModelAngle;
            public Func<CockpitReadings, double> Target;
        }
        readonly struct Glow
        {
            public readonly Material Material;
            public readonly string Property;
            public readonly Color Color;
            // The base colour (the face, the digits baked into its picture) goes dim with the glow.
            public readonly string FaceProperty;
            public readonly Color Face;
            public Glow(Material material, string property, Color color, string faceProperty, Color face)
            {
                Material = material; Property = property; Color = color; FaceProperty = faceProperty; Face = face;
            }
        }

        const string FirstNeedle = "Airspeed_needle0";
        readonly Transform airframe;
        readonly List<Dial> dials = new List<Dial>();
        readonly List<Glow> lights = new List<Glow>();
        // The renderers whose light slots hold a copy, with the materials they had.
        readonly List<KeyValuePair<Renderer, Material[]>> originals = new List<KeyValuePair<Renderer, Material[]>>();
        public bool HasNeedles { get; }

        internal CockpitGauges(Transform airframe, Transform environment, IReadOnlyDictionary<string, Transform> nodes, Vector3 eye, Vector3 up)
        {
            this.airframe = airframe;
            void Add(string name, bool needle, Func<CockpitReadings, double> target)
            {
                if (!nodes.TryGetValue(name, out var node)) return;
                dials.Add(new Dial
                {
                    Node = node, Target = target,
                    Axis = airframe.InverseTransformDirection((eye - node.position).normalized),
                    Model = Quaternion.Inverse(airframe.rotation) * node.rotation,
                    ModelAngle = needle ? ClockAngle(node, eye, up) : 0f,
                });
            }
            Add(FirstNeedle, true, r => CockpitDials.Airspeed(r.Knots));
            Add("Altimeter_needle0", true, r => CockpitDials.AltimeterLong(r.AltitudeFeet));
            Add("Altimeter_needle1", true, r => CockpitDials.AltimeterShort(r.AltitudeFeet));
            Add("VerticalSpeed_needle0", true, r => CockpitDials.VerticalSpeed(r.VerticalSpeedFpm));
            Add("Tachometer_needle0", true, r => CockpitDials.Tachometer(r.Rpm));
            Add("Heading_card", false, r => CockpitDials.HeadingCard(r.HeadingDegrees));
            Add("Attitude_card", false, r => CockpitDials.AttitudeCard(r.BankDegrees));
            Add("TurnCoordinator_symbol", false, r => CockpitDials.TurnSymbol(r.TurnRate));
            HasNeedles = nodes.ContainsKey(FirstNeedle);
            CollectLights(environment);
        }

        // The clock angle of the part's mesh vertex farthest from its origin, as seen from `eye` with `up` at 12 o'clock.
        public static float ClockAngle(Transform part, Vector3 eye, Vector3 up)
        {
            if (!Farthest(part, out var arm)) return 0f;
            var view = part.position - eye;
            // Seen from the eye the axis points at the viewer, and a positive turn about it is clockwise.
            var angle = Vector3.SignedAngle(Vector3.ProjectOnPlane(up, view), Vector3.ProjectOnPlane(arm, view), -view);
            return (angle % 360f + 360f) % 360f;
        }

        // The world vector from the part's origin to its mesh vertex farthest from it.
        internal static bool Farthest(Transform part, out Vector3 arm)
        {
            arm = Vector3.zero;
            var filter = part.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) filter = part.GetComponentInChildren<MeshFilter>(true);
            if (filter == null || filter.sharedMesh == null) return false;
            float best = -1f;
            foreach (var vertex in filter.sharedMesh.vertices)
            {
                var offset = filter.transform.TransformPoint(vertex) - part.position;
                if (offset.sqrMagnitude <= best) continue;
                best = offset.sqrMagnitude; arm = offset;
            }
            return best >= 0f;
        }

        public void Show(CockpitReadings readings)
        {
            foreach (var dial in dials)
            {
                var turn = Quaternion.AngleAxis((float)(dial.Target(readings) - dial.ModelAngle), dial.Axis);
                dial.Node.rotation = airframe.rotation * (turn * dial.Model);
            }
        }

        // Panel lights are the renderers whose material name starts with "Emit" (not the horizon haze): the stored
        // colour with the master on, black without it. The real model bakes the radio digits and the lamp colours into
        // the base colour as well as the emissive one, so a dark light has its face dimmed too. Only the light slots get
        // a copy of their own, so no other scene sharing the model's materials changes and the renderer's other
        // materials stay the model's; Release puts the originals back.
        void CollectLights(Transform environment)
        {
            foreach (var renderer in environment.GetComponentsInChildren<Renderer>(true))
            {
                var shared = renderer.sharedMaterials;
                Material[] swapped = null;
                for (int i = 0; i < shared.Length; i++)
                {
                    var original = shared[i];
                    if (!IsLight(original)) continue;
                    var property = original.HasProperty("emissiveFactor") ? "emissiveFactor" : original.HasProperty("_EmissionColor") ? "_EmissionColor" : null;
                    if (property == null) continue;
                    var face = original.HasProperty("baseColorFactor") ? "baseColorFactor" : original.HasProperty("_BaseColor") ? "_BaseColor" : null;
                    var material = new Material(original);
                    if (swapped == null) swapped = (Material[])shared.Clone();
                    swapped[i] = material;
                    lights.Add(new Glow(material, property, material.GetColor(property), face, face != null ? material.GetColor(face) : Color.black));
                }
                if (swapped == null) continue;
                renderer.sharedMaterials = swapped;
                originals.Add(new KeyValuePair<Renderer, Material[]>(renderer, shared));
            }
        }

        static bool IsLight(Material material) =>
            material != null && material.name.StartsWith("Emit", StringComparison.Ordinal) && material.name.IndexOf("Haze", StringComparison.Ordinal) < 0;

        // A dark light keeps this share of its face colour.
        const float DarkFace = .12f;

        public void SetLights(bool on)
        {
            foreach (var light in lights)
            {
                light.Material.SetColor(light.Property, on ? light.Color : Color.black);
                if (light.FaceProperty != null) light.Material.SetColor(light.FaceProperty, on ? light.Face : new Color(light.Face.r * DarkFace, light.Face.g * DarkFace, light.Face.b * DarkFace, light.Face.a));
            }
        }

        // The model's materials come back and the lights' own copies go.
        internal void Release()
        {
            foreach (var pair in originals) if (pair.Key != null) pair.Key.sharedMaterials = pair.Value;
            originals.Clear();
            foreach (var light in lights) if (light.Material != null) UnityEngine.Object.Destroy(light.Material);
            lights.Clear();
        }
    }
}
