using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace AzurLaneL2D
{
    internal static class HitDetection
    {
        // Coordinates use the top-left origin of the model canvas, independent of the viewport.
        public static Dictionary<string, RectangleF> Detect(PreviewModel model, string modelPath)
        {
            var areas = new Dictionary<string, RectangleF>
            {
                { "head", new RectangleF(.36f, .12f, .28f, .2f) },
                { "special", new RectangleF(.36f, .33f, .28f, .15f) },
                { "body", new RectangleF(.25f, .49f, .50f, .32f) }
            };
            if (!(model is CubismModel)) return areas;

            // Exported game models often carry Touch* meshes even when HitAreas is absent.
            RectangleF bounds;
            foreach (string key in new[] { "head", "special", "body" })
            {
                if (TryDrawableBounds(model, "Touch" + key, out bounds) ||
                    TryDrawableBounds(model, "HitArea" + key, out bounds))
                    areas[key] = bounds;
            }

            if (!File.Exists(modelPath)) return areas;
            object entries;
            if (!CubismModel.Json(modelPath).TryGetValue("HitAreas", out entries) || !(entries is IList))
                return areas;
            foreach (object entry in (IList)entries)
            {
                var area = entry as Dictionary<string, object>;
                object name, id;
                if (area == null || !area.TryGetValue("Name", out name) || !area.TryGetValue("Id", out id)) continue;
                string key = Convert.ToString(name).Trim().ToLowerInvariant().Replace("_", "");
                if (key.StartsWith("touch", StringComparison.Ordinal)) key = key.Substring(5);
                if (key == "face" || key == "头部") key = "head";
                if (key == "身体") key = "body";
                if (key == "特殊触摸") key = "special";
                if (areas.ContainsKey(key) && TryDrawableBounds(model, id as string, out bounds))
                    areas[key] = bounds;
            }
            return areas;
        }

        public static bool TryDrawableBounds(PreviewModel model, string id, out RectangleF bounds)
        {
            return TryDrawableBounds(model, id, out bounds, false);
        }

        public static bool TryDrawableBounds(PreviewModel model, string id, out RectangleF bounds, bool requireVisible)
        {
            bounds = RectangleF.Empty;
            var cubism = model as CubismModel;
            if (cubism == null) return false;
            int i = cubism.DrawableIndex(id);
            if (i < 0) return false;
            var mesh = model.Meshes[i];
            RectangleF raw;
            if ((requireVisible && !(mesh.Alpha > 0)) || !TryRawDrawableBounds(mesh, out raw)) return false;
            bounds = RectangleF.FromLTRB((model.Origin.X + raw.Left * model.Scale) / model.Size.X,
                (model.Origin.Y - raw.Bottom * model.Scale) / model.Size.Y,
                (model.Origin.X + raw.Right * model.Scale) / model.Size.X,
                (model.Origin.Y - raw.Top * model.Scale) / model.Size.Y);
            return true;
        }

        private struct Vertex
        {
            internal double X, Y;
            internal Vertex(double x, double y) { X = x; Y = y; }
        }

        private struct Triangle
        {
            internal Vertex A, B, C;
            internal double Cross;
        }

        private static double Orient(Vertex a, Vertex b, Vertex c)
        {
            return (b.X-a.X)*(c.Y-a.Y) - (b.Y-a.Y)*(c.X-a.X);
        }

        private static bool ReadVertex(float[] points, short[] indices, int j, out Vertex v)
        {
            int i = 2 * unchecked((ushort)indices[j]);
            v = new Vertex();
            if (i + 1 >= points.Length) return false;
            v = new Vertex(points[i], points[i+1]);
            return Math.Abs(v.X) <= float.MaxValue && Math.Abs(v.Y) <= float.MaxValue;
        }

        private static bool ReadTriangle(PreviewModel.Mesh mesh, int j, out Triangle t)
        {
            t = new Triangle();
            if (!ReadVertex(mesh.Points, mesh.Indices, j, out t.A) ||
                !ReadVertex(mesh.Points, mesh.Indices, j+1, out t.B) ||
                !ReadVertex(mesh.Points, mesh.Indices, j+2, out t.C)) return false;
            t.Cross = Orient(t.A, t.B, t.C);
            return Math.Abs(t.Cross) > 1e-12;
        }

        internal static bool TryRawDrawableBounds(PreviewModel.Mesh mesh, out RectangleF bounds)
        {
            bounds = RectangleF.Empty;
            if (mesh == null || mesh.Points == null || mesh.Indices == null) return false;
            if (!mesh.HitMeasured)
            {
                double left = double.MaxValue, top = left, right = double.MinValue, bottom = right;
                double area = 0;
                for (int j = 0; j + 2 < mesh.Indices.Length; j += 3)
                {
                    Triangle t;
                    if (!ReadTriangle(mesh, j, out t)) continue;
                    left = Math.Min(left, Math.Min(t.A.X, Math.Min(t.B.X, t.C.X)));
                    right = Math.Max(right, Math.Max(t.A.X, Math.Max(t.B.X, t.C.X)));
                    top = Math.Min(top, Math.Min(t.A.Y, Math.Min(t.B.Y, t.C.Y)));
                    bottom = Math.Max(bottom, Math.Max(t.A.Y, Math.Max(t.B.Y, t.C.Y)));
                    area += Math.Abs(t.Cross) * .5;
                }
                mesh.HitArea = area;
                mesh.HitBounds = area == 0 ? RectangleF.Empty :
                    RectangleF.FromLTRB((float)left, (float)top, (float)right, (float)bottom);
                mesh.HitMeasured = true;
            }
            bounds = mesh.HitBounds;
            return mesh.HitArea > 0;
        }

        private static Vertex Native(PreviewModel model, TouchZone zone, PointF p)
        {
            double u = (double)p.X - zone.OffsetX, v = (double)p.Y - zone.OffsetY;
            return new Vertex((u * model.Size.X - model.Origin.X) / model.Scale,
                (model.Origin.Y - v * model.Size.Y) / model.Scale);
        }

        private static PointF Canvas(PreviewModel model, TouchZone zone, Vertex p)
        {
            return new PointF((float)((model.Origin.X + p.X * model.Scale) / model.Size.X + zone.OffsetX),
                (float)((model.Origin.Y - p.Y * model.Scale) / model.Size.Y + zone.OffsetY));
        }

        internal static bool ContainsModelPoint(PreviewModel.Mesh mesh, double mx, double my)
        {
            RectangleF box;
            const double edge = 1e-5;
            if (!TryRawDrawableBounds(mesh, out box) ||
                !(mx >= box.Left-edge && mx <= box.Right+edge && my >= box.Top-edge && my <= box.Bottom+edge)) return false;
            var p = new Vertex(mx, my);
            for (int j = 0; j + 2 < mesh.Indices.Length; j += 3)
            {
                Triangle t;
                if (!ReadTriangle(mesh, j, out t)) continue;
                double u = Orient(t.A, t.B, p) / t.Cross;
                double v = Orient(t.B, t.C, p) / t.Cross;
                if (u >= -edge && v >= -edge && u + v <= 1 + edge) return true;
            }
            return false;
        }

        internal static bool Contains(PreviewModel model, TouchZone zone, PointF point, out double area)
        {
            area = 0;
            if (zone.Inactive) return false;
            RectangleF bounds = zone.Bounds(model);
            if (bounds.IsEmpty) return false;
            var live = model as CubismModel;
            int index = live == null ? -1 : live.DrawableIndex(zone.Drawable);
            if (index < 0)
            {
                var local = new PointF(point.X-zone.OffsetX, point.Y-zone.OffsetY);
                if (!zone.UsesSpineMeta && model.TryTouchContains(zone.Drawable, local, out area)) return true;
                if (area > 0) return false;
                area = bounds.Width * bounds.Height;
                return bounds.Contains(point);
            }
            var mesh = live.Meshes[index];
            Vertex p = Native(model, zone, point);
            area = mesh.HitArea * model.Scale * model.Scale / (model.Size.X * model.Size.Y);
            return ContainsModelPoint(mesh, p.X, p.Y);
        }

        // Clip in native coordinates. A convex triangle clipped by four planes
        // has at most seven vertices. Reuse the two buffers on the render thread.
        [ThreadStatic] private static Vertex[] first, second;
        private static int Clip(Vertex[] input, int count, Vertex[] output, bool vertical, double limit, bool lower, double dx = 0, double dy = 0)
        {
            if (count == 0) return 0;
            Vertex a = input[count-1];
            double da = (dx != 0 || dy != 0 ? dx*a.X + dy*a.Y : vertical ? a.X : a.Y) - limit;
            int n = 0;
            for (int i = 0; i < count; i++)
            {
                Vertex b = input[i];
                double db = (dx != 0 || dy != 0 ? dx*b.X + dy*b.Y : vertical ? b.X : b.Y) - limit;
                if ((da < 0 && db > 0) || (da > 0 && db < 0))
                {
                    double f = da / (da - db);
                    output[n++] = new Vertex(a.X + (b.X-a.X)*f, a.Y + (b.Y-a.Y)*f);
                }
                if (lower ? db >= 0 : db <= 0) output[n++] = b;
                a = b;
                da = db;
            }
            return n;
        }

#if !NO_SPINE
        internal static void Slice(SpineTouchModel.Region r, double fraction)
        {
            double low = double.MaxValue, high = double.MinValue;
            foreach (var mesh in r.Pieces)
            {
                for (int j = 0; j + 2 < mesh.Indices.Length; j += 3)
                {
                    Triangle t;
                    if (!ReadTriangle(mesh, j, out t)) continue;
                    double a = t.A.X*r.Dx + t.A.Y*r.Dy, b = t.B.X*r.Dx + t.B.Y*r.Dy, c = t.C.X*r.Dx + t.C.Y*r.Dy;
                    low = Math.Min(low, Math.Min(a, Math.Min(b,c)));
                    high = Math.Max(high, Math.Max(a, Math.Max(b,c)));
                }
            }
            r.Limit = high - fraction*(high-low);
            PointF unused;
            r.Area = Measure(r, r.Box, out r.Box, out unused);
        }

        internal static double Measure(SpineTouchModel.Region r, RectangleF view, out RectangleF box, out PointF point)
        {
            if (first == null) { first = new Vertex[8]; second = new Vertex[8]; }
            double left = view.Right, right = view.Left, top = view.Bottom, bottom = view.Top;
            double total = 0, x = 0, y = 0, largest = 0;
            Vertex best = new Vertex();
            foreach (var mesh in r.Pieces)
            for (int j = 0; j + 2 < mesh.Indices.Length; j += 3)
            {
                Triangle t;
                if (!ReadTriangle(mesh, j, out t)) continue;
                first[0] = t.A; first[1] = t.B; first[2] = t.C;
                int n = Clip(first, 3, second, true, view.Left, true);
                n = Clip(second, n, first, true, view.Right, false);
                n = Clip(first, n, second, false, view.Top, true);
                n = Clip(second, n, first, false, view.Bottom, false);
                var polygon = first;
                if (r.Dx != 0 || r.Dy != 0)
                {
                    n = Clip(first, n, second, false, r.Limit, true, r.Dx, r.Dy);
                    polygon = second;
                }
                for (int i = 2; i < n; ++i)
                {
                    Vertex a = polygon[0], b = polygon[i-1], c = polygon[i];
                    double w = Math.Abs(Orient(a,b,c)) / 2;
                    double cx = (a.X+b.X+c.X)/3, cy = (a.Y+b.Y+c.Y)/3;
                    total += w; x += cx*w; y += cy*w;
                    if (w > largest) { largest = w; best = new Vertex(cx,cy); }
                }
                for (int i = 0; i < n && n >= 3; i++)
                {
                    left = Math.Min(left, polygon[i].X); right = Math.Max(right, polygon[i].X);
                    top = Math.Min(top, polygon[i].Y); bottom = Math.Max(bottom, polygon[i].Y);
                }
            }
            box = RectangleF.FromLTRB((float)left,(float)top,(float)right,(float)bottom);
            point = new PointF((float)best.X,(float)best.Y);
            if (total > 0)
                foreach (var mesh in r.Pieces)
                    if (ContainsModelPoint(mesh,x/total,y/total))
                    {
                        point = new PointF((float)(x/total),(float)(y/total));
                        break;
                    }
            return total;
        }
#endif

        internal static bool TryVisibleAnchor(PreviewModel model, TouchZone zone, RectangleF viewRect, out PointF anchor)
        {
            anchor = PointF.Empty;
            RectangleF box = zone.Bounds(model);
            if (zone.Inactive || !box.IntersectsWith(viewRect)) return false;
            var live = model as CubismModel;
            int index = live == null ? -1 : live.DrawableIndex(zone.Drawable);
            if (index < 0)
            {
                var local = viewRect;
                local.Offset(-zone.OffsetX, -zone.OffsetY);
                if (!zone.UsesSpineMeta && model.TryTouchAnchor(zone.Drawable, local, out anchor))
                {
                    anchor = new PointF(anchor.X + zone.OffsetX, anchor.Y + zone.OffsetY);
                    return true;
                }
                RectangleF precise;
                if (!zone.UsesSpineMeta && model.TryTouchBounds(zone.Drawable, out precise)) return false;
                var part = RectangleF.Intersect(box, viewRect);
                anchor = new PointF(part.Left + part.Width/2, part.Top + part.Height/2);
                return true;
            }
            var mesh = live.Meshes[index];
            var lo = Native(model, zone, new PointF(viewRect.Left, viewRect.Bottom));
            var hi = Native(model, zone, new PointF(viewRect.Right, viewRect.Top));
            if (first == null) { first = new Vertex[8]; second = new Vertex[8]; }
            double left = hi.X, top = hi.Y, right = lo.X, bottom = lo.Y, largest = 0;
            Vertex best = new Vertex();
            for (int j = 0; j + 2 < mesh.Indices.Length; j += 3)
            {
                Triangle t;
                if (!ReadTriangle(mesh, j, out t)) continue;
                first[0] = t.A; first[1] = t.B; first[2] = t.C;
                int n = Clip(first, 3, second, true, lo.X, true);
                n = Clip(second, n, first, true, hi.X, false);
                n = Clip(first, n, second, false, lo.Y, true);
                n = Clip(second, n, first, false, hi.Y, false);
                double weight = 0, x = 0, y = 0;
                for (int i = 2; i < n; i++)
                {
                    Vertex a = first[0], b = first[i-1], c = first[i];
                    double w = Math.Abs(Orient(a, b, c));
                    weight += w;
                    x += (a.X+b.X+c.X)*w;
                    y += (a.Y+b.Y+c.Y)*w;
                }
                if (weight <= 0) continue;
                if (weight > largest)
                {
                    largest = weight;
                    best = new Vertex(x/(3*weight), y/(3*weight));
                }
                for (int i = 0; i < n; i++)
                {
                    left = Math.Min(left, first[i].X); right = Math.Max(right, first[i].X);
                    top = Math.Min(top, first[i].Y); bottom = Math.Max(bottom, first[i].Y);
                }
            }
            if (largest <= 0) return false;
            Vertex center = new Vertex((left+right)/2, (top+bottom)/2);
            anchor = Canvas(model, zone, ContainsModelPoint(mesh, center.X, center.Y) ? center : best);
            return true;
        }
    }
}
