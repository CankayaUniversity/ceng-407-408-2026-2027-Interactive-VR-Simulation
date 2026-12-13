using System;
using System.Linq;

namespace WorkplaceStudio.Core
{
    // CSS-style timing curves, exact (not the nearest USS preset).
    public static class Easing
    {
        // Camera glides: slow start, slow end.
        public static float Camera(float t) => CubicBezier(.65f, 0, .35f, 1, t);
        // Arrivals and reveals: fast start, soft landing.
        public static float Arrive(float t) => CubicBezier(.23f, 1, .32f, 1, t);

        public static float CubicBezier(float x1, float y1, float x2, float y2, float t)
        {
            if (t <= 0) return 0;
            if (t >= 1) return 1;
            double s = t;
            for (int i = 0; i < 8; i++)
            {
                var error = Sample(x1, x2, s) - t;
                if (Math.Abs(error) < 1e-7) return (float)Sample(y1, y2, s);
                var slope = Slope(x1, x2, s);
                if (Math.Abs(slope) < 1e-6) break;
                s -= error / slope;
                if (s < 0 || s > 1) break;
            }
            double low = 0, high = 1; s = t;
            for (int i = 0; i < 60; i++)
            {
                var x = Sample(x1, x2, s);
                if (Math.Abs(x - t) < 1e-7) break;
                if (x < t) low = s; else high = s;
                s = (low + high) / 2;
            }
            return (float)Sample(y1, y2, s);
        }

        static double Sample(double a, double b, double s) => 3 * (1 - s) * (1 - s) * s * a + 3 * (1 - s) * s * s * b + s * s * s;
        static double Slope(double a, double b, double s) => 3 * (1 - s) * (1 - s) * a + 6 * (1 - s) * s * (b - a) + 3 * s * s * (1 - b);
    }

    // Close-up poses for points, in source coordinates (right-handed, Y up). Screen right is cross(forward, up);
    // viewport (0,0) is the top left and (1,1) the bottom right; fovDegrees is vertical.
    public static class CloseUpPose
    {
        // The pose ActivateHotspot/FocusHotspot use: from the area camera (or the fallback eye) toward the point.
        public static Pose For(float[] point, Pose areaCamera, Pose fallbackEye)
        {
            var eye = (areaCamera?.position ?? fallbackEye?.position ?? new Pose().position).ToArray();
            var target = point.ToArray();
            if (Vector.Distance(new Vector(eye), new Vector(target)) < .2)
                target = areaCamera?.target != null ? areaCamera.target.ToArray() : new[] { eye[0], eye[1], eye[2] + 1f };
            return new Pose { position = eye, target = target, fovDegrees = areaCamera != null ? areaCamera.fovDegrees : 45f };
        }

        // Same eye, turned (without roll) so pose.target shows at (viewportX, viewportY).
        public static Pose Framed(Pose pose, float viewportX, float viewportY, float aspect)
        {
            var eye = new Vector(pose.position); var toTarget = new Vector(pose.target) - eye;
            var distance = toTarget.Length;
            if (distance < 1e-6) return new Pose { position = pose.position.ToArray(), target = pose.target.ToArray(), fovDegrees = pose.fovDegrees };
            var d = toTarget / distance;
            var tanV = Math.Tan(pose.fovDegrees * Math.PI / 360); var tanH = aspect * tanV;
            var wanted = new Vector((2 * viewportX - 1) * tanH, (1 - 2 * viewportY) * tanV, 1).Normalized;
            double a = wanted.X, b = wanted.Y, c = wanted.Z;
            var pitch = Math.Asin(Clamp(d.Y / Math.Sqrt(b * b + c * c), -1, 1)) - Math.Atan2(b, c);
            var k = c * Math.Cos(pitch) - b * Math.Sin(pitch);
            var yaw = Math.Atan2(d.X, d.Z) + Math.Atan2(a, k);
            var forward = new Vector(Math.Sin(yaw) * Math.Cos(pitch), Math.Sin(pitch), Math.Cos(yaw) * Math.Cos(pitch));
            return new Pose { position = pose.position.ToArray(), target = (eye + forward * distance).ToArray(), fovDegrees = pose.fovDegrees };
        }

        // Where a point lands in the viewport of a pose.
        public static (float x, float y) Project(Pose pose, float[] point, float aspect)
        {
            var eye = new Vector(pose.position);
            var forward = (new Vector(pose.target) - eye).Normalized;
            var right = Vector.Cross(forward, new Vector(0, 1, 0));
            right = right.Length < 1e-6 ? new Vector(1, 0, 0) : right.Normalized;
            var up = Vector.Cross(right, forward);
            var v = new Vector(point) - eye;
            double x = Vector.Dot(v, right), y = Vector.Dot(v, up), z = Vector.Dot(v, forward);
            var tanV = Math.Tan(pose.fovDegrees * Math.PI / 360); var tanH = aspect * tanV;
            return ((float)((x / (z * tanH) + 1) / 2), (float)((1 - y / (z * tanV)) / 2));
        }

        // True when the point is more than 5 cm in front of the camera and its viewport position lies within
        // [margin, 1 - margin] on both axes. Project alone also maps a point behind the camera onto the screen.
        public static bool InFrame(Pose pose, float[] point, float aspect, float margin = 0)
        {
            if (pose?.position == null || pose.target == null || point == null) return false;
            var eye = new Vector(pose.position);
            var forward = (new Vector(pose.target) - eye).Normalized;
            if (!(Vector.Dot(new Vector(point) - eye, forward) > .05)) return false;
            var (x, y) = Project(pose, point, aspect);
            return x >= margin && x <= 1 - margin && y >= margin && y <= 1 - margin;
        }

        static double Clamp(double value, double min, double max) => value < min ? min : value > max ? max : value;

        readonly struct Vector
        {
            public readonly double X, Y, Z;
            public Vector(double x, double y, double z) { X = x; Y = y; Z = z; }
            public Vector(float[] v) { X = v[0]; Y = v[1]; Z = v[2]; }
            public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
            public Vector Normalized => this / Length;
            public float[] ToArray() => new[] { (float)X, (float)Y, (float)Z };
            public static Vector operator -(Vector a, Vector b) => new Vector(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
            public static Vector operator +(Vector a, Vector b) => new Vector(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
            public static Vector operator *(Vector a, double s) => new Vector(a.X * s, a.Y * s, a.Z * s);
            public static Vector operator /(Vector a, double s) => new Vector(a.X / s, a.Y / s, a.Z / s);
            public static double Dot(Vector a, Vector b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
            public static Vector Cross(Vector a, Vector b) => new Vector(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
            public static double Distance(Vector a, Vector b) => (a - b).Length;
        }
    }
}
