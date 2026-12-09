using UnityEngine;

namespace WorkplaceStudio.Desktop
{
    internal sealed partial class RoomRepairs
    {
        static void ReplaceWashStation(Transform modelRoot, Transform original, Transform waste)
        {
            var position = modelRoot.InverseTransformPoint(original.position) + Vector3.left * .14f;
            Material template = DetailMaterials.FindTemplate(original);
            original.Find("Sanitizer dispenser")?.gameObject.SetActive(false);
            original.gameObject.SetActive(false);

            var station = new GameObject("Nursing workstation").AddComponent<RoomRepairs>();
            var desk = station.transform;
            desk.SetParent(modelRoot, false);
            desk.localPosition = position;
            desk.localRotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            var kit = new PartKit(template, station.owned);
            BuildDesk(kit, desk, station);

            if (waste == null) return;
            // The side wall is behind the desk, with the existing bins to the left of the seated user.
            float floor = modelRoot.InverseTransformPoint(waste.position).y;
            waste.position = modelRoot.TransformPoint(new Vector3(position.x - .15f, floor, position.z - 1.43f));
            waste.rotation = modelRoot.rotation * desk.localRotation;
        }

        static void BuildDesk(PartKit kit, Transform desk, RoomRepairs station)
        {
            const float Top = .76f;
            var laminate = kit.Lit(new Color(.87f, .89f, .87f), .42f, "Workstation laminate");
            var steel = kit.Lit(new Color(.52f, .57f, .59f), .45f, "Powder-coated desk frame");
            var graphite = kit.Lit(new Color(.085f, .10f, .12f), .62f, "Graphite computer housing");
            var dark = kit.Lit(new Color(.033f, .040f, .053f), .58f, "Keyboard and monitor trim");
            var indicator = kit.Lit(new Color(.10f, .63f, .50f), .35f, "Power indicator");

            kit.Box("Workstation desktop", desk, new Vector3(1.24f, .035f, .63f), .015f, laminate, new Vector3(0, Top - .0175f, 0));
            foreach (float x in new[] { -.555f, .555f })
                foreach (float z in new[] { -.255f, .255f })
                    kit.Box("Workstation leg", desk, new Vector3(.045f, Top - .03f, .045f), .006f, steel, new Vector3(x, (Top - .03f) * .5f, z));
            kit.Box("Workstation back brace", desk, new Vector3(1.12f, .12f, .026f), .008f, steel, new Vector3(0, .653f, -.254f));

            var monitor = kit.Group("Workstation monitor", desk, new Vector3(.035f, Top, -.135f), Quaternion.Euler(0, -16, 0));
            kit.Box("Monitor base", monitor, new Vector3(.228f, .021f, .158f), .016f, graphite, new Vector3(0, .012f, .006f));
            kit.Box("Monitor riser", monitor, new Vector3(.056f, .182f, .048f), .013f, steel, new Vector3(0, .103f, -.065f));
            kit.Box("Monitor back cover", monitor, new Vector3(.34f, .23f, .028f), .012f, graphite, new Vector3(0, .284f, -.046f));
            kit.Box("Monitor bezel", monitor, new Vector3(.548f, .326f, .037f), .010f, graphite, new Vector3(0, .286f, -.015f));
            var screen = WorkstationScreen();
            station.owned.Add(screen);
            var display = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Workstation screen material" };
            display.SetTexture("_BaseMap", screen);
            station.owned.Add(display);
            kit.Part("Workstation screen", monitor, PartKit.Quad(.526f, .296f), display, new Vector3(0, .292f, .0042f), null, false);
            kit.Box("Monitor standby light", monitor, new Vector3(.011f, .003f, .0015f), .0006f, indicator, new Vector3(-.242f, .130f, .0043f));

            kit.Box("Workstation keyboard", desk, new Vector3(.443f, .015f, .145f), .008f, graphite, new Vector3(.034f, Top + .009f, .148f));
            kit.Part("Keyboard keys", desk, PartKit.Quad(.421f, .126f), kit.Textured(KeyboardSurface(), "Workstation keyboard surface"),
                new Vector3(.034f, Top + .017f, .148f), Quaternion.Euler(-90, 0, 0), false);
            kit.Box("Workstation mouse mat", desk, new Vector3(.175f, .003f, .174f), .001f, steel, new Vector3(-.322f, Top + .0015f, .151f));
            kit.Box("Workstation mouse", desk, new Vector3(.063f, .032f, .101f), .014f, graphite, new Vector3(-.322f, Top + .019f, .154f));
            kit.Cylinder("Mouse scroll wheel", desk, .006f, .009f, dark, new Vector3(-.322f, Top + .034f, .123f), PartKit.AlongX, 12);

            kit.Box("Workstation mini PC", desk, new Vector3(.188f, .046f, .192f), .009f, graphite, new Vector3(-.405f, .699f, -.22f));
            kit.Box("Mini PC front panel", desk, new Vector3(.160f, .027f, .003f), .001f, dark, new Vector3(-.405f, .7f, -.123f));
            foreach (float x in new[] { -.444f, -.420f })
                kit.Box("Mini PC USB port", desk, new Vector3(.012f, .005f, .0015f), .0006f, steel, new Vector3(x, .698f, -.121f));
            kit.Box("Mini PC power light", desk, new Vector3(.007f, .005f, .0015f), .0006f, indicator, new Vector3(-.351f, .7f, -.121f));
        }

        static Texture2D WorkstationScreen()
        {
            const int W = 640, H = 360;
            var pixels = new Color32[W * H];
            var canvas = new Color32(226, 234, 238, 255);
            var panel = new Color32(244, 248, 250, 255);
            var navy = new Color32(22, 45, 58, 255);
            var teal = new Color32(21, 102, 106, 255);
            var line = new Color32(176, 192, 202, 255);
            void Fill(int x, int y, int width, int height, Color32 color) => FillSurface(pixels, W, H, x, y, width, height, color);
            void Text(string text, int x, int y, int scale, Color32 color) => EquipmentDisplay.DrawText(pixels, W, H, text, x, y, scale, color);
            Fill(0, 0, W, H, canvas);
            Fill(0, 0, W, 56, navy);
            Fill(18, 24, 24, 7, panel);
            Fill(26, 16, 8, 23, panel);
            Text("NURSING WORKSTATION", 53, 20, 3, panel);
            Fill(0, 56, 144, H - 56, new Color32(206, 220, 227, 255));
            Fill(10, 78, 124, 28, teal);
            Text("OVERVIEW", 23, 85, 2, panel);
            Text("ROOMS", 23, 126, 2, navy);
            Text("SETTINGS", 23, 160, 2, navy);
            Text("TRAINING ROOM", 168, 79, 3, navy);
            Fill(168, 119, 448, 203, panel);
            Fill(168, 119, 448, 31, teal);
            Text("ROOM STATUS", 183, 129, 2, panel);
            Text("NURSING SKILLS LAB", 183, 170, 2, navy);
            for (int i = 0; i < 3; i++)
            {
                int y = 207 + i * 31;
                Fill(185, y, 9, 9, teal);
                Fill(205, y + 2, 105 + 25 * i, 4, line);
                Fill(482, y + 2, 103 - 12 * i, 4, line);
            }
            return Surface("Local workstation screen", W, H, pixels);
        }

        static Texture2D KeyboardSurface()
        {
            const int W = 440, H = 126;
            var pixels = new Color32[W * H];
            var baseColor = new Color32(35, 40, 45, 255);
            var cap = new Color32(60, 66, 71, 255);
            var ink = new Color32(181, 193, 201, 255);
            FillSurface(pixels, W, H, 0, 0, W, H, baseColor);
            void Key(int x, int y, int width, string text)
            {
                FillSurface(pixels, W, H, x, y, width, 16, cap);
                if (!string.IsNullOrEmpty(text)) EquipmentDisplay.DrawText(pixels, W, H, text, x + 4, y + 4, 1, ink);
            }
            var rows = new[] { "1234567890+-", "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM" };
            for (int row = 0; row < rows.Length; row++)
            {
                int x = 7 + row * 6, y = 9 + row * 22;
                foreach (char key in rows[row])
                {
                    Key(x, y, 18, key.ToString());
                    x += 22;
                }
                Key(x, y, 30, row == 2 ? "ENTER" : "");
            }
            Key(24, 97, 36, "CTRL");
            Key(68, 97, 155, "");
            Key(231, 97, 36, "ALT");
            for (int row = 0; row < 5; row++)
                for (int col = 0; col < 4; col++)
                    Key(336 + col * 24, 9 + row * 22, 19, row < 3 && col < 3 ? (7 - row * 3 + col).ToString() : "");
            return Surface("Workstation keyboard keys", W, H, pixels);
        }

        static void FillSurface(Color32[] pixels, int width, int height, int x, int y, int areaWidth, int areaHeight, Color32 color)
        {
            for (int row = y; row < y + areaHeight; row++)
                for (int column = x; column < x + areaWidth; column++)
                    pixels[(height - 1 - row) * width + column] = color;
        }

        static Texture2D Surface(string name, int width, int height, Color32[] pixels)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
                { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }
    }
}
