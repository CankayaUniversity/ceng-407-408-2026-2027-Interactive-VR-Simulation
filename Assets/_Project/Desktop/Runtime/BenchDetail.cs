using System.Collections.Generic;
using UnityEngine;
using WorkplaceStudio.Core;

namespace WorkplaceStudio.Desktop
{
    // Working knobs, sockets and a live screen on the front of a modelled bench device. Sizes are metres on the front
    // panel as its viewer sees it: x to the right of the middle, y above the device's origin, z out of the panel's plane.
    public sealed class BenchDetail : MonoBehaviour
    {
        const int W = 400, H = 300, MeterW = 320, MeterH = 100;
        sealed class Knob { public Transform Cap; public EquipmentAction Up; }
        readonly List<Knob> knobs = new List<Knob>();
        readonly List<Object> owned = new List<Object>();
        Material cream, shade, ink, red;
        string kind, drawn;
        float front, drift;
        GameObject screen, lead, wake;
        Texture2D texture;
        Color32[] pixels;
        int w, h;

        public static BenchDetail Create(Transform device, string kind)
        {
            var detail = device.gameObject.AddComponent<BenchDetail>();
            detail.kind = kind; detail.Build();
            return detail;
        }

        void Build()
        {
            cream = Flat(new Color(.80f, .785f, .73f)); shade = Flat(new Color(.70f, .685f, .635f)); ink = Flat(new Color(.13f, .13f, .14f)); red = Flat(new Color(.62f, .07f, .07f));
            if (kind == BenchDevices.Supply)
            {
                front = .1225f;
                Dial(-.0475f, .0635f, .0118f, EquipmentAction.CurrentFineUp, EquipmentAction.CurrentFineDown);
                Dial(-.0205f, .0635f, .0118f, EquipmentAction.CurrentUp, EquipmentAction.CurrentDown);
                Dial(.0185f, .0635f, .0118f, EquipmentAction.VoltageFineUp, EquipmentAction.VoltageFineDown);
                Dial(.0485f, .0635f, .0118f, EquipmentAction.VoltageUp, EquipmentAction.VoltageDown);
                Zone("Power", EquipmentAction.TogglePower, -.034f, .0285f, .040f, .020f, .008f);
                Zone("Terminals", EquipmentAction.ToggleLoad, .028f, .022f, .064f, .026f, .022f);
                Screen(0, .1225f, .108f, .0338f, MeterW, MeterH);
                // The practice circuit: a small board in front of the supply with a red and a black lead.
                lead = new GameObject("Practice circuit"); lead.transform.SetParent(transform, false);
                Box(lead.transform, .028f, .004f, .031f, .05f, .003f, .024f, Flat(new Color(.10f, .33f, .20f)));
                Box(lead.transform, .028f, .009f, .031f, .022f, .007f, .008f, Flat(new Color(.72f, .58f, .38f)));
                Lead(lead.transform, red, new Vector3(.048f, .021f, .018f), new Vector3(.052f, .015f, .030f), new Vector3(.044f, .007f, .034f));
                Lead(lead.transform, ink, new Vector3(.006f, .021f, .018f), new Vector3(.002f, .015f, .030f), new Vector3(.012f, .007f, .034f));
            }
            else
            {
                front = .0632f;
                bool newer = GetComponent<MeshFilter>() is MeshFilter f && f.sharedMesh != null && f.sharedMesh.bounds.size.x > .315f;
                float k = newer ? .326f / .305f : 1, up = newer ? .012f : 0;
                var x = newer ? new[] { .047f, .084f, .118f } : new[] { .047f, .083f, .117f };
                float knobY = newer ? .086f : .058f;
                if (newer) Dial(x[0] * k, knobY, .0108f, EquipmentAction.VoltsDivUp, EquipmentAction.VoltsDivDown); else Dial(.0445f, .063f, .0125f, EquipmentAction.VoltsDivUp, EquipmentAction.VoltsDivDown);
                if (newer) Dial(x[2] * k, knobY, .0108f, EquipmentAction.SecDivUp, EquipmentAction.SecDivDown); else Dial(.1085f, .0625f, .0135f, EquipmentAction.SecDivUp, EquipmentAction.SecDivDown);
                float wide = newer ? .320f : .299f, high = newer ? .152f : .145f;
                float U(float u) => (u - .5f) * wide;
                float V(float v) => (1 - v) * high + .015f;
                Dial(U(newer ? .952f : .940f), V(newer ? .325f : .33f), .0078f, EquipmentAction.TriggerUp, EquipmentAction.TriggerDown);
                Zone("Autoset", EquipmentAction.AutoSet, U(newer ? .887f : .84f), V(newer ? .05f : .09f), .016f, .012f, .006f);
                Zone("CH 1", EquipmentAction.ToggleProbe, .047f, .030f, .022f, .024f, .020f);
                // The mains key of the real instrument sits on top, at the left.
                Box(transform, -wide * .40f, high + .021f, -.03f, .020f, .010f, .014f, ink).gameObject.AddComponent<DeviceControl>().Action = EquipmentAction.TogglePower;
                Screen(U(newer ? .203f : .2755f), V(newer ? .475f : .475f), wide * (newer ? .334f : .386f), high * (newer ? .545f : .615f), W, H);
                lead = new GameObject("Probe"); lead.transform.SetParent(transform, false);
                float comp = U(newer ? .37f : .57f);
                Turned(lead.transform, .047f, .030f, .012f, .0062f, .024f, shade);
                Lead(lead.transform, ink, new Vector3(.047f, .030f, .022f), new Vector3(.055f, .012f, .055f), new Vector3(.030f, .006f, .075f), new Vector3(comp + .004f, .010f, .05f), new Vector3(comp, V(.86f), .006f));
            }
        }

        Vector3 At(float x, float y, float z) => new Vector3(-x, y, front + z);
        Material Flat(Color color)
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Bench part" };
            material.SetColor("_BaseColor", color); owned.Add(material);
            return material;
        }
        // y is up and z out of the panel; the collider stays, so the part belongs to the device.
        Transform Box(Transform parent, float x, float y, float z, float sx, float sy, float sz, Material material)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            part.SetParent(parent, false); part.localPosition = At(x, y, z); part.localScale = new Vector3(sx, sy, sz);
            part.GetComponent<Renderer>().sharedMaterial = material;
            return part;
        }
        Transform Turned(Transform parent, float x, float y, float z, float radius, float length, Material material)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cylinder).transform;
            DestroyImmediate(part.GetComponent<Collider>());
            part.SetParent(parent, false); part.localPosition = At(x, y, z); part.localRotation = Quaternion.Euler(90, 0, 0);
            part.localScale = new Vector3(radius * 2, length / 2, radius * 2);
            part.GetComponent<Renderer>().sharedMaterial = material;
            return part;
        }
        void Lead(Transform parent, Material material, params Vector3[] points)
        {
            for (int i = 0; i + 1 < points.Length; i++)
            {
                Vector3 a = At(points[i].x, points[i].y, points[i].z), b = At(points[i + 1].x, points[i + 1].y, points[i + 1].z);
                var part = Turned(parent, 0, 0, 0, .0016f, Vector3.Distance(a, b) + .002f, material);
                part.localPosition = (a + b) / 2; part.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
            }
        }
        BoxCollider Zone(string label, EquipmentAction action, float x, float y, float sx, float sy, float depth)
        {
            var zone = new GameObject("Bench " + label);
            zone.transform.SetParent(transform, false); zone.transform.localPosition = At(x, y, depth / 2);
            var box = zone.AddComponent<BoxCollider>(); box.size = new Vector3(sx, sy, depth);
            zone.AddComponent<DeviceControl>().Action = action;
            return box;
        }
        // A turning cap over the modelled knob; its right half turns up and its left half turns down.
        void Dial(float x, float y, float radius, EquipmentAction up, EquipmentAction down)
        {
            const float length = .017f;
            Zone(up.ToString(), up, x + radius * .6f, y, radius * 1.2f, radius * 2.4f, length);
            Zone(down.ToString(), down, x - radius * .6f, y, radius * 1.2f, radius * 2.4f, length);
            var cap = new GameObject("Bench knob").transform;
            cap.SetParent(transform, false); cap.localPosition = At(x, y, 0);
            void Move(Transform part, float py, float pz) { part.SetParent(cap, false); part.localPosition = new Vector3(0, py, pz); }
            Move(Turned(cap, 0, 0, 0, radius, length * .9f, shade), 0, length * .45f);
            Move(Turned(cap, 0, 0, 0, radius * .86f, length, cream), 0, length * .5f);
            var mark = Box(cap, 0, 0, 0, radius * .22f, radius * .7f, .001f, ink); DestroyImmediate(mark.GetComponent<Collider>());
            Move(mark, radius * .45f, length + .0003f);
            knobs.Add(new Knob { Cap = cap, Up = up });
        }
        void Screen(float x, float y, float sx, float sy, int pixelsWide, int pixelsHigh)
        {
            w = pixelsWide; h = pixelsHigh; pixels = new Color32[w * h];
            texture = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Bench screen", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 }; owned.Add(texture);
            var material = Flat(Color.white); material.SetTexture("_BaseMap", texture);
            screen = GameObject.CreatePrimitive(PrimitiveType.Quad); screen.name = "Bench screen";
            DestroyImmediate(screen.GetComponent<Collider>());
            screen.transform.SetParent(transform, false); screen.transform.localPosition = At(x, y, .0022f);
            screen.transform.localRotation = Quaternion.Euler(0, 180, 0); screen.transform.localScale = new Vector3(sx, sy, 1);
            screen.GetComponent<Renderer>().sharedMaterial = material;
            // While the device is off, a click on its dark screen switches it on.
            wake = Zone("Dark screen", EquipmentAction.TogglePower, x, y, sx, sy, .004f).gameObject;
        }

        public void Step(EquipmentState s)
        {
            foreach (var knob in knobs) knob.Cap.localRotation = Quaternion.Euler(0, 0, Turn(knob.Up, s));
            if (lead.activeSelf != (s.LoadConnected || s.ProbeConnected)) lead.SetActive(!lead.activeSelf);
            if (screen.activeSelf != s.Powered) { screen.SetActive(s.Powered); wake.SetActive(!s.Powered); }
            if (!s.Powered) return;
            bool moving = kind == BenchDevices.Scope && s.ProbeConnected && !BenchDevices.Triggered(s);
            string now = string.Join("|", BenchDevices.Readout(kind, s));
            if (now == drawn && !(moving && Time.unscaledTime > drift + .08f)) return;
            drawn = now; drift = Time.unscaledTime;
            if (kind == BenchDevices.Supply) DrawMeters(s); else DrawTrace(s, moving);
            texture.SetPixels32(pixels); texture.Apply(true);
        }
        // The angle grows clockwise as the viewer sees it.
        static float Turn(EquipmentAction knob, EquipmentState s)
        {
            switch (knob)
            {
                case EquipmentAction.VoltageUp: return -135 + 270f * s.SetMillivolts / BenchDevices.MaximumMillivolts;
                case EquipmentAction.VoltageFineUp: return -135 + 27f * (s.SetMillivolts / 100 % 10);
                case EquipmentAction.CurrentUp: return -135 + 270f * s.LimitMilliamps / BenchDevices.MaximumMilliamps;
                case EquipmentAction.CurrentFineUp: return -135 + 27f * (s.LimitMilliamps / 10 % 10);
                case EquipmentAction.VoltsDivUp: return -75 + 30f * s.VoltsDivision;
                case EquipmentAction.SecDivUp: return -105 + 30f * s.TimeDivision;
                default: return s.TriggerMillivolts / 500f * 20 - 50;
            }
        }

        void Fill(int x, int y, int sx, int sy, Color32 color)
        {
            for (int j = Mathf.Max(0, y); j < Mathf.Min(h, y + sy); j++) for (int i = Mathf.Max(0, x); i < Mathf.Min(w, x + sx); i++) pixels[(h - 1 - j) * w + i] = color;
        }
        void Write(string text, int x, int y, int size, Color32 color) => EquipmentDisplay.DrawText(pixels, w, h, text, x, y, size, color);

        void DrawMeters(EquipmentState s)
        {
            Color32 dark = new Color32(14, 10, 11, 255), led = new Color32(255, 58, 44, 255), label = new Color32(170, 170, 172, 255);
            Fill(0, 0, w, h, dark);
            var o = BenchDevices.Output(s);
            var c = System.Globalization.CultureInfo.InvariantCulture;
            Digits((o.milliamps / 1000f).ToString("0.00", c), 14, 14, led); Write("A", 134, 44, 3, label);
            Digits((o.millivolts / 1000f).ToString("00.0", c), 172, 14, led); Write("V", 296, 44, 3, label);
            Write("LIMIT " + (s.LimitMilliamps / 1000f).ToString("0.00", c) + " A", 14, 82, 2, label);
            Write(o.limited ? "C.C." : "C.V.", 256, 82, 2, o.limited ? led : new Color32(70, 220, 110, 255));
        }
        // Seven-segment digits, 30 x 54 pixels.
        static readonly int[] Segments = { 0x3f, 0x06, 0x5b, 0x4f, 0x66, 0x6d, 0x7d, 0x07, 0x7f, 0x6f };
        void Digits(string text, int x, int y, Color32 color)
        {
            foreach (char c in text)
            {
                if (c == '.') { Fill(x - 4, y + 48, 6, 6, color); x += 6; continue; }
                int on = Segments[c - '0'];
                if ((on & 1) != 0) Fill(x + 4, y, 20, 6, color);
                if ((on & 2) != 0) Fill(x + 23, y + 4, 6, 20, color);
                if ((on & 4) != 0) Fill(x + 23, y + 30, 6, 20, color);
                if ((on & 8) != 0) Fill(x + 4, y + 48, 20, 6, color);
                if ((on & 16) != 0) Fill(x - 1, y + 30, 6, 20, color);
                if ((on & 32) != 0) Fill(x - 1, y + 4, 6, 20, color);
                if ((on & 64) != 0) Fill(x + 4, y + 24, 20, 6, color);
                x += 37;
            }
        }

        void DrawTrace(EquipmentState s, bool moving)
        {
            Color32 back = new Color32(16, 28, 46, 255), grid = new Color32(62, 84, 108, 255), axis = new Color32(104, 130, 156, 255), beam = new Color32(250, 226, 92, 255), text = new Color32(226, 236, 244, 255);
            Fill(0, 0, w, h, back);
            // Ten by eight divisions, 32 pixels each.
            const int div = 32, left = 40, top = 22;
            for (int i = 0; i <= 10; i++) for (int j = 0; j < 8 * div; j += i == 5 ? 1 : 4) Fill(left + i * div, top + j, 1, 1, i == 5 ? axis : grid);
            for (int i = 0; i <= 8; i++) for (int j = 0; j < 10 * div; j += i == 4 ? 1 : 4) Fill(left + j, top + i * div, 1, 1, i == 4 ? axis : grid);
            int ground = top + 6 * div;
            float perPixel = BenchDevices.SecondsPerDivision[s.TimeDivision] / (float)div, volts = BenchDevices.VoltsPerDivision[s.VoltsDivision];
            const float period = 1000000f / BenchDevices.ProbeHertz;
            float shift = moving ? Mathf.Repeat(Time.unscaledTime * 370f, period) : 0;
            int last = -1;
            for (int x = 0; x < 10 * div; x++)
            {
                bool high = s.ProbeConnected && Mathf.Repeat((x - 5 * div) * perPixel + shift + .001f, period) < period / 2;
                int y = ground - Mathf.RoundToInt((high ? BenchDevices.ProbeMillivolts : 0) / volts * div);
                int from = last < 0 ? y : Mathf.Min(last, y), to = last < 0 ? y : Mathf.Max(last, y); last = y;
                from = Mathf.Clamp(from, top, top + 8 * div); to = Mathf.Clamp(to, top, top + 8 * div);
                if (y < top && from == to) continue;
                Fill(left + x, from - 1, 2, to - from + 3, beam);
            }
            Write("1", 24, ground - 7, 2, beam);
            int level = ground - Mathf.RoundToInt(s.TriggerMillivolts / volts * div);
            if (level > top && level < top + 8 * div) Fill(left + 10 * div + 2, level - 1, 10, 3, text);
            Write(s.ProbeConnected ? moving ? "AUTO" : "TRIG D" : "NO PROBE", left, 4, 2, moving ? new Color32(255, 130, 90, 255) : text);
            Write("TDS", 330, 4, 2, grid);
            Write("CH1 " + BenchDevices.VoltsText(s), left, 283, 2, beam);
            Write("M " + BenchDevices.TimeText(s, "US"), 176, 283, 2, text);
            Write((s.TriggerMillivolts / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "V", 310, 283, 2, text);
        }
        void OnDestroy() { foreach (var item in owned) if (item != null) Destroy(item); }
    }
}
