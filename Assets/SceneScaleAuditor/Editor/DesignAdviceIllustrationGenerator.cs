using System;
using UnityEditor;
using UnityEngine;

namespace SceneScaleAuditor.Editor
{
    public static class DesignAdviceIllustrationGenerator
    {
        private static readonly Color[] Palette =
        {
            new Color(1f, 0.25f, 0.18f, 0.28f),
            new Color(0.15f, 0.55f, 1f, 0.26f),
            new Color(1f, 0.78f, 0.15f, 0.28f),
            new Color(0.35f, 0.9f, 0.45f, 0.24f),
            new Color(0.85f, 0.35f, 1f, 0.24f),
            new Color(1f, 0.48f, 0.12f, 0.26f),
            new Color(0.2f, 1f, 0.9f, 0.22f)
        };

        public static Texture2D Generate(Texture2D source, SceneDesignAdvice advice)
        {
            if (source == null)
            {
                throw new InvalidOperationException("请先获取主相机 Game 视图。");
            }

            if (advice == null || advice.suggestions == null || advice.suggestions.Length == 0)
            {
                throw new InvalidOperationException("没有可用于生成示意图的二次设计建议。");
            }

            return Generate(source, advice.suggestions, "二次设计示意图");
        }

        public static Texture2D Generate(Texture2D source, SceneDesignSuggestion[] suggestions, string filePrefix)
        {
            if (source == null)
            {
                throw new InvalidOperationException("请先获取主相机 Game 视图。");
            }

            if (suggestions == null || suggestions.Length == 0)
            {
                throw new InvalidOperationException("没有可用于生成示意图的二次设计建议。");
            }

            var readable = MakeReadableCopy(source);
            var pixels = readable.GetPixels32();
            var width = readable.width;
            var height = readable.height;

            for (var i = 0; i < suggestions.Length; i++)
            {
                var suggestion = suggestions[i];
                if (suggestion == null || suggestion.rect == null)
                {
                    continue;
                }

                var color = Palette[i % Palette.Length];
                var rect = ToPixelRect(suggestion.rect, width, height);
                FillRect(pixels, width, height, rect, color);
                DrawRect(pixels, width, height, rect, WithAlpha(color, 0.95f), Mathf.Max(3, width / 360));
                DrawNumberBadge(pixels, width, height, rect.xMin + 8, rect.yMin + 8, i + 1, WithAlpha(color, 1f));
            }

            readable.SetPixels32(pixels);
            readable.Apply();
            var bytes = readable.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(readable);
            return ArtworkClipboardImporter.SaveSceneTextureBytes(bytes, string.IsNullOrWhiteSpace(filePrefix) ? "二次设计示意图" : filePrefix, ".png");
        }

        private static Texture2D MakeReadableCopy(Texture2D source)
        {
            var renderTexture = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(source, renderTexture);
            var previous = RenderTexture.active;
            RenderTexture.active = renderTexture;
            var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            copy.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(renderTexture);
            return copy;
        }

        private static RectInt ToPixelRect(NormalizedDesignRect normalized, int width, int height)
        {
            var x = Mathf.RoundToInt(Mathf.Clamp01(normalized.x) * width);
            var y = Mathf.RoundToInt(Mathf.Clamp01(normalized.y) * height);
            var w = Mathf.RoundToInt(Mathf.Clamp01(normalized.width) * width);
            var h = Mathf.RoundToInt(Mathf.Clamp01(normalized.height) * height);
            w = Mathf.Clamp(w, 24, width);
            h = Mathf.Clamp(h, 24, height);
            x = Mathf.Clamp(x, 0, Mathf.Max(0, width - w));
            y = Mathf.Clamp(y, 0, Mathf.Max(0, height - h));
            return new RectInt(x, y, w, h);
        }

        private static void FillRect(Color32[] pixels, int width, int height, RectInt rect, Color color)
        {
            var overlay = (Color32)color;
            for (var y = rect.yMin; y < rect.yMax; y++)
            {
                for (var x = rect.xMin; x < rect.xMax; x++)
                {
                    var index = y * width + x;
                    pixels[index] = Blend(pixels[index], overlay);
                }
            }
        }

        private static void DrawRect(Color32[] pixels, int width, int height, RectInt rect, Color color, int thickness)
        {
            var c = (Color32)color;
            for (var t = 0; t < thickness; t++)
            {
                DrawHorizontal(pixels, width, height, rect.xMin, rect.xMax, rect.yMin + t, c);
                DrawHorizontal(pixels, width, height, rect.xMin, rect.xMax, rect.yMax - 1 - t, c);
                DrawVertical(pixels, width, height, rect.xMin + t, rect.yMin, rect.yMax, c);
                DrawVertical(pixels, width, height, rect.xMax - 1 - t, rect.yMin, rect.yMax, c);
            }
        }

        private static void DrawNumberBadge(Color32[] pixels, int width, int height, int x, int y, int number, Color color)
        {
            var size = Mathf.Max(28, width / 48);
            var rect = new RectInt(Mathf.Clamp(x, 0, width - size), Mathf.Clamp(y, 0, height - size), size, size);
            FillRect(pixels, width, height, rect, WithAlpha(Color.black, 0.68f));
            DrawRect(pixels, width, height, rect, color, Mathf.Max(2, size / 14));
            DrawDigit(pixels, width, height, rect, number % 10, Color.white);
        }

        private static void DrawDigit(Color32[] pixels, int width, int height, RectInt rect, int digit, Color color)
        {
            var segments = GetSegments(digit);
            var c = (Color32)color;
            var pad = Mathf.Max(5, rect.width / 5);
            var thick = Mathf.Max(3, rect.width / 9);
            var left = rect.xMin + pad;
            var right = rect.xMax - pad;
            var top = rect.yMin + pad;
            var mid = rect.yMin + rect.height / 2;
            var bottom = rect.yMax - pad;

            if (segments[0]) FillSolid(pixels, width, height, left, top, right - left, thick, c);
            if (segments[1]) FillSolid(pixels, width, height, right - thick, top, thick, mid - top, c);
            if (segments[2]) FillSolid(pixels, width, height, right - thick, mid, thick, bottom - mid, c);
            if (segments[3]) FillSolid(pixels, width, height, left, bottom - thick, right - left, thick, c);
            if (segments[4]) FillSolid(pixels, width, height, left, mid, thick, bottom - mid, c);
            if (segments[5]) FillSolid(pixels, width, height, left, top, thick, mid - top, c);
            if (segments[6]) FillSolid(pixels, width, height, left, mid - thick / 2, right - left, thick, c);
        }

        private static bool[] GetSegments(int digit)
        {
            switch (digit)
            {
                case 1: return new[] { false, true, true, false, false, false, false };
                case 2: return new[] { true, true, false, true, true, false, true };
                case 3: return new[] { true, true, true, true, false, false, true };
                case 4: return new[] { false, true, true, false, false, true, true };
                case 5: return new[] { true, false, true, true, false, true, true };
                case 6: return new[] { true, false, true, true, true, true, true };
                case 7: return new[] { true, true, true, false, false, false, false };
                case 8: return new[] { true, true, true, true, true, true, true };
                case 9: return new[] { true, true, true, true, false, true, true };
                default: return new[] { true, true, true, true, true, true, false };
            }
        }

        private static void FillSolid(Color32[] pixels, int width, int height, int x, int y, int w, int h, Color32 color)
        {
            for (var yy = Mathf.Max(0, y); yy < Mathf.Min(height, y + h); yy++)
            {
                for (var xx = Mathf.Max(0, x); xx < Mathf.Min(width, x + w); xx++)
                {
                    pixels[yy * width + xx] = color;
                }
            }
        }

        private static void DrawHorizontal(Color32[] pixels, int width, int height, int xMin, int xMax, int y, Color32 color)
        {
            if (y < 0 || y >= height) return;
            for (var x = Mathf.Max(0, xMin); x < Mathf.Min(width, xMax); x++) pixels[y * width + x] = color;
        }

        private static void DrawVertical(Color32[] pixels, int width, int height, int x, int yMin, int yMax, Color32 color)
        {
            if (x < 0 || x >= width) return;
            for (var y = Mathf.Max(0, yMin); y < Mathf.Min(height, yMax); y++) pixels[y * width + x] = color;
        }

        private static Color32 Blend(Color32 baseColor, Color32 overlay)
        {
            var a = overlay.a / 255f;
            return new Color32(
                (byte)Mathf.RoundToInt(baseColor.r * (1f - a) + overlay.r * a),
                (byte)Mathf.RoundToInt(baseColor.g * (1f - a) + overlay.g * a),
                (byte)Mathf.RoundToInt(baseColor.b * (1f - a) + overlay.b * a),
                255);
        }

        private static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }
    }
}
