using System;
using UnityEditor;
using UnityEngine;

namespace SceneScaleAuditor.Editor
{
    public static class GameViewScreenshotCapture
    {
        public static Texture2D CaptureMainCamera(int width, int height)
        {
            var camera = Camera.main;
            if (camera == null)
            {
                camera = UnityEngine.Object.FindObjectOfType<Camera>();
            }

            if (camera == null)
            {
                throw new InvalidOperationException("当前场景没有可用于截图的 Camera。请先设置 MainCamera。");
            }

            width = Mathf.Clamp(width, 256, 4096);
            height = Mathf.Clamp(height, 256, 4096);

            var previousTarget = camera.targetTexture;
            var renderTexture = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var previousActive = RenderTexture.active;

            try
            {
                camera.targetTexture = renderTexture;
                camera.Render();
                RenderTexture.active = renderTexture;

                var screenshot = new Texture2D(width, height, TextureFormat.RGBA32, false);
                screenshot.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                screenshot.Apply();

                var bytes = screenshot.EncodeToPNG();
                UnityEngine.Object.DestroyImmediate(screenshot);
                return ArtworkClipboardImporter.SaveSceneTextureBytes(bytes, "场景截图", ".png");
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(renderTexture);
            }
        }

        public static Vector2Int GetDefaultGameViewSize()
        {
            var width = 1920;
            var height = 1080;

            try
            {
                var gameView = EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor"));
                if (gameView != null)
                {
                    var position = gameView.position;
                    if (position.width > 100f && position.height > 100f)
                    {
                        var aspect = position.width / position.height;
                        width = 1920;
                        height = Mathf.RoundToInt(width / Mathf.Max(0.0001f, aspect));
                    }
                }
            }
            catch
            {
                // Reflection-free fallback is good enough for art comparison.
            }

            return new Vector2Int(width, height);
        }
    }
}
