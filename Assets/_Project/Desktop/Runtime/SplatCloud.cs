using System;
using System.Diagnostics;
using System.Threading;
using UnityEngine;
using UnityEngine.Rendering;
using WorkplaceStudio.Core;
using Debug = UnityEngine.Debug;

namespace WorkplaceStudio.Desktop
{
    // A Gaussian splat cloud drawn with Graphics.RenderPrimitives (see Resources/SplatCloud.shader). A worker thread orders
    // the splats by view depth (counting sort over 16-bit keys); the main thread uploads the finished order. The camera
    // that decides the order is SortCamera (default: the main camera); every other camera draws with that order.
    public sealed class SplatCloud : MonoBehaviour
    {
        // The graphics buffers alive in the whole process; tests check that disposing a scene releases them.
        public static int LiveBuffers { get; private set; }
        const float MovedMetres = .02f, TurnedCosine = .99998f;
        public Camera SortCamera;
        public int Count { get; private set; }
        public double LoadMilliseconds;
        public double SortMilliseconds => sortMilliseconds;
        public bool HasOrder { get; private set; }
        GraphicsBuffer centres, covariances, colours, order;
        Material material; MaterialPropertyBlock properties;
        Vector3 boundsMin, boundsMax;
        float[] centreData; int[] pending; ushort[] keys; readonly int[] counts = new int[65537];
        Thread worker; readonly ManualResetEventSlim wake = new ManualResetEventSlim(false);
        // 0 idle, 1 the worker sorts, 2 the worker is done and the main thread has to upload.
        int state; volatile bool stopping; double sortMilliseconds; bool logged;
        Vector3 job; float jobOffset; Vector3 lastPosition, lastForward; Matrix4x4 lastMatrix;

        // The cloud is made in source space (glTF, X mirrored by glTFast on import); this puts it in Unity space like Coordinates.ToUnity.
        public static void ToUnity(SplatCloudData data)
        {
            for (int i = 0; i < data.Count; i++) { data.Centre[3 * i] = -data.Centre[3 * i]; data.Covariance[6 * i + 1] = -data.Covariance[6 * i + 1]; data.Covariance[6 * i + 2] = -data.Covariance[6 * i + 2]; }
        }

        public static SplatCloud Create(Transform parent, SplatCloudData data)
        {
            var shader = Resources.Load<Shader>("SplatCloud");
            if (shader == null || !shader.isSupported || !SystemInfo.supportsComputeShaders) throw new InvalidOperationException("This graphics card cannot draw a splat scene.");
            var cloud = new GameObject("Splats").AddComponent<SplatCloud>();
            cloud.transform.SetParent(parent, false);
            try { cloud.Build(shader, data); } catch { Destroy(cloud.gameObject); throw; }
            return cloud;
        }

        void Build(Shader shader, SplatCloudData data)
        {
            Count = data.Count; centreData = data.Centre;
            material = new Material(shader) { name = "Splat cloud", hideFlags = HideFlags.HideAndDontSave };
            properties = new MaterialPropertyBlock();
            centres = Buffer(data.Centre.Length, 4); covariances = Buffer(data.Covariance.Length, 4); colours = Buffer(Count, 4); order = Buffer(Count, 4);
            centres.SetData(data.Centre, 0, 0, 3 * Count); covariances.SetData(data.Covariance, 0, 0, 6 * Count);
            var packed = new uint[Count]; System.Buffer.BlockCopy(data.Colour, 0, packed, 0, 4 * Count); colours.SetData(packed);
            pending = new int[Count]; keys = new ushort[Count];
            boundsMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue); boundsMax = -boundsMin;
            for (int i = 0; i < Count; i++)
                for (int a = 0; a < 3; a++) { var v = data.Centre[3 * i + a]; if (v < boundsMin[a]) boundsMin[a] = v; if (v > boundsMax[a]) boundsMax[a] = v; }
            properties.SetBuffer("_Centres", centres); properties.SetBuffer("_Covariances", covariances); properties.SetBuffer("_Colours", colours); properties.SetBuffer("_Order", order);
            properties.SetFloat("_Linear", QualitySettings.activeColorSpace == ColorSpace.Linear ? 1 : 0);
            Glow(Matrix4x4.identity, Color.clear);
            worker = new Thread(Work) { IsBackground = true, Name = "Splat sort", Priority = System.Threading.ThreadPriority.BelowNormal };
            worker.Start();
        }

        GraphicsBuffer Buffer(int count, int stride) { var buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, count, stride); LiveBuffers++; return buffer; }
        void Release(ref GraphicsBuffer buffer) { if (buffer == null) return; buffer.Release(); buffer = null; LiveBuffers--; }

        // Lights the splats inside a box; `toBox` takes a world point into the box, which runs from -.5 to .5 there.
        public void Glow(Matrix4x4 toBox, Color light)
        {
            properties.SetMatrix("_GlowBox", toBox);
            var tint = QualitySettings.activeColorSpace == ColorSpace.Linear ? light.linear : light;
            properties.SetVector("_Glow", new Vector4(tint.r, tint.g, tint.b, light.a));
        }

        void OnEnable() => RenderPipelineManager.beginCameraRendering += Draw;
        void OnDisable() => RenderPipelineManager.beginCameraRendering -= Draw;

        void OnDestroy()
        {
            stopping = true; wake.Set(); worker?.Join(2000);
            Release(ref centres); Release(ref covariances); Release(ref colours); Release(ref order);
            if (material != null) { if (Application.isPlaying) Destroy(material); else DestroyImmediate(material); }
        }

        // The cameras draw in beginCameraRendering, so each one sees the cloud once and the layer rules of its culling mask apply.
        void Draw(ScriptableRenderContext context, Camera camera)
        {
            if (order == null || (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView)) return;
            if ((camera.cullingMask & (1 << gameObject.layer)) == 0) return;
            if (!HasOrder) SortNow(camera);
            var toWorld = transform.localToWorldMatrix;
            properties.SetMatrix("_SplatToWorld", toWorld);
            var centre = (boundsMin + boundsMax) * .5f; var extent = (boundsMax - boundsMin) * .5f;
            var worldExtent = new Vector3(Mathf.Abs(toWorld.m00) * extent.x + Mathf.Abs(toWorld.m01) * extent.y + Mathf.Abs(toWorld.m02) * extent.z,
                Mathf.Abs(toWorld.m10) * extent.x + Mathf.Abs(toWorld.m11) * extent.y + Mathf.Abs(toWorld.m12) * extent.z,
                Mathf.Abs(toWorld.m20) * extent.x + Mathf.Abs(toWorld.m21) * extent.y + Mathf.Abs(toWorld.m22) * extent.z);
            // The bounds are widened by 2 m: a splat reaches beyond its centre.
            var parameters = new RenderParams(material)
            {
                camera = camera, layer = gameObject.layer, matProps = properties, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
                worldBounds = new Bounds(toWorld.MultiplyPoint3x4(centre), worldExtent * 2 + Vector3.one * 4)
            };
            Graphics.RenderPrimitives(parameters, MeshTopology.Triangles, 6, Count);
        }

        void LateUpdate()
        {
            if (order == null) return;
            if (Volatile.Read(ref state) == 2) { order.SetData(pending); Volatile.Write(ref state, 0); HasOrder = true; LogOnce(); }
            if (Volatile.Read(ref state) != 0) return;
            var camera = SortCamera != null ? SortCamera : Camera.main;
            if (camera == null || !camera.isActiveAndEnabled) return;
            var position = camera.transform.position; var forward = camera.transform.forward;
            if (HasOrder && (position - lastPosition).sqrMagnitude < MovedMetres * MovedMetres && Vector3.Dot(forward, lastForward) > TurnedCosine && transform.localToWorldMatrix == lastMatrix) return;
            Prepare(camera);
            Volatile.Write(ref state, 1); wake.Set();
        }

        // Re-sorts at once for the given camera and uploads the order; the first frame and tests use it.
        public void SortNow(Camera camera)
        {
            if (order == null) return;
            while (Volatile.Read(ref state) == 1) Thread.Yield();
            Prepare(camera);
            Sort(); order.SetData(pending); Volatile.Write(ref state, 0); HasOrder = true; LogOnce();
        }

        // The depth of a splat along the view direction is job . centre + jobOffset, in object space, also under scaling.
        void Prepare(Camera camera)
        {
            var toWorld = transform.localToWorldMatrix; var position = camera.transform.position; var forward = camera.transform.forward;
            job = toWorld.transpose.MultiplyVector(forward); jobOffset = Vector3.Dot((Vector3)toWorld.GetColumn(3) - position, forward);
            lastPosition = position; lastForward = forward; lastMatrix = toWorld;
        }

        void Work()
        {
            while (true)
            {
                wake.Wait(); wake.Reset();
                if (stopping) return;
                if (Volatile.Read(ref state) != 1) continue;
                Sort(); Volatile.Write(ref state, 2);
            }
        }

        // Counting sort over 16-bit depth keys: far splats first. Splats behind the camera come last (the shader drops them).
        void Sort()
        {
            var watch = Stopwatch.StartNew();
            float gx = job.x, gy = job.y, gz = job.z, k = jobOffset;
            float low = k, high = k;
            for (int a = 0; a < 8; a++)
            {
                float d = k + gx * ((a & 1) == 0 ? boundsMin.x : boundsMax.x) + gy * ((a & 2) == 0 ? boundsMin.y : boundsMax.y) + gz * ((a & 4) == 0 ? boundsMin.z : boundsMax.z);
                if (a == 0) low = high = d; else { if (d < low) low = d; if (d > high) high = d; }
            }
            low = Mathf.Max(low, 0); float scale = high > low ? 65535f / (high - low) : 0;
            var data = centreData; var counting = counts; Array.Clear(counting, 0, counting.Length);
            for (int i = 0; i < Count; i++)
            {
                float d = k + gx * data[3 * i] + gy * data[3 * i + 1] + gz * data[3 * i + 2];
                int key = d <= low ? 65535 : Mathf.Clamp((int)((high - d) * scale), 0, 65535);
                keys[i] = (ushort)key; counting[key + 1]++;
            }
            for (int i = 1; i < counting.Length; i++) counting[i] += counting[i - 1];
            for (int i = 0; i < Count; i++) pending[counting[keys[i]]++] = i;
            sortMilliseconds = watch.Elapsed.TotalMilliseconds;
        }

        void LogOnce()
        {
            if (logged) return; logged = true;
            Debug.Log("Splat cloud: " + Count + " splats, loaded in " + LoadMilliseconds.ToString("0") + " ms, sorted in " + sortMilliseconds.ToString("0.0") + " ms");
        }
    }
}
