using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WorkplaceStudio.Desktop
{
    // Smooth runtime shapes for equipment details: rounded boxes, thin rounded plates,
    // turned (lathe) parts and bent tubes. Triangles are oriented from the intended
    // outward normal, so callers never have to think about winding order.
    internal static class ProceduralMesh
    {
        sealed class Builder
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Vector2> Uvs = new List<Vector2>();
            public readonly List<int> Triangles = new List<int>();

            public int Add(Vector3 position, Vector3 normal, Vector2 uv)
            {
                Vertices.Add(position); Normals.Add(normal); Uvs.Add(uv);
                return Vertices.Count - 1;
            }

            public void Triangle(int a, int b, int c, Vector3 outward)
            {
                var n = Vector3.Cross(Vertices[b] - Vertices[a], Vertices[c] - Vertices[a]);
                if (Vector3.Dot(n, outward) >= 0) Triangles.AddRange(new[] { a, b, c });
                else Triangles.AddRange(new[] { a, c, b });
            }

            // a-b-c-d around the quad.
            public void Quad(int a, int b, int c, int d, Vector3 outward)
            {
                Triangle(a, b, c, outward);
                Triangle(a, c, d, outward);
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name };
                if (Vertices.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(Vertices); mesh.SetNormals(Normals); mesh.SetUVs(0, Uvs); mesh.SetTriangles(Triangles, 0);
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                return mesh;
            }
        }

        static Vector3 Axis(int index) => index == 0 ? Vector3.right : index == 1 ? Vector3.up : Vector3.forward;

        // A box whose edges and corners are rounded with the same radius (a sphere swept
        // around a smaller box). Each face is a grid whose border rows bend around the radius.
        public static Mesh RoundedBox(Vector3 size, float radius, Vector3 centre = default, int segments = 4)
        {
            var half = size * .5f;
            radius = Mathf.Clamp(radius, 1e-5f, Mathf.Min(half.x, Mathf.Min(half.y, half.z)));
            var inner = half - Vector3.one * radius;
            segments = Mathf.Max(1, segments);
            List<float> Samples(float innerHalf)
            {
                var list = new List<float>();
                for (int i = 0; i <= segments; i++) list.Add(-innerHalf - radius * Mathf.Tan(Mathf.PI * .25f * (1 - (float)i / segments)));
                for (int i = segments; i >= 0; i--) list.Add(innerHalf + radius * Mathf.Tan(Mathf.PI * .25f * (1 - (float)i / segments)));
                return list;
            }
            var b = new Builder();
            for (int a = 0; a < 3; a++)
            {
                int u = (a + 1) % 3, v = (a + 2) % 3;
                var su = Samples(inner[u]); var sv = Samples(inner[v]);
                foreach (float sign in new[] { -1f, 1f })
                {
                    var outward = Axis(a) * sign;
                    int first = b.Vertices.Count;
                    for (int i = 0; i < su.Count; i++)
                        for (int j = 0; j < sv.Count; j++)
                        {
                            var p = Vector3.zero;
                            p[a] = sign * half[a]; p[u] = su[i]; p[v] = sv[j];
                            var q = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                            var normal = (p - q).normalized;
                            var uv = new Vector2(su[i] / size[u] + .5f, sv[j] / size[v] + .5f);
                            b.Add(centre + q + normal * radius, normal, uv);
                        }
                    for (int i = 0; i + 1 < su.Count; i++)
                        for (int j = 0; j + 1 < sv.Count; j++)
                        {
                            int i0 = first + i * sv.Count + j, i1 = first + (i + 1) * sv.Count + j;
                            if (su[i + 1] - su[i] < 1e-7f || sv[j + 1] - sv[j] < 1e-7f) continue;
                            b.Quad(i0, i1, i1 + 1, i0 + 1, outward);
                        }
                }
            }
            return b.Build("Rounded box");
        }

        // A flat plate in the XY plane, thickness along Z, with rounded corners in the plane.
        public static Mesh RoundedPlate(Vector2 size, float thickness, float cornerRadius, int segments = 6)
        {
            var half = size * .5f;
            cornerRadius = Mathf.Clamp(cornerRadius, 0, Mathf.Min(half.x, half.y));
            var outline = new List<Vector2>();
            var corners = new[] { new Vector2(1, 1), new Vector2(-1, 1), new Vector2(-1, -1), new Vector2(1, -1) };
            for (int c = 0; c < 4; c++)
            {
                var centre = Vector2.Scale(corners[c], half - Vector2.one * cornerRadius);
                float start = c * 90f;
                for (int s = 0; s <= segments; s++)
                {
                    float angle = (start + 90f * s / segments) * Mathf.Deg2Rad;
                    outline.Add(centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * cornerRadius);
                }
            }
            var b = new Builder();
            float z = thickness * .5f;
            foreach (float sign in new[] { 1f, -1f })
            {
                var normal = Vector3.forward * sign;
                int middle = b.Add(new Vector3(0, 0, sign * z), normal, new Vector2(.5f, .5f));
                int first = b.Vertices.Count;
                foreach (var p in outline) b.Add(new Vector3(p.x, p.y, sign * z), normal, new Vector2(p.x / size.x + .5f, p.y / size.y + .5f));
                for (int i = 0; i < outline.Count; i++) b.Triangle(middle, first + i, first + (i + 1) % outline.Count, normal);
            }
            for (int i = 0; i < outline.Count; i++)
            {
                var p0 = outline[i]; var p1 = outline[(i + 1) % outline.Count];
                var edge = (p1 - p0).normalized;
                var n = new Vector3(edge.y, -edge.x, 0);
                if (Vector2.Dot(new Vector2(n.x, n.y), (p0 + p1) * .5f) < 0) n = -n;
                int a = b.Add(new Vector3(p0.x, p0.y, z), n, Vector2.zero), c = b.Add(new Vector3(p1.x, p1.y, z), n, Vector2.right);
                int d = b.Add(new Vector3(p1.x, p1.y, -z), n, Vector2.one), e = b.Add(new Vector3(p0.x, p0.y, -z), n, Vector2.up);
                b.Quad(a, c, d, e, n);
            }
            return b.Build("Rounded plate");
        }

        // A turned part around the local Y axis. Profile points are (radius, height) from
        // bottom to top; repeat a point to make a sharp edge there.
        public static Mesh Lathe(IList<Vector2> profile, int sides = 24)
        {
            var b = new Builder();
            int columns = sides + 1;
            for (int k = 0; k < profile.Count; k++)
            {
                var prev = k > 0 && profile[k - 1] != profile[k] ? profile[k - 1] : profile[k];
                var next = k + 1 < profile.Count && profile[k + 1] != profile[k] ? profile[k + 1] : profile[k];
                var tangent = next - prev;
                var n2 = tangent.sqrMagnitude > 0 ? new Vector2(tangent.y, -tangent.x).normalized : Vector2.right;
                for (int i = 0; i < columns; i++)
                {
                    float angle = Mathf.PI * 2 * i / sides;
                    float cos = Mathf.Cos(angle), sin = Mathf.Sin(angle);
                    b.Add(new Vector3(profile[k].x * cos, profile[k].y, profile[k].x * sin),
                        new Vector3(n2.x * cos, n2.y, n2.x * sin), new Vector2((float)i / sides, (float)k / (profile.Count - 1)));
                }
            }
            for (int k = 0; k + 1 < profile.Count; k++)
            {
                if (profile[k] == profile[k + 1]) continue;
                for (int i = 0; i < sides; i++)
                {
                    int a = k * columns + i, c = (k + 1) * columns + i;
                    var outward = (b.Normals[a] + b.Normals[c] + b.Normals[a + 1] + b.Normals[c + 1]).normalized;
                    if (outward.sqrMagnitude < 1e-6f) outward = (b.Vertices[a] + b.Vertices[c + 1]) * .5f - new Vector3(0, (profile[k].y + profile[k + 1].y) * .5f, 0);
                    b.Quad(a, c, c + 1, a + 1, outward);
                }
            }
            return b.Build("Turned part");
        }

        // A smooth curve through the given points (Catmull-Rom).
        public static List<Vector3> Curve(IList<Vector3> points, int samplesPerSpan = 8)
        {
            var result = new List<Vector3>();
            for (int i = 0; i + 1 < points.Count; i++)
            {
                var p0 = points[Mathf.Max(0, i - 1)]; var p1 = points[i]; var p2 = points[i + 1]; var p3 = points[Mathf.Min(points.Count - 1, i + 2)];
                for (int s = 0; s < samplesPerSpan; s++)
                {
                    float t = (float)s / samplesPerSpan, t2 = t * t, t3 = t2 * t;
                    result.Add(.5f * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3));
                }
            }
            result.Add(points[points.Count - 1]);
            return result;
        }

        // A round tube along a path, with flat end caps.
        public static Mesh Tube(IList<Vector3> path, float radius, int sides = 12)
        {
            var b = new Builder();
            int columns = sides + 1;
            Vector3 Tangent(int k) => (path[Mathf.Min(path.Count - 1, k + 1)] - path[Mathf.Max(0, k - 1)]).normalized;
            var t0 = Tangent(0);
            var normal = Vector3.Cross(t0, Mathf.Abs(t0.y) < .9f ? Vector3.up : Vector3.right).normalized;
            for (int k = 0; k < path.Count; k++)
            {
                var t = Tangent(k);
                normal = Vector3.ProjectOnPlane(normal, t).normalized; // parallel transport
                var binormal = Vector3.Cross(t, normal);
                for (int i = 0; i < columns; i++)
                {
                    float angle = Mathf.PI * 2 * i / sides;
                    var dir = normal * Mathf.Cos(angle) + binormal * Mathf.Sin(angle);
                    b.Add(path[k] + dir * radius, dir, new Vector2((float)i / sides, (float)k / (path.Count - 1)));
                }
            }
            for (int k = 0; k + 1 < path.Count; k++)
                for (int i = 0; i < sides; i++)
                {
                    int a = k * columns + i, c = (k + 1) * columns + i;
                    b.Quad(a, c, c + 1, a + 1, b.Normals[a] + b.Normals[c + 1]);
                }
            foreach (int end in new[] { 0, path.Count - 1 })
            {
                var outward = end == 0 ? -Tangent(0) : Tangent(path.Count - 1);
                int middle = b.Add(path[end], outward, new Vector2(.5f, .5f));
                int first = b.Vertices.Count;
                for (int i = 0; i < columns; i++) b.Add(b.Vertices[end * columns + i], outward, Vector2.zero);
                for (int i = 0; i < sides; i++) b.Triangle(middle, first + i, first + i + 1, outward);
            }
            return b.Build("Tube");
        }
    }

    // Materials for runtime details. Lit materials are copies of a material the glTF model
    // already uses, so they share its shader (the only lit shader kept in the player).
    public static class DetailMaterials
    {
        public static Material FindTemplate(Component root)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                foreach (var material in renderer.sharedMaterials)
                    if (material != null && material.HasProperty("baseColorFactor") && material.renderQueue < (int)RenderQueue.AlphaTest) return material;
            return null;
        }

        public static Material Lit(Material template, Color colour, float roughness, List<Object> owned, string name)
        {
            Material material;
            if (template != null && template.HasProperty("baseColorFactor"))
            {
                material = new Material(template);
                material.SetColor("baseColorFactor", colour);
                foreach (var texture in new[] { "baseColorTexture", "normalTexture", "metallicRoughnessTexture", "occlusionTexture", "emissiveTexture" })
                    if (material.HasProperty(texture)) material.SetTexture(texture, null);
                if (material.HasProperty("roughnessFactor")) material.SetFloat("roughnessFactor", roughness);
                if (material.HasProperty("metallicFactor")) material.SetFloat("metallicFactor", 0);
                if (material.HasProperty("emissiveFactor")) material.SetColor("emissiveFactor", Color.black);
            }
            else
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                material.SetColor("_BaseColor", colour);
            }
            material.name = name;
            owned?.Add(material);
            return material;
        }

        // Clear plastic: a fresh material on the model's lit shader, switched to alpha blending
        // (the colour's alpha is the opacity). Its keywords match ConfigureClear exactly, the
        // variant the build keeps through Resources/ClearPlasticVariant.mat.
        public static Material Clear(Material template, Color colour, float roughness, List<Object> owned, string name)
        {
            bool gltf = template != null && template.HasProperty("baseColorFactor");
            var material = new Material(gltf ? template.shader : Shader.Find("Universal Render Pipeline/Unlit")) { name = name };
            ConfigureClear(material);
            if (gltf)
            {
                material.SetColor("baseColorFactor", colour);
                if (material.HasProperty("roughnessFactor")) material.SetFloat("roughnessFactor", roughness);
                if (material.HasProperty("metallicFactor")) material.SetFloat("metallicFactor", 0);
            }
            else material.SetColor("_BaseColor", colour);
            owned?.Add(material);
            return material;
        }

        public static void ConfigureClear(Material material)
        {
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.SetFloat("_Surface", 1);
            material.SetFloat("_Blend", 0);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_AlphaDstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0);
            material.SetShaderPassEnabled("DepthOnly", false);
            material.SetShaderPassEnabled("DepthNormals", false);
            material.SetShaderPassEnabled("DepthNormalsOnly", false);
            material.renderQueue = (int)RenderQueue.Transparent;
        }

        // Adds a mesh as a child part that never blocks clicks.
        public static Transform Part(string name, Transform parent, Mesh mesh, Material material, List<Object> owned, bool castShadows = true)
        {
            owned?.Add(mesh);
            var part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return part.transform;
        }
    }
}
