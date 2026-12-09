using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace WorkplaceStudio.Desktop
{
    // Daylight for the nursing room: glass in the window, a sunny view outside, and the sun shining in
    // through the window so its frame casts a bright patch across the floor and the bed.
    sealed class NursingDaylight : IDisposable
    {
        const string Opening = "Window daylight";
        readonly List<Object> owned = new List<Object>();

        NursingDaylight() { }

        public static NursingDaylight Apply(Light sun, Camera camera)
        {
            var opening = GameObject.Find(Opening);
            var openingRenderer = opening != null ? opening.GetComponent<Renderer>() : null;
            if (openingRenderer == null || sun == null) return null;
            var daylight = new NursingDaylight();
            var bounds = openingRenderer.bounds;
            var parent = opening.transform.parent;
            // Out of the room through the window (the model's axes may be mirrored on import), and
            // along the window.
            var outward = bounds.center - (parent != null ? parent.position : Vector3.zero);
            outward = Mathf.Abs(outward.x) >= Mathf.Abs(outward.z) ? new Vector3(Mathf.Sign(outward.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(outward.z));
            var along = Vector3.Cross(Vector3.up, outward);
            float width = Mathf.Abs(Vector3.Dot(bounds.size, along));
            // Late-morning sun, low enough to come in through the window and reach the bed.
            sun.transform.rotation = Quaternion.LookRotation(-outward * .8f + Vector3.down * .52f + along * .3f);
            sun.color = new Color(1f, .9f, .76f);
            sun.intensity = 1.5f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = .9f;
            // The whole room must be inside the shadow range, or the sun would shine through the ceiling
            // at its far end.
            daylight.shadowDistance = ShadowDistance(20f);

            // Light bouncing off the sunny floor near the window, and a calm, bright room.
            var bounce = new GameObject("Window bounce light").AddComponent<Light>();
            bounce.type = LightType.Point;
            bounce.color = new Color(1f, .93f, .84f);
            bounce.intensity = 1.1f;
            bounce.range = 6.5f;
            bounce.shadows = LightShadows.None;
            bounce.cullingMask = sun.cullingMask;
            bounce.transform.position = bounds.center - outward * 1.3f + Vector3.down * (bounds.center.y - 1.4f);
            bounce.transform.SetParent(parent, true);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.66f, .7f, .76f);
            RenderSettings.ambientEquatorColor = new Color(.58f, .57f, .55f);
            RenderSettings.ambientGroundColor = new Color(.42f, .4f, .37f);

            // The exterior is unlit so it does not depend on or contribute to the room lighting.
            var courtyard = Resources.Load<Texture2D>("NursingCourtyard");
            if (courtyard != null)
            {
                openingRenderer.enabled = false;
                var view = new GameObject("Hospital courtyard view");
                view.transform.SetParent(parent, true);
                view.AddComponent<MeshFilter>().sharedMesh = daylight.Own(Panorama(bounds.center, outward, along));
                var viewMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Hospital courtyard" };
                viewMaterial.SetTexture("_BaseMap", courtyard);
                viewMaterial.SetFloat("_Cull", (float)CullMode.Off);
                var viewRenderer = view.AddComponent<MeshRenderer>();
                viewRenderer.sharedMaterial = daylight.Own(viewMaterial);
                viewRenderer.shadowCastingMode = ShadowCastingMode.Off;
                viewRenderer.receiveShadows = false;
            }
            if (camera != null)
            {
                daylight.camera = camera;
                daylight.clearFlags = camera.clearFlags;
                daylight.background = camera.backgroundColor;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Zenith;
            }
            // The glass: nearly clear, with a soft reflection, and no shadow so the sun comes through.
            var glass = GameObject.CreatePrimitive(PrimitiveType.Quad);
            glass.name = "Window glass";
            Object.Destroy(glass.GetComponent<Collider>());
            var glassRenderer = glass.GetComponent<MeshRenderer>();
            glassRenderer.sharedMaterial = DetailMaterials.Clear(openingRenderer.sharedMaterial, new Color(.86f, .93f, .97f, .08f), .35f, daylight.owned, "Window glass");
            glassRenderer.shadowCastingMode = ShadowCastingMode.Off;
            glassRenderer.receiveShadows = false;
            glass.transform.position = bounds.center - outward * .13f;
            glass.transform.rotation = Quaternion.LookRotation(outward);
            glass.transform.localScale = new Vector3(Mathf.Max(width, .5f), Mathf.Max(bounds.size.y, .5f), 1f);
            glass.transform.SetParent(parent, true);
            return daylight;
        }

        T Own<T>(T item) where T : Object { owned.Add(item); return item; }

        float? shadowDistance;

        // The pipeline's shadow range (the desktop pipeline keeps it short); returns the previous one.
        static float? ShadowDistance(float? value)
        {
            var pipeline = (object)QualitySettings.renderPipeline ?? GraphicsSettings.defaultRenderPipeline;
            var property = pipeline?.GetType().GetProperty("shadowDistance");
            if (property == null || property.PropertyType != typeof(float) || !property.CanWrite || value == null) return null;
            float previous = (float)property.GetValue(pipeline);
            property.SetValue(pipeline, value.Value);
            return previous;
        }

        static readonly Color Zenith = new Color(.34f, .55f, .84f);
        Camera camera;
        CameraClearFlags clearFlags;
        Color background;

        // A curved backdrop with the lower part of the photograph laid along the courtyard floor.
        // The ground and sky extend back to the window so the texture stays in view at steep angles.
        static Mesh Panorama(Vector3 centre, Vector3 outward, Vector3 along)
        {
            const int Segments = 72;
            const float Radius = 14f, Arc = 210f, MainViewAngle = 72f;
            var profile = new (float Distance, float Height, float V)[]
            {
                (0f, -4f, 0f),
                (Radius * .125f, -4f, .0175f),
                (Radius * .25f, -4f, .035f),
                (Radius * .5f, -4f, .07f),
                (Radius * .75f, -4f, .105f),
                (Radius, -4f, .14f),
                (Radius, 7.5f, .99f),
                (0f, 7.5f, 1f)
            };
            int rows = profile.Length;
            var vertices = new Vector3[(Segments + 1) * rows];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[Segments * (rows - 1) * 6];
            int triangle = 0;
            for (int i = 0; i <= Segments; i++)
            {
                float degrees = -Arc / 2 + Arc * i / Segments;
                float angle = degrees * Mathf.Deg2Rad;
                var direction = outward * Mathf.Cos(angle) + along * Mathf.Sin(angle);
                // Reserve the edges of the image for the most oblique views along the wall.
                float u = .5f + Mathf.Sign(degrees) * (.44f * Mathf.InverseLerp(0, MainViewAngle, Mathf.Abs(degrees))
                    + .06f * Mathf.InverseLerp(MainViewAngle, Arc / 2, Mathf.Abs(degrees)));
                for (int row = 0; row < rows; row++)
                {
                    var band = profile[row];
                    int index = i * rows + row;
                    vertices[index] = centre + direction * band.Distance + Vector3.up * band.Height;
                    uv[index] = new Vector2(u, band.V);
                    if (i == Segments || row == rows - 1) continue;
                    triangles[triangle++] = index;
                    triangles[triangle++] = index + 1;
                    triangles[triangle++] = index + rows;
                    triangles[triangle++] = index + 1;
                    triangles[triangle++] = index + rows + 1;
                    triangles[triangle++] = index + rows;
                }
            }
            var mesh = new Mesh { name = "Hospital courtyard", vertices = vertices, uv = uv, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        // The view and glass are children of the room. Release the generated mesh and materials.
        public void Dispose()
        {
            ShadowDistance(shadowDistance); shadowDistance = null;
            if (camera != null) { camera.clearFlags = clearFlags; camera.backgroundColor = background; camera = null; }
            foreach (var item in owned) if (item != null) Object.Destroy(item);
            owned.Clear();
        }
    }
}
