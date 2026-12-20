using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace WorkplaceStudio.Core
{
    public sealed class SplatCloudData
    {
        public int Count;
        public float[] Centre;
        public float[] Covariance;
        public byte[] Colour;
    }

    public static class SplatPly
    {
        public const long MaximumBytes = 1L << 30;
        public const int MaximumSplats = 3000000;
        public const int MaximumHeader = 65536;
        const double ShC0 = 0.28209479177387814;
        static readonly string[] Required =
        {
            "x", "y", "z", "f_dc_0", "f_dc_1", "f_dc_2", "opacity",
            "scale_0", "scale_1", "scale_2", "rot_0", "rot_1", "rot_2", "rot_3"
        };

        struct Header
        {
            public int Count, HeaderBytes, PropertyCount;
            public int[] Indices;
        }

        public static int Validate(string path)
        {
            if (!string.Equals(Path.GetExtension(path), ".ply", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Only PLY splat files are supported.");
            using (var stream = File.OpenRead(path)) return ParseHeader(stream).Count;
        }

        public static void Verify(string path, string expectedHash)
        {
            Validate(path);
            if (!string.Equals(GlbFiles.Sha256(path), expectedHash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The splat file does not match its integrity hash.");
        }

        public static SplatCloudData Read(string path, int maximum = 1500000)
        {
            if (maximum < 1) throw new ArgumentOutOfRangeException(nameof(maximum));
            if (!BitConverter.IsLittleEndian) throw new NotSupportedException("Big-endian hosts are not supported.");
            if (!string.Equals(Path.GetExtension(path), ".ply", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Only PLY splat files are supported.");
            using (var stream = File.OpenRead(path))
            {
                var header = ParseHeader(stream);
                int n = header.Count;
                if (n <= maximum)
                {
                    var centre = new float[n * 3];
                    var covariance = new float[n * 6];
                    var colour = new byte[n * 4];
                    int kept = 0;
                    ReadBlocks(stream, header.HeaderBytes, n, header.PropertyCount, (floats, chunk, first) =>
                    {
                        for (int v = 0; v < chunk; v++)
                            if (TryReadSplat(floats, v * header.PropertyCount, header.Indices, out _, centre, covariance, colour, kept)) kept++;
                    });
                    if (kept == 0) throw new InvalidDataException("The splat file has no visible splats.");
                    if (kept < n)
                    {
                        Array.Resize(ref centre, kept * 3);
                        Array.Resize(ref covariance, kept * 6);
                        Array.Resize(ref colour, kept * 4);
                    }
                    return new SplatCloudData { Count = kept, Centre = centre, Covariance = covariance, Colour = colour };
                }

                var importance = new float[n];
                int valid = 0;
                ReadBlocks(stream, header.HeaderBytes, n, header.PropertyCount, (floats, chunk, baseIndex) =>
                {
                    for (int v = 0; v < chunk; v++)
                    {
                        if (TryReadSplat(floats, v * header.PropertyCount, header.Indices, out float imp, null, null, null, 0))
                        {
                            importance[baseIndex + v] = imp; valid++;
                        }
                        else importance[baseIndex + v] = -1f;
                    }
                });
                if (valid == 0) throw new InvalidDataException("The splat file has no visible splats.");

                int target = Math.Min(valid, maximum);
                float threshold = 0f;
                int tiesAllowed = target;
                if (valid > maximum)
                {
                    var sorted = new float[valid];
                    int s = 0;
                    for (int i = 0; i < n; i++) if (importance[i] >= 0f) sorted[s++] = importance[i];
                    Array.Sort(sorted);
                    threshold = sorted[valid - maximum];
                    int above = 0;
                    for (int i = valid - maximum; i < valid; i++) if (sorted[i] > threshold) above++;
                    tiesAllowed = maximum - above;
                }

                var outCentre = new float[target * 3];
                var outCovariance = new float[target * 6];
                var outColour = new byte[target * 4];
                int outCount = 0;
                ReadBlocks(stream, header.HeaderBytes, n, header.PropertyCount, (floats, chunk, baseIndex) =>
                {
                    for (int v = 0; v < chunk; v++)
                    {
                        float imp = importance[baseIndex + v];
                        if (imp < threshold) continue;
                        if (imp == threshold)
                        {
                            if (tiesAllowed == 0) continue;
                            tiesAllowed--;
                        }
                        TryReadSplat(floats, v * header.PropertyCount, header.Indices, out _, outCentre, outCovariance, outColour, outCount++);
                    }
                });
                return new SplatCloudData { Count = outCount, Centre = outCentre, Covariance = outCovariance, Colour = outColour };
            }
        }

        static Header ParseHeader(Stream stream)
        {
            if (stream.Length > MaximumBytes) throw new InvalidDataException("Invalid PLY size. The current limit is 1 GB.");
            int cap = (int)Math.Min(MaximumHeader, stream.Length);
            var raw = new byte[cap];
            ReadExact(stream, raw, cap);

            var indices = new int[Required.Length];
            for (int i = 0; i < indices.Length; i++) indices[i] = -1;
            int pos = 0, lineIndex = 0, count = 0, propertyCount = 0, headerBytes = 0;
            bool hasFormat = false, hasElement = false, ended = false;
            while (pos < cap)
            {
                int nl = Array.IndexOf(raw, (byte)'\n', pos, cap - pos);
                if (nl < 0) break;
                int end = nl > pos && raw[nl - 1] == '\r' ? nl - 1 : nl;
                for (int k = pos; k < end; k++)
                    if (raw[k] > 127 || (raw[k] < 32 && raw[k] != '\t')) throw new InvalidDataException("The PLY header must be ASCII.");
                var line = Encoding.ASCII.GetString(raw, pos, end - pos);
                pos = nl + 1;
                if (lineIndex++ == 0)
                {
                    if (line != "ply") throw new InvalidDataException("Invalid PLY header: missing 'ply' line.");
                    continue;
                }
                if (line == "end_header") { headerBytes = pos; ended = true; break; }
                if (line == "comment" || line.StartsWith("comment ", StringComparison.Ordinal) ||
                    line == "obj_info" || line.StartsWith("obj_info ", StringComparison.Ordinal)) continue;
                var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0) throw new InvalidDataException("Invalid PLY header line.");
                if (parts[0] == "format")
                {
                    if (hasFormat) throw new InvalidDataException("Duplicate PLY format line.");
                    if (parts.Length != 3 || parts[1] != "binary_little_endian" || parts[2] != "1.0")
                        throw new InvalidDataException("Only binary_little_endian 1.0 PLY files are supported.");
                    hasFormat = true;
                }
                else if (parts[0] == "element")
                {
                    if (!hasFormat) throw new InvalidDataException("PLY element appeared before format.");
                    if (hasElement) throw new InvalidDataException("Only a single vertex element is supported.");
                    if (parts.Length != 3 || parts[1] != "vertex") throw new InvalidDataException("Only vertex elements are supported.");
                    if (!int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out count) || count < 1 || count > MaximumSplats)
                        throw new InvalidDataException("PLY vertex count must be between 1 and 3000000.");
                    hasElement = true;
                }
                else if (parts[0] == "property")
                {
                    if (!hasElement) throw new InvalidDataException("PLY property appeared before vertex element.");
                    if (parts.Length >= 2 && parts[1] == "list") throw new InvalidDataException("PLY list properties are not supported.");
                    if (parts.Length != 3) throw new InvalidDataException("Invalid PLY property line.");
                    if (parts[1] != "float" && parts[1] != "float32") throw new InvalidDataException("Only float32 PLY properties are supported.");
                    int req = Array.IndexOf(Required, parts[2]);
                    if (req >= 0)
                    {
                        if (indices[req] >= 0) throw new InvalidDataException("Duplicate PLY property '" + parts[2] + "'.");
                        indices[req] = propertyCount;
                    }
                    propertyCount++;
                }
                else throw new InvalidDataException("Unsupported PLY header line.");
            }
            if (!ended) throw new InvalidDataException("The PLY header is missing end_header or exceeds 64 KB.");
            if (!hasFormat || !hasElement) throw new InvalidDataException("The PLY header is incomplete.");
            for (int i = 0; i < Required.Length; i++)
                if (indices[i] < 0) throw new InvalidDataException("The PLY header is missing required property '" + Required[i] + "'.");
            if (stream.Length != headerBytes + (long)count * propertyCount * 4)
                throw new InvalidDataException("The PLY file size does not match its header.");
            return new Header { Count = count, HeaderBytes = headerBytes, PropertyCount = propertyCount, Indices = indices };
        }

        static void ReadBlocks(Stream stream, int headerBytes, int count, int propertyCount, Action<float[], int, int> onBlock)
        {
            stream.Position = headerBytes;
            int stride = propertyCount * 4;
            int blockVertices = Math.Max(1, (1024 * 1024) / stride);
            var bytes = new byte[blockVertices * stride];
            var floats = new float[blockVertices * propertyCount];
            int offset = 0;
            while (offset < count)
            {
                int chunk = Math.Min(blockVertices, count - offset);
                int byteCount = chunk * stride;
                ReadExact(stream, bytes, byteCount);
                Buffer.BlockCopy(bytes, 0, floats, 0, byteCount);
                onBlock(floats, chunk, offset);
                offset += chunk;
            }
        }

        static void ReadExact(Stream stream, byte[] buffer, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = stream.Read(buffer, total, count - total);
                if (read == 0) throw new EndOfStreamException("Unexpected end of PLY file.");
                total += read;
            }
        }

        static bool TryReadSplat(float[] floats, int b, int[] idx, out float importance,
            float[] centre, float[] covariance, byte[] colour, int dst)
        {
            importance = -1f;
            for (int i = 0; i < 14; i++)
                if (!Finite(floats[b + idx[i]])) return false;
            double alpha = 1.0 / (1.0 + Math.Exp(-floats[b + idx[6]]));
            if (alpha < 1.0 / 255.0) return false;
            double qw = floats[b + idx[10]], qx = floats[b + idx[11]], qy = floats[b + idx[12]], qz = floats[b + idx[13]];
            double len = Math.Sqrt(qw * qw + qx * qx + qy * qy + qz * qz);
            if (!Finite(len) || len < 1e-8) return false;
            double inv = 1.0 / len;
            qw *= inv; qx *= inv; qy *= inv; qz *= inv;
            double s0 = Math.Exp(floats[b + idx[7]]), s1 = Math.Exp(floats[b + idx[8]]), s2 = Math.Exp(floats[b + idx[9]]);
            double v0 = s0 * s0, v1 = s1 * s1, v2 = s2 * s2;
            double area = s0 >= s1 ? s0 * Math.Max(s1, s2) : s1 * Math.Max(s0, s2);
            double imp = alpha * area;
            if (!Finite(imp) || imp > float.MaxValue || !Finite(v0) || !Finite(v1) || !Finite(v2)) return false;

            double r00 = 1.0 - 2.0 * (qy * qy + qz * qz), r01 = 2.0 * (qx * qy - qw * qz), r02 = 2.0 * (qx * qz + qw * qy);
            double r10 = 2.0 * (qx * qy + qw * qz), r11 = 1.0 - 2.0 * (qx * qx + qz * qz), r12 = 2.0 * (qy * qz - qw * qx);
            double r20 = 2.0 * (qx * qz - qw * qy), r21 = 2.0 * (qy * qz + qw * qx), r22 = 1.0 - 2.0 * (qx * qx + qy * qy);
            float xx = (float)(r00 * r00 * v0 + r01 * r01 * v1 + r02 * r02 * v2);
            float xy = (float)(r00 * r10 * v0 + r01 * r11 * v1 + r02 * r12 * v2);
            float xz = (float)(r00 * r20 * v0 + r01 * r21 * v1 + r02 * r22 * v2);
            float yy = (float)(r10 * r10 * v0 + r11 * r11 * v1 + r12 * r12 * v2);
            float yz = (float)(r10 * r20 * v0 + r11 * r21 * v1 + r12 * r22 * v2);
            float zz = (float)(r20 * r20 * v0 + r21 * r21 * v1 + r22 * r22 * v2);
            if (!Finite(xx) || !Finite(xy) || !Finite(xz) || !Finite(yy) || !Finite(yz) || !Finite(zz)) return false;

            importance = (float)imp;
            if (centre == null) return true;
            int c3 = dst * 3, c6 = dst * 6, c4 = dst * 4;
            centre[c3] = floats[b + idx[0]]; centre[c3 + 1] = floats[b + idx[1]]; centre[c3 + 2] = floats[b + idx[2]];
            covariance[c6] = xx; covariance[c6 + 1] = xy; covariance[c6 + 2] = xz;
            covariance[c6 + 3] = yy; covariance[c6 + 4] = yz; covariance[c6 + 5] = zz;
            colour[c4] = ToByte((0.5 + ShC0 * floats[b + idx[3]]) * 255.0);
            colour[c4 + 1] = ToByte((0.5 + ShC0 * floats[b + idx[4]]) * 255.0);
            colour[c4 + 2] = ToByte((0.5 + ShC0 * floats[b + idx[5]]) * 255.0);
            colour[c4 + 3] = ToByte(alpha * 255.0);
            return true;
        }

        static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        static byte ToByte(double value)
        {
            var r = Math.Round(value);
            return r <= 0 ? (byte)0 : r >= 255 ? (byte)255 : (byte)r;
        }
    }
}
