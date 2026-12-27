using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace WorkplaceStudio.Desktop
{
    public enum StudioIconKind
    {
        Scenes, Create, Settings, Glb, Close, Plus, Play, Language, Layers, Piko, Motion, About, Check, Lock, Trash, Sun, Moon, Folder, Search, Photos, Video, Alert, FullScreen, Back, Move, Points
    }

    // Crisp vector icons from the Threshold set, drawn on a 24x24 grid in resolvedStyle.color.
    public sealed class StudioIcon : VisualElement
    {
        static readonly Dictionary<StudioIconKind, Action<Pen>> Drawers = new Dictionary<StudioIconKind, Action<Pen>>
        {
            [StudioIconKind.Scenes] = p =>
            {
                p.RoundedRect(3.5f, 7f, 13.5f, 13.5f, 2.5f);
                p.Start(7.5f, 7f); p.V(5.5f); p.Arc(2f, false, true, 9.5f, 3.5f); p.H(18.5f);
                p.Arc(2f, false, true, 20.5f, 5.5f); p.V(14.5f); p.Arc(2f, false, true, 18.5f, 16.5f); p.H(17f); p.Stroke();
                p.Dot(10.25f, 13.75f, 1.75f);
            },
            [StudioIconKind.Create] = p =>
            {
                p.Start(14f, 4f); p.H(6.5f); p.Arc(2.5f, false, false, 4f, 6.5f); p.V(17.5f);
                p.Arc(2.5f, false, false, 6.5f, 20f); p.H(17.5f); p.Arc(2.5f, false, false, 20f, 17.5f); p.V(10f); p.Stroke();
                p.LineSegment(12f, 8.5f, 12f, 15.5f);
                p.LineSegment(8.5f, 12f, 15.5f, 12f);
                p.Dot(19f, 5f, 1.75f);
            },
            [StudioIconKind.Settings] = p =>
            {
                p.Polyline(true, 12f, 3.25f, 19.6f, 7.625f, 19.6f, 16.375f, 12f, 20.75f, 4.4f, 16.375f, 4.4f, 7.625f);
                p.Dot(12f, 12f, 1.75f);
            },
            [StudioIconKind.Glb] = p =>
            {
                p.Polyline(true, 12f, 3.5f, 19.5f, 7.75f, 19.5f, 16.25f, 12f, 20.5f, 4.5f, 16.25f, 4.5f, 7.75f);
                p.LineSegment(4.5f, 7.75f, 8.5f, 10f);
                p.LineSegment(19.5f, 7.75f, 15.5f, 10f);
                p.LineSegment(12f, 16f, 12f, 20.5f);
                p.Dot(12f, 12f, 1.75f);
            },
            [StudioIconKind.FullScreen] = p =>
            {
                p.Polyline(false, 4.5f, 9f, 4.5f, 4.5f, 9f, 4.5f);
                p.Polyline(false, 15f, 4.5f, 19.5f, 4.5f, 19.5f, 9f);
                p.Polyline(false, 19.5f, 15f, 19.5f, 19.5f, 15f, 19.5f);
                p.Polyline(false, 9f, 19.5f, 4.5f, 19.5f, 4.5f, 15f);
            },
            [StudioIconKind.Back] = p =>
            {
                p.LineSegment(19f, 12f, 5.5f, 12f);
                p.Polyline(false, 11f, 6f, 5f, 12f, 11f, 18f);
            },
            [StudioIconKind.Move] = p =>
            {
                p.LineSegment(12f, 4f, 12f, 20f);
                p.LineSegment(4f, 12f, 20f, 12f);
                p.Polyline(false, 9.5f, 6.5f, 12f, 4f, 14.5f, 6.5f);
                p.Polyline(false, 9.5f, 17.5f, 12f, 20f, 14.5f, 17.5f);
                p.Polyline(false, 6.5f, 9.5f, 4f, 12f, 6.5f, 14.5f);
                p.Polyline(false, 17.5f, 9.5f, 20f, 12f, 17.5f, 14.5f);
            },
            [StudioIconKind.Points] = p =>
            {
                p.CircleStroke(12f, 12f, 7.5f);
                p.Dot(12f, 12f, 3f);
            },
            [StudioIconKind.Close] = p =>
            {
                p.LineSegment(18f, 6f, 6f, 18f);
                p.LineSegment(6f, 6f, 18f, 18f);
            },
            [StudioIconKind.Plus] = p =>
            {
                p.LineSegment(12f, 5f, 12f, 19f);
                p.LineSegment(5f, 12f, 19f, 12f);
            },
            [StudioIconKind.Play] = p => p.PolygonFill(7f, 4.5f, 19.5f, 12f, 7f, 19.5f),
            [StudioIconKind.Language] = p =>
            {
                p.CircleStroke(12f, 12f, 9f);
                p.LineSegment(3f, 12f, 21f, 12f);
                p.Start(12f, 3f); p.Arc(14f, false, true, 12f, 21f); p.Stroke();
                p.Start(12f, 3f); p.Arc(14f, false, false, 12f, 21f); p.Stroke();
            },
            [StudioIconKind.Layers] = p =>
            {
                p.Polyline(true, 12f, 3f, 3f, 7.5f, 12f, 12f, 21f, 7.5f);
                p.Polyline(false, 3f, 12f, 12f, 16.5f, 21f, 12f);
                p.Polyline(false, 3f, 16.5f, 12f, 21f, 21f, 16.5f);
            },
            [StudioIconKind.Piko] = p =>
            {
                p.RoundedRect(4f, 6f, 16f, 12f, 3f);
                p.Dot(9.5f, 12f, 1.25f);
                p.Dot(14.5f, 12f, 1.25f);
                p.LineSegment(12f, 6f, 12f, 3f);
                p.LineSegment(9f, 21f, 15f, 21f);
            },
            [StudioIconKind.Motion] = p => p.Polyline(true, 6.5f, 4.5f, 19.5f, 12f, 6.5f, 19.5f),
            [StudioIconKind.About] = p =>
            {
                p.CircleStroke(12f, 12f, 9f);
                p.LineSegment(12f, 11.5f, 12f, 16.5f);
                p.Dot(12f, 8f, 1.15f);
            },
            [StudioIconKind.Check] = p => p.Polyline(false, 20f, 6f, 9f, 17f, 4f, 12f),
            [StudioIconKind.Lock] = p =>
            {
                p.RoundedRect(4f, 11f, 16f, 10f, 2f);
                p.Start(8f, 11f); p.V(7f); p.Arc(4f, false, true, 16f, 7f); p.V(11f); p.Stroke();
            },
            [StudioIconKind.Trash] = p =>
            {
                p.LineSegment(4f, 6f, 20f, 6f);
                p.Polyline(false, 9f, 6f, 9f, 4f, 15f, 4f, 15f, 6f);
                p.Polyline(false, 18.5f, 6f, 17.5f, 20f, 6.5f, 20f, 5.5f, 6f);
            },
            [StudioIconKind.Sun] = p =>
            {
                p.CircleStroke(12f, 12f, 4f);
                p.LineSegment(12f, 3f, 12f, 5f);
                p.LineSegment(12f, 19f, 12f, 21f);
                p.LineSegment(3f, 12f, 5f, 12f);
                p.LineSegment(19f, 12f, 21f, 12f);
                p.LineSegment(5.64f, 5.64f, 7.05f, 7.05f);
                p.LineSegment(16.95f, 16.95f, 18.36f, 18.36f);
                p.LineSegment(18.36f, 5.64f, 16.95f, 7.05f);
                p.LineSegment(7.05f, 16.95f, 5.64f, 18.36f);
            },
            [StudioIconKind.Moon] = p =>
            {
                p.Start(19.5f, 14.2f);
                p.Arc(7.75f, false, true, 9.8f, 4.5f);
                p.Arc(8.25f, true, false, 19.5f, 14.2f);
                p.Close(); p.Stroke();
                p.Dot(17.5f, 6.5f, 1.35f);
            },
            [StudioIconKind.Folder] = p =>
            {
                p.Start(3.5f, 7f); p.Arc(2f, false, true, 5.5f, 5f); p.H(9.5f); p.L(11.5f, 7.5f); p.H(18.5f);
                p.Arc(2f, false, true, 20.5f, 9.5f); p.V(17f); p.Arc(2f, false, true, 18.5f, 19f); p.H(5.5f);
                p.Arc(2f, false, true, 3.5f, 17f); p.Close(); p.Stroke();
                p.Dot(15.5f, 13.5f, 1.4f);
            },
            [StudioIconKind.Search] = p =>
            {
                p.CircleStroke(10.5f, 10.5f, 6.5f);
                p.LineSegment(15.5f, 15.5f, 20f, 20f);
            },
            [StudioIconKind.Photos] = p =>
            {
                p.RoundedRect(3.5f, 5f, 17f, 14f, 2.5f);
                p.Polyline(false, 3.5f, 15.5f, 8.5f, 11f, 12.5f, 14.5f, 15.5f, 12f, 20.5f, 16f);
                p.Dot(15.5f, 9f, 1.5f);
            },
            [StudioIconKind.Video] = p =>
            {
                p.RoundedRect(2.5f, 6.5f, 13f, 11f, 2.5f);
                p.Polyline(true, 15.5f, 12f, 21f, 7.5f, 21f, 16.5f);
            },
            [StudioIconKind.Alert] = p =>
            {
                p.CircleStroke(12f, 12f, 9f);
                p.LineSegment(12f, 7.5f, 12f, 12.5f);
                p.Dot(12f, 16f, 1.15f);
            },
        };

        internal static int DefinitionCount => Drawers.Count;
        StudioIconKind kind;

        public StudioIcon(StudioIconKind kind, float size = 18)
        {
            this.kind = kind;
            AddToClassList("studio-icon");
            style.width = size; style.height = size; style.flexShrink = 0;
            pickingMode = PickingMode.Ignore;
            RegisterCallback<CustomStyleResolvedEvent>(_ => MarkDirtyRepaint());
            generateVisualContent += Draw;
        }

        public StudioIconKind Kind
        {
            get => kind;
            set { if (kind != value) { kind = value; MarkDirtyRepaint(); } }
        }

        internal static void Paint(Painter2D painter, StudioIconKind kind, Vector2 topLeft, float size, Color colour)
        {
            if (painter == null || size <= 0 || !Drawers.TryGetValue(kind, out var draw)) return;
            float scale = size / 24f;
            painter.strokeColor = colour; painter.fillColor = colour;
            painter.lineWidth = 1.75f * scale; painter.lineCap = LineCap.Round; painter.lineJoin = LineJoin.Round;
            draw(new Pen(painter, topLeft, scale));
        }

        void Draw(MeshGenerationContext context)
        {
            float size = Mathf.Min(contentRect.width, contentRect.height);
            if (size <= 0) return;
            Paint(context.painter2D, kind, contentRect.center - new Vector2(size, size) * .5f, size, resolvedStyle.color);
        }

        struct Pen
        {
            readonly Painter2D painter;
            readonly Vector2 origin;
            readonly float scale;
            Vector2 current;

            public Pen(Painter2D painter, Vector2 origin, float scale)
            {
                this.painter = painter; this.origin = origin; this.scale = scale; current = Vector2.zero;
            }

            Vector2 P(float x, float y) => new Vector2(origin.x + x * scale, origin.y + y * scale);
            public void Start(float x, float y) { current = new Vector2(x, y); painter.BeginPath(); painter.MoveTo(P(x, y)); }
            public void L(float x, float y) { current = new Vector2(x, y); painter.LineTo(P(x, y)); }
            public void H(float x) => L(x, current.y);
            public void V(float y) => L(current.x, y);
            public void Close() => painter.ClosePath();
            public void Stroke() => painter.Stroke();
            public void LineSegment(float x0, float y0, float x1, float y1) { Start(x0, y0); L(x1, y1); Stroke(); }
            public void CircleStroke(float cx, float cy, float r) { painter.BeginPath(); painter.Arc(P(cx, cy), r * scale, Angle.Degrees(0), Angle.Degrees(360), ArcDirection.Clockwise); Stroke(); }
            public void Dot(float cx, float cy, float r) { painter.BeginPath(); painter.Arc(P(cx, cy), r * scale, Angle.Degrees(0), Angle.Degrees(360), ArcDirection.Clockwise); painter.Fill(FillRule.NonZero); }

            public void Polyline(bool close, params float[] coords)
            {
                Start(coords[0], coords[1]);
                for (int i = 2; i < coords.Length; i += 2) L(coords[i], coords[i + 1]);
                if (close) Close();
                Stroke();
            }

            public void PolygonFill(params float[] coords)
            {
                Start(coords[0], coords[1]);
                for (int i = 2; i < coords.Length; i += 2) L(coords[i], coords[i + 1]);
                Close();
                painter.Fill(FillRule.NonZero);
            }

            public void RoundedRect(float x, float y, float w, float h, float r)
            {
                Start(x + r, y); H(x + w - r); Arc(r, false, true, x + w, y + r); V(y + h - r);
                Arc(r, false, true, x + w - r, y + h); H(x + r); Arc(r, false, true, x, y + h - r);
                V(y + r); Arc(r, false, true, x + r, y); Close(); Stroke();
            }

            // Converts SVG endpoint-arc parameters (rx == ry) into centre-angle form for Painter2D.Arc.
            public void Arc(float r, bool largeArc, bool sweep, float x, float y)
            {
                float dx = (current.x - x) * .5f, dy = (current.y - y) * .5f;
                float d2 = dx * dx + dy * dy;
                if (d2 < 1e-8f) return;
                float d = Mathf.Sqrt(d2);
                if (d > r) r = d;
                float h = Mathf.Sqrt(Mathf.Max(0f, r * r - d2));
                float sign = largeArc == sweep ? -1f : 1f;
                float cx = (current.x + x) * .5f + sign * h * dy / d;
                float cy = (current.y + y) * .5f - sign * h * dx / d;
                float a0 = Mathf.Atan2(current.y - cy, current.x - cx) * Mathf.Rad2Deg;
                float a1 = Mathf.Atan2(y - cy, x - cx) * Mathf.Rad2Deg;
                float delta = sweep ? ((a1 - a0) % 360f + 360f) % 360f : ((a0 - a1) % 360f + 360f) % 360f;
                float end = sweep ? a0 + delta : a0 - delta;
                painter.Arc(P(cx, cy), r * scale, Angle.Degrees(a0), Angle.Degrees(end), sweep ? ArcDirection.Clockwise : ArcDirection.CounterClockwise);
                current = new Vector2(x, y);
            }
        }
    }

    // Dryrun's brand mark: a D that is the body of a headset, with a room inside and the face cushion behind, on a 48x48 grid.
    public sealed class BrandMark : VisualElement
    {
        // Flat faces, back to front (x, y, x, y ...): the app icon's own outlines.
        static readonly (Color32 colour, float[] points)[] Faces =
        {
            (new Color32(0xff, 0xff, 0xff, 255), new[] { 24.5f, 2.2f, 23.2f, 2.1f, 21.9f, 2.2f, 14.3f, 2.8f, 13.8f, 2.9f, 13.2f, 3.1f, 12.7f, 3.3f, 12.2f, 3.7f, 11.7f, 4.1f, 11.0f, 5.1f, 10.5f, 6.3f, 5.6f, 5.3f, 6.1f, 4.2f, 6.9f, 3.2f, 7.8f, 2.5f, 8.8f, 2.1f, 16.7f, 1.5f, 18.0f, 1.4f, 19.3f, 1.5f }),
            (new Color32(0xc9, 0xd4, 0xd9, 255), new[] { 5.6f, 5.3f, 10.5f, 6.3f, 10.2f, 7.6f, 10.2f, 8.3f, 11.6f, 39.8f, 11.8f, 40.9f, 12.0f, 41.4f, 12.3f, 41.8f, 12.6f, 42.2f, 12.9f, 42.5f, 8.4f, 39.8f, 7.7f, 39.1f, 7.5f, 38.7f, 7.2f, 37.7f, 5.4f, 7.2f, 5.5f, 5.9f }),
            (new Color32(0x8b, 0xe3, 0xd6, 255), new[] { 29.8f, 1.9f, 28.5f, 1.8f, 27.1f, 1.8f, 19.0f, 2.5f, 18.3f, 2.6f, 17.7f, 2.9f, 17.1f, 3.2f, 16.5f, 3.6f, 16.0f, 4.1f, 15.5f, 4.6f, 15.1f, 5.3f, 14.7f, 6.0f, 14.5f, 6.7f, 9.5f, 5.7f, 9.8f, 5.0f, 10.1f, 4.4f, 10.5f, 3.8f, 11.0f, 3.2f, 11.5f, 2.8f, 12.1f, 2.4f, 12.7f, 2.1f, 13.3f, 1.9f, 13.9f, 1.8f, 21.8f, 1.2f, 23.2f, 1.1f, 24.6f, 1.2f }),
            (new Color32(0x0d, 0x5f, 0x59, 255), new[] { 9.5f, 5.7f, 14.5f, 6.7f, 14.3f, 7.5f, 14.2f, 8.3f, 14.1f, 9.1f, 15.4f, 43.2f, 15.4f, 43.9f, 15.6f, 44.5f, 15.8f, 45.0f, 16.1f, 45.5f, 16.4f, 46.0f, 16.9f, 46.3f, 12.3f, 43.5f, 11.9f, 43.1f, 11.5f, 42.7f, 11.2f, 42.2f, 11.0f, 41.7f, 10.9f, 41.1f, 9.3f, 8.0f, 9.3f, 7.2f, 9.4f, 6.5f }),
            (new Color32(0x2f, 0xb5, 0xa5, 255), new[] { 18.9f, 46.9f, 19.5f, 46.8f, 20.1f, 46.6f, 27.3f, 44.0f, 28.6f, 43.5f, 29.8f, 42.9f, 31.0f, 42.1f, 32.2f, 41.3f, 33.3f, 40.4f, 34.4f, 39.4f, 35.4f, 38.4f, 36.4f, 37.2f, 37.3f, 36.1f, 38.1f, 34.8f, 38.9f, 33.5f, 39.6f, 32.1f, 40.8f, 29.3f, 41.3f, 27.9f, 41.7f, 26.4f, 42.3f, 23.4f, 42.5f, 21.9f, 42.6f, 20.4f, 42.6f, 18.9f, 42.5f, 17.4f, 42.3f, 16.0f, 42.1f, 14.6f, 41.7f, 13.2f, 41.3f, 11.8f, 40.8f, 10.5f, 40.2f, 9.3f, 39.5f, 8.1f, 38.7f, 7.0f, 37.8f, 6.0f, 36.9f, 5.1f, 35.9f, 4.3f, 34.8f, 3.6f, 33.6f, 3.0f, 32.4f, 2.5f, 31.2f, 2.1f, 29.8f, 1.9f, 28.5f, 1.8f, 27.1f, 1.8f, 19.0f, 2.5f, 18.3f, 2.6f, 17.7f, 2.9f, 17.1f, 3.2f, 16.5f, 3.6f, 16.0f, 4.1f, 15.5f, 4.6f, 15.1f, 5.3f, 14.7f, 6.0f, 14.5f, 6.7f, 14.3f, 7.5f, 14.2f, 8.3f, 14.1f, 9.1f, 15.4f, 43.9f, 15.6f, 44.5f, 15.8f, 45.0f, 16.1f, 45.5f, 16.4f, 46.0f, 16.9f, 46.3f, 17.3f, 46.6f, 17.8f, 46.8f, 18.4f, 46.9f }),
            (new Color32(0x0f, 0x34, 0x37, 255), new[] { 18.6f, 36.9f, 31.6f, 33.0f, 31.7f, 6.5f, 30.4f, 6.2f, 29.3f, 6.0f, 28.2f, 6.0f, 27.1f, 6.0f, 20.5f, 6.8f, 19.8f, 7.0f, 19.2f, 7.4f, 18.6f, 8.0f, 18.2f, 8.7f, 18.0f, 9.5f, 17.9f, 10.4f }),
            (new Color32(0x0a, 0x23, 0x26, 255), new[] { 35.3f, 34.5f, 31.6f, 33.0f, 31.7f, 6.5f, 32.5f, 6.8f, 33.4f, 7.3f, 34.3f, 7.8f, 35.2f, 8.5f, 36.0f, 9.2f, 36.7f, 10.0f, 37.3f, 10.9f, 37.9f, 11.8f, 38.4f, 12.8f, 38.9f, 13.9f, 39.3f, 15.0f, 39.6f, 16.2f, 39.9f, 18.5f, 40.0f, 19.8f, 40.0f, 22.3f, 39.6f, 24.8f, 39.0f, 27.2f, 38.6f, 28.4f, 37.6f, 30.8f, 36.3f, 33.0f }),
            (new Color32(0x8b, 0xe3, 0xd6, 255), new[] { 19.0f, 41.6f, 19.3f, 42.1f, 19.8f, 42.5f, 20.3f, 42.7f, 21.0f, 42.6f, 27.3f, 40.5f, 28.4f, 40.1f, 29.4f, 39.6f, 30.4f, 39.0f, 31.4f, 38.4f, 32.3f, 37.6f, 34.0f, 36.0f, 35.3f, 34.5f, 31.6f, 33.0f, 18.6f, 36.9f, 18.8f, 40.9f }),
        };

        public BrandMark(float size)
        {
            AddToClassList("brand-mark");
            style.width = size; style.height = size; style.flexShrink = 0;
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        void Draw(MeshGenerationContext context)
        {
            float size = Mathf.Min(contentRect.width, contentRect.height);
            if (size <= 0) return;
            float scale = size / 48f;
            var origin = contentRect.center - new Vector2(size, size) * .5f;
            var painter = context.painter2D;
            foreach (var (colour, points) in Faces)
            {
                painter.fillColor = colour;
                painter.BeginPath();
                for (int i = 0; i < points.Length; i += 2)
                {
                    var point = origin + new Vector2(points[i], points[i + 1]) * scale;
                    if (i == 0) painter.MoveTo(point); else painter.LineTo(point);
                }
                painter.ClosePath();
                painter.Fill();
            }
        }
    }
}
