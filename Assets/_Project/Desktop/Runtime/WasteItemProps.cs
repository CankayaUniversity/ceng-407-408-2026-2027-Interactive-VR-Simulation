using System;
using UnityEngine;

namespace WorkplaceStudio.Desktop
{
    // Tray props share the device kit and are built on demand as the learner encounters them.
    internal static class WasteItemProps
    {
        internal static GameObject Build(PartKit kit, Transform holder, string id)
        {
            var item = kit.Group("Item " + id, holder, Vector3.zero);
            switch (id)
            {
                case "needle": Needle(kit, item); break;
                case "ampoule": Ampoule(kit, item); break;
                case "scalpel": Scalpel(kit, item); break;
                case "lancet": Lancet(kit, item); break;
                case "slide": Slide(kit, item); break;
                case "butterfly": Butterfly(kit, item); break;
                case "vial": Vial(kit, item); break;
                case "suture": Suture(kit, item); break;
                case "gauze": Gauze(kit, item); break;
                case "gloves": Gloves(kit, item); break;
                case "bandage": Bandage(kit, item); break;
                case "swab": Swab(kit, item); break;
                case "mask": Mask(kit, item); break;
                case "apron": Apron(kit, item); break;
                case "pad": Pad(kit, item); break;
                case "tourniquet": Tourniquet(kit, item); break;
                case "towel": Towel(kit, item); break;
                case "packaging": Packaging(kit, item); break;
                case "cup": Cup(kit, item); break;
                case "bottle": Bottle(kit, item); break;
                case "box": Box(kit, item); break;
                case "paper": Paper(kit, item); break;
                case "can": Can(kit, item); break;
                case "bag": Bag(kit, item); break;
                default: throw new ArgumentOutOfRangeException(nameof(id), id, "Waste item has no tray model.");
            }
            return item.gameObject;
        }

        static void Needle(PartKit kit, Transform item)
        {
            kit.Cylinder("Syringe barrel", item, .008f, .075f, kit.Clear(new Color(.9f, .96f, 1f, .45f), .05f, "Syringe barrel"), new Vector3(0, .009f, 0), PartKit.AlongX);
            kit.Cylinder("Syringe plunger", item, .0032f, .05f, kit.Lit(new Color(.95f, .95f, .95f), .4f, "Syringe plunger"), new Vector3(-.055f, .009f, 0), PartKit.AlongX);
            kit.Box("Plunger flange", item, new Vector3(.004f, .022f, .016f), .002f, kit.Lit(new Color(.95f, .95f, .95f), .4f, "Syringe flange"), new Vector3(-.08f, .009f, 0));
            kit.Cylinder("Needle hub", item, .0042f, .01f, kit.Lit(new Color(.2f, .6f, .3f), .4f, "Needle hub"), new Vector3(.042f, .009f, 0), PartKit.AlongX);
            kit.Cylinder("Needle", item, .0014f, .032f, kit.Lit(new Color(.85f, .86f, .88f), .15f, "Needle steel"), new Vector3(.063f, .009f, 0), PartKit.AlongX, 8);
        }

        static void Gauze(PartKit kit, Transform item)
        {
            kit.Box("Gauze pad", item, new Vector3(.085f, .008f, .085f), .003f, kit.Lit(new Color(.96f, .96f, .94f), .95f, "Gauze"), new Vector3(0, .004f, 0));
            var stain = kit.Lit(new Color(.55f, .08f, .07f), .8f, "Stain");
            kit.Cylinder("Stain", item, .022f, .002f, stain, new Vector3(.008f, .0085f, -.006f), null, 18);
            kit.Cylinder("Stain", item, .012f, .002f, stain, new Vector3(-.018f, .0086f, .016f), null, 14);
        }

        static void Towel(PartKit kit, Transform item)
        {
            var paper = kit.Lit(new Color(.93f, .94f, .9f), .95f, "Paper towel");
            kit.Box("Crumpled towel", item, new Vector3(.07f, .035f, .06f), .012f, paper, new Vector3(0, .018f, 0), Quaternion.Euler(12, 30, 8));
            kit.Box("Crumpled towel", item, new Vector3(.05f, .03f, .05f), .01f, paper, new Vector3(.025f, .03f, .015f), Quaternion.Euler(-20, 70, 15));
            kit.Box("Crumpled towel", item, new Vector3(.045f, .025f, .04f), .009f, paper, new Vector3(-.022f, .028f, -.01f), Quaternion.Euler(25, -40, -10));
        }

        static void Ampoule(PartKit kit, Transform item)
        {
            var glass = kit.Lit(new Color(.48f, .26f, .09f), .08f, "Ampoule glass");
            kit.Part("Ampoule", item, ProceduralMesh.Lathe(new[] { new Vector2(0, 0), new Vector2(.007f, 0), new Vector2(.007f, 0), new Vector2(.007f, .03f),
                new Vector2(.003f, .037f), new Vector2(.0028f, .04f), new Vector2(.0045f, .045f), new Vector2(.004f, .046f) }, 16), glass, new Vector3(-.02f, .007f, 0), PartKit.AlongX);
            kit.Part("Ampoule tip", item, ProceduralMesh.Lathe(new[] { new Vector2(.004f, 0), new Vector2(.0045f, .002f), new Vector2(.003f, .012f), new Vector2(0, .016f) }, 12),
                glass, new Vector3(.03f, .004f, .02f), Quaternion.Euler(0, 40, 80));
        }

        static void Gloves(PartKit kit, Transform item)
        {
            var nitrile = kit.Lit(new Color(.3f, .48f, .86f), .55f, "Nitrile glove");
            foreach (var (offset, turn) in new[] { (new Vector3(-.025f, 0, 0), 15f), (new Vector3(.03f, .009f, .01f), -30f) })
            {
                var glove = kit.Group("Glove", item, offset, Quaternion.Euler(0, turn, 0));
                kit.Box("Glove palm", glove, new Vector3(.055f, .01f, .07f), .004f, nitrile, new Vector3(0, .005f, 0));
                for (int f = 0; f < 4; f++)
                    kit.Box("Glove finger", glove, new Vector3(.011f, .008f, .045f), .004f, nitrile, new Vector3(-.0195f + f * .013f, .004f, .055f), Quaternion.Euler(0, (f - 1.5f) * 4, 0));
                kit.Box("Glove thumb", glove, new Vector3(.012f, .008f, .04f), .004f, nitrile, new Vector3(.036f, .004f, .012f), Quaternion.Euler(0, -35, 0));
            }
            MarkStain(kit, item, new Vector3(-.020f, .011f, .020f), .020f);
        }

        static void Packaging(PartKit kit, Transform item)
        {
            kit.Box("Wrapper", item, new Vector3(.13f, .012f, .085f), .004f, kit.Lit(new Color(.92f, .52f, .14f), .5f, "Wrapper"), new Vector3(0, .006f, 0));
            var label = kit.Text("Wrapper print", item, "SNACK", .022f, new Color32(234, 133, 36, 255), new Color32(255, 255, 255, 255), new Vector3(0, .0125f, 0));
            label.localRotation = Quaternion.Euler(-90, 180, 0);
        }

        static void Scalpel(PartKit kit, Transform item)
        {
            var handle = kit.Lit(new Color(.10f, .53f, .70f), .55f, "Scalpel grip");
            var steel = kit.Lit(new Color(.73f, .77f, .82f), .31f, "Scalpel blade");
            kit.Box("Moulded grip", item, new Vector3(.101f, .011f, .020f), .005f, handle, new Vector3(-.025f, .007f, 0));
            for (int i = 0; i < 4; i++)
                kit.Box("Grip rib", item, new Vector3(.003f, .003f, .014f), .001f, steel, new Vector3(-.043f + i * .01f, .013f, 0));
            kit.Box("Blade tang", item, new Vector3(.038f, .004f, .016f), .001f, steel, new Vector3(.036f, .008f, 0));
            kit.Box("Blade tip", item, new Vector3(.026f, .003f, .010f), .001f, steel, new Vector3(.062f, .008f, .003f), Quaternion.Euler(0, -16, 0));
        }

        static void Lancet(PartKit kit, Transform item)
        {
            var shell = kit.Lit(new Color(.49f, .29f, .65f), .49f, "Lancet shell");
            var cap = kit.Lit(new Color(.92f, .87f, .95f), .5f, "Lancet collar");
            var steel = kit.Lit(new Color(.76f, .81f, .84f), .3f, "Lancet tip");
            kit.Box("Lancet handle", item, new Vector3(.074f, .018f, .029f), .008f, shell, new Vector3(-.017f, .010f, 0));
            kit.Box("Lancet collar", item, new Vector3(.009f, .016f, .024f), .004f, cap, new Vector3(.021f, .01f, 0));
            kit.Cylinder("Lancet tip", item, .0013f, .017f, steel, new Vector3(.033f, .01f, 0), PartKit.AlongX, 10);
        }

        static void Slide(PartKit kit, Transform item)
        {
            var glass = kit.Clear(new Color(.52f, .82f, .86f, .72f), .15f, "Slide glass");
            var paper = kit.Lit(new Color(.9f, .91f, .85f), .74f, "Frosted slide label");
            kit.Box("Slide shard", item, new Vector3(.082f, .004f, .036f), .001f, glass, new Vector3(-.023f, .003f, -.008f));
            kit.Box("Slide fragment", item, new Vector3(.035f, .004f, .020f), .001f, glass, new Vector3(.049f, .003f, .019f), Quaternion.Euler(0, -29, 0));
            kit.Box("Frosted end", item, new Vector3(.022f, .002f, .034f), .0008f, paper, new Vector3(-.05f, .0058f, -.008f));
        }

        static void Butterfly(PartKit kit, Transform item)
        {
            var wing = kit.Lit(new Color(.20f, .60f, .43f), .6f, "Needle wings");
            var metal = kit.Lit(new Color(.82f, .87f, .9f), .30f, "Butterfly needle");
            var line = kit.Lit(new Color(.61f, .72f, .74f), .46f, "Flexible line");
            kit.Box("Needle wing left", item, new Vector3(.035f, .004f, .059f), .002f, wing, new Vector3(0, .006f, .022f), Quaternion.Euler(0, 19, 0));
            kit.Box("Needle wing right", item, new Vector3(.035f, .004f, .059f), .002f, wing, new Vector3(0, .006f, -.024f), Quaternion.Euler(0, -19, 0));
            kit.Cylinder("Winged needle tip", item, .0017f, .048f, metal, new Vector3(.038f, .007f, 0), PartKit.AlongX, 10);
            var route = new[] { new Vector3(-.015f, .007f, 0), new Vector3(-.049f, .008f, .009f),
                new Vector3(-.069f, .008f, -.032f), new Vector3(-.036f, .008f, -.055f) };
            kit.Part("Short tube", item, PartKit.Tube(route, .0021f), line, Vector3.zero);
        }

        static void Vial(PartKit kit, Transform item)
        {
            var glass = kit.Clear(new Color(.38f, .68f, .78f, .68f), .15f, "Vial glass");
            var paper = kit.Lit(new Color(.87f, .91f, .88f), .6f, "Vial label");
            var seal = kit.Lit(new Color(.26f, .43f, .58f), .45f, "Vial seal");
            var shell = ProceduralMesh.Lathe(new[]
            {
                new Vector2(.017f, -.023f), new Vector2(.017f, .014f), new Vector2(.011f, .019f),
                new Vector2(.009f, .024f), new Vector2(.007f, .024f), new Vector2(.015f, .012f), new Vector2(.015f, -.023f)
            }, 20);
            kit.Part("Broken vial body", item, shell, glass, new Vector3(-.028f, .017f, 0), PartKit.AlongX);
            kit.Cylinder("Vial paper label", item, .0174f, .018f, paper, new Vector3(-.029f, .017f, 0), PartKit.AlongX, 18);
            kit.Cylinder("Detached seal", item, .011f, .007f, seal, new Vector3(.042f, .005f, .023f), null, 16);
            kit.Box("Detached glass piece", item, new Vector3(.022f, .004f, .015f), .001f, glass, new Vector3(.030f, .003f, -.022f), Quaternion.Euler(0, 25, 0));
        }

        static void Suture(PartKit kit, Transform item)
        {
            var steel = kit.Lit(new Color(.76f, .83f, .88f), .27f, "Suture needle");
            var thread = kit.Lit(new Color(.20f, .26f, .47f), .64f, "Suture thread");
            var curve = new Vector3[11];
            for (int i = 0; i < curve.Length; i++)
            {
                float angle = i * Mathf.PI / (curve.Length - 1);
                curve[i] = new Vector3(.020f + .026f * Mathf.Cos(angle), .004f, .026f * Mathf.Sin(angle));
            }
            kit.Part("Curved needle", item, ProceduralMesh.Tube(curve, .0020f, 10), steel, Vector3.zero);
            var tail = new[] { curve[curve.Length - 1], new Vector3(-.025f, .004f, -.021f), new Vector3(-.062f, .004f, -.018f),
                new Vector3(-.072f, .004f, .016f), new Vector3(-.043f, .004f, .035f) };
            kit.Part("Attached thread", item, PartKit.Tube(tail, .0018f), thread, Vector3.zero);
        }

        static void MarkStain(PartKit kit, Transform item, Vector3 center, float radius)
        {
            var stain = kit.Lit(new Color(.48f, .079f, .073f), .84f, "Scenario stain");
            kit.Cylinder("Stain", item, radius, .0015f, stain, center, null, 17);
            kit.Cylinder("Stain edge", item, radius * .59f, .0015f, stain, center + new Vector3(radius * .68f, 0, radius * .43f), null, 12);
        }

        static void Bandage(PartKit kit, Transform item)
        {
            var cloth = kit.Lit(new Color(.86f, .76f, .60f), .94f, "Elastic bandage");
            var core = kit.Lit(new Color(.59f, .46f, .31f), .89f, "Bandage core");
            kit.Cylinder("Bandage roll", item, .023f, .064f, cloth, new Vector3(-.029f, .024f, -.013f), PartKit.AlongX, 24);
            kit.Cylinder("Rolled end", item, .010f, .003f, core, new Vector3(.004f, .024f, -.013f), PartKit.AlongX, 18);
            kit.Box("Loose bandage tail", item, new Vector3(.070f, .006f, .065f), .002f, cloth, new Vector3(.027f, .004f, .028f));
            MarkStain(kit, item, new Vector3(.019f, .0075f, .023f), .017f);
        }

        static void Swab(PartKit kit, Transform item)
        {
            var wood = kit.Lit(new Color(.74f, .59f, .43f), .75f, "Swab shaft");
            var cotton = kit.Lit(new Color(.79f, .36f, .37f), .90f, "Stained cotton tip");
            kit.Cylinder("Swab stick", item, .002f, .117f, wood, new Vector3(-.009f, .007f, 0), PartKit.AlongX, 12);
            kit.Box("Absorbent swab tip", item, new Vector3(.033f, .013f, .016f), .006f, cotton, new Vector3(.057f, .007f, 0));
        }

        static void Mask(PartKit kit, Transform item)
        {
            var blue = kit.Lit(new Color(.39f, .68f, .78f), .79f, "Mask fabric");
            var edge = kit.Lit(new Color(.79f, .88f, .92f), .88f, "Mask strings");
            kit.Box("Pleated mask", item, new Vector3(.128f, .009f, .062f), .004f, blue, new Vector3(0, .008f, 0));
            for (int i = -1; i <= 1; i++)
                kit.Box("Mask pleat", item, new Vector3(.114f, .003f, .008f), .001f, edge, new Vector3(0, .013f, i * .015f));
            foreach (int sign in new[] { -1, 1 })
            {
                var loop = new[] { new Vector3(sign * .057f, .006f, -.026f), new Vector3(sign * .084f, .005f, -.014f),
                    new Vector3(sign * .088f, .005f, .017f), new Vector3(sign * .058f, .006f, .026f) };
                kit.Part("Ear loop", item, PartKit.Tube(loop, .002f), edge, Vector3.zero);
            }
            MarkStain(kit, item, new Vector3(.025f, .015f, .008f), .015f);
        }

        static void Apron(PartKit kit, Transform item)
        {
            var plastic = kit.Lit(new Color(.47f, .72f, .74f), .52f, "Disposable apron plastic");
            kit.Box("Folded apron sheet", item, new Vector3(.116f, .008f, .090f), .003f, plastic, new Vector3(0, .007f, .015f));
            kit.Box("Apron bib", item, new Vector3(.073f, .005f, .051f), .002f, plastic, new Vector3(0, .006f, -.040f));
            kit.Box("Apron tie", item, new Vector3(.159f, .003f, .015f), .001f, plastic, new Vector3(0, .012f, -.011f), Quaternion.Euler(0, 12, 0));
            MarkStain(kit, item, new Vector3(-.017f, .012f, .028f), .024f);
        }

        static void Pad(PartKit kit, Transform item)
        {
            var edge = kit.Lit(new Color(.31f, .53f, .67f), .78f, "Absorbent pad backing");
            var absorbent = kit.Lit(new Color(.95f, .94f, .87f), .90f, "Absorbent pad lining");
            kit.Box("Pad backing", item, new Vector3(.155f, .008f, .096f), .003f, edge, new Vector3(0, .005f, 0));
            kit.Box("Pad lining", item, new Vector3(.133f, .009f, .074f), .004f, absorbent, new Vector3(0, .012f, 0));
            MarkStain(kit, item, new Vector3(.003f, .017f, -.006f), .022f);
        }

        static void Tourniquet(PartKit kit, Transform item)
        {
            var rubber = kit.Lit(new Color(.47f, .34f, .70f), .67f, "Disposable band");
            var loop = new[] { new Vector3(-.067f, .007f, -.024f), new Vector3(-.033f, .007f, -.044f),
                new Vector3(.042f, .007f, -.033f), new Vector3(.069f, .007f, .004f),
                new Vector3(.025f, .007f, .035f), new Vector3(-.058f, .007f, .027f) };
            kit.Part("Folded band", item, PartKit.Tube(loop, .007f), rubber, Vector3.zero);
            kit.Box("Band tab", item, new Vector3(.034f, .007f, .020f), .002f, rubber, new Vector3(-.049f, .009f, .028f));
            MarkStain(kit, item, new Vector3(-.043f, .013f, .028f), .008f);
        }

        static void Cup(PartKit kit, Transform item)
        {
            var cardboard = kit.Lit(new Color(.88f, .85f, .73f), .84f, "Paper cup");
            var profile = new[] { new Vector2(.019f, 0), new Vector2(.019f, .004f), new Vector2(.031f, .060f),
                new Vector2(.032f, .060f), new Vector2(.032f, .056f), new Vector2(.028f, .057f), new Vector2(.017f, .004f),
                new Vector2(0, .004f) };
            kit.Part("Hollow paper cup", item, ProceduralMesh.Lathe(profile, 26), cardboard, Vector3.zero);
        }

        static void Bottle(PartKit kit, Transform item)
        {
            var plastic = kit.Clear(new Color(.52f, .80f, .86f, .65f), .27f, "Water bottle plastic");
            var label = kit.Lit(new Color(.34f, .69f, .76f), .5f, "Water bottle label");
            var cap = kit.Lit(new Color(.19f, .42f, .68f), .54f, "Water bottle cap");
            var shape = new[] { new Vector2(0, -.062f), new Vector2(.022f, -.062f), new Vector2(.024f, -.054f),
                new Vector2(.024f, .029f), new Vector2(.014f, .043f), new Vector2(.010f, .048f), new Vector2(.010f, .060f),
                new Vector2(0, .060f) };
            kit.Part("Empty bottle", item, ProceduralMesh.Lathe(shape, 24), plastic, new Vector3(0, .024f, 0), PartKit.AlongX);
            kit.Cylinder("Wrap label", item, .0244f, .039f, label, new Vector3(.010f, .024f, 0), PartKit.AlongX, 24);
            kit.Cylinder("Bottle cap", item, .012f, .012f, cap, new Vector3(-.057f, .024f, 0), PartKit.AlongX, 20);
        }

        static void Box(PartKit kit, Transform item)
        {
            var cardboard = kit.Lit(new Color(.64f, .47f, .29f), .85f, "Cardboard");
            var inner = kit.Lit(new Color(.39f, .28f, .18f), .89f, "Cardboard interior");
            kit.Box("Box bottom", item, new Vector3(.111f, .005f, .069f), .002f, inner, new Vector3(0, .004f, 0));
            foreach (float sign in new[] { -1f, 1f })
            {
                kit.Box("Box long side", item, new Vector3(.112f, .038f, .005f), .0015f, cardboard, new Vector3(0, .022f, sign * .034f));
                kit.Box("Box end", item, new Vector3(.005f, .038f, .068f), .0015f, cardboard, new Vector3(sign * .054f, .022f, 0));
                kit.Box("Open box flap", item, new Vector3(.109f, .004f, .019f), .001f, cardboard,
                    new Vector3(0, .042f, sign * .041f), Quaternion.Euler(sign * 16, 0, 0));
            }
        }

        static void Paper(PartKit kit, Transform item)
        {
            var sheet = kit.Lit(new Color(.91f, .92f, .88f), .93f, "Office paper");
            var ink = kit.Lit(new Color(.44f, .52f, .62f), .77f, "Printed lines");
            kit.Box("Folded printout", item, new Vector3(.109f, .004f, .078f), .001f, sheet, new Vector3(0, .004f, 0));
            kit.Box("Bent corner", item, new Vector3(.021f, .003f, .029f), .001f, sheet,
                new Vector3(.054f, .009f, -.025f), Quaternion.Euler(0, 0, 22));
            for (int i = 0; i < 5; i++)
                kit.Box("Printed line", item, new Vector3(.045f + i * .003f, .001f, .002f), .0004f, ink,
                    new Vector3(-.004f, .0066f, -.023f + i * .010f));
        }

        static void Can(PartKit kit, Transform item)
        {
            var aluminum = kit.Lit(new Color(.72f, .76f, .78f), .30f, "Drink can ends");
            var label = kit.Lit(new Color(.49f, .27f, .63f), .42f, "Drink can label");
            var inside = kit.Lit(new Color(.18f, .19f, .21f), .63f, "Opened can slot");
            kit.Cylinder("Drink can shell", item, .028f, .103f, label, new Vector3(0, .028f, 0), PartKit.AlongX, 28);
            foreach (float x in new[] { -.052f, .052f })
                kit.Cylinder("Can rim", item, .0285f, .005f, aluminum, new Vector3(x, .028f, 0), PartKit.AlongX, 28);
            kit.Box("Can opening", item, new Vector3(.002f, .019f, .013f), .001f, inside, new Vector3(.0553f, .032f, .002f));
        }

        static void Bag(PartKit kit, Transform item)
        {
            var kraft = kit.Lit(new Color(.72f, .57f, .35f), .95f, "Lunch bag paper");
            var fold = kit.Lit(new Color(.52f, .40f, .23f), .92f, "Lunch bag folds");
            kit.Box("Flattened paper bag", item, new Vector3(.118f, .017f, .10f), .007f, kraft, new Vector3(0, .010f, 0), Quaternion.Euler(0, 9, 0));
            kit.Box("Folded bag seam", item, new Vector3(.100f, .004f, .014f), .001f, fold, new Vector3(.006f, .019f, -.032f), Quaternion.Euler(0, 9, 0));
            kit.Box("Folded bag mouth", item, new Vector3(.089f, .006f, .024f), .002f, kraft, new Vector3(.006f, .019f, .042f), Quaternion.Euler(0, 9, 0));
        }
    }
}
