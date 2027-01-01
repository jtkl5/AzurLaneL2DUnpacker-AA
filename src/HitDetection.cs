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
            if (requireVisible && model.Meshes[i].Alpha <= 0) return false;
            var points = model.Meshes[i].Points;
            if (points == null || points.Length < 6) return false;
            // Some skins shrink inactive hit meshes to a point inside the canvas.
            // Cubism leaves small rounding errors there. Transparent meshes can still be active.
            float left = 1, top = 1, right = 0, bottom = 0;
            for (int p = 0; p + 1 < points.Length; p += 2)
            {
                float x = (model.Origin.X + points[p] * model.Scale) / model.Size.X;
                float y = (model.Origin.Y - points[p + 1] * model.Scale) / model.Size.Y;
                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x);
                bottom = Math.Max(bottom, y);
            }
            left = Math.Max(0, left);
            top = Math.Max(0, top);
            right = Math.Min(1, right);
            bottom = Math.Min(1, bottom);
            const float minSpan = 0.0005f;
            if (!(right - left >= minSpan && bottom - top >= minSpan)) return false;
            bounds = RectangleF.FromLTRB(left, top, right, bottom);
            return true;
        }
    }
}
