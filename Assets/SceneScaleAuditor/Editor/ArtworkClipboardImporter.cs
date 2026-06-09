using System;
using System.IO;
using System.Diagnostics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace SceneScaleAuditor.Editor
{
    public static class ArtworkClipboardImporter
    {
        private const string FallbackImportFolder = "Assets/Texs";

        public static bool CanImportClipboard()
        {
            var text = EditorGUIUtility.systemCopyBuffer;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            text = text.Trim().Trim('"');
            if (text.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (Uri.TryCreate(text, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                return true;
            }

            return File.Exists(text) && IsSupportedImagePath(text);
        }

        public static Texture2D ImportFromClipboard()
        {
            var text = EditorGUIUtility.systemCopyBuffer;
            if (string.IsNullOrWhiteSpace(text))
            {
                return ImportNativeClipboardAsset();
            }

            text = text.Trim().Trim('"');
            if (text.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
            {
                return ImportDataUrl(text);
            }

            if (Uri.TryCreate(text, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                return ImportUrl(text);
            }

            if (File.Exists(text))
            {
                return ImportFile(text);
            }

            var nativeAsset = TryImportNativeClipboardAsset();
            if (nativeAsset != null)
            {
                return nativeAsset;
            }

            throw new InvalidOperationException("剪贴板内容不是有效图片路径、图片 URL、data:image base64 或系统图片。");
        }

        private static Texture2D ImportDataUrl(string dataUrl)
        {
            var comma = dataUrl.IndexOf(',');
            if (comma < 0)
            {
                throw new InvalidOperationException("data:image 内容格式不正确。");
            }

            var header = dataUrl.Substring(0, comma);
            var extension = header.IndexOf("jpeg", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            header.IndexOf("jpg", StringComparison.OrdinalIgnoreCase) >= 0 ? ".jpg" : ".png";
            var bytes = Convert.FromBase64String(dataUrl.Substring(comma + 1));
            return SaveBytes(bytes, extension);
        }

        private static Texture2D ImportUrl(string url)
        {
            using (var request = UnityWebRequest.Get(url))
            {
                var operation = request.SendWebRequest();
                while (!operation.isDone)
                {
                    System.Threading.Thread.Sleep(20);
                }

#if UNITY_2020_2_OR_NEWER
                if (request.result != UnityWebRequest.Result.Success)
#else
                if (request.isNetworkError || request.isHttpError)
#endif
                {
                    throw new InvalidOperationException("图片 URL 下载失败：" + request.error);
                }

                var extension = Path.GetExtension(new Uri(url).AbsolutePath);
                if (string.IsNullOrEmpty(extension))
                {
                    extension = ".png";
                }

                return SaveBytes(request.downloadHandler.data, extension);
            }
        }

        private static Texture2D ImportFile(string sourcePath)
        {
            return ImportImageFile(sourcePath, "原画");
        }

        public static Texture2D ImportImageFile(string sourcePath, string filePrefix)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            {
                throw new InvalidOperationException("图片文件不存在：" + sourcePath);
            }

            if (!IsSupportedImagePath(sourcePath))
            {
                throw new InvalidOperationException("不支持的图片格式：" + sourcePath);
            }

            var extension = Path.GetExtension(sourcePath);
            if (string.IsNullOrEmpty(extension))
            {
                extension = ".png";
            }

            return SaveBytes(File.ReadAllBytes(sourcePath), extension, string.IsNullOrWhiteSpace(filePrefix) ? "图片" : filePrefix);
        }

        private static Texture2D SaveBytes(byte[] bytes, string extension)
        {
            return SaveBytes(bytes, extension, "原画");
        }

        private static Texture2D SaveBytes(byte[] bytes, string extension, string filePrefix)
        {
            extension = NormalizeImageExtension(extension);
            var assetPath = AssetDatabase.GenerateUniqueAssetPath(GetSceneTexFolder() + "/" + filePrefix + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + extension);
            return SaveBytesToAsset(bytes, assetPath);
        }

        public static Texture2D SaveSceneTextureBytes(byte[] bytes, string filePrefix, string extension)
        {
            extension = NormalizeImageExtension(extension);
            if (string.IsNullOrWhiteSpace(filePrefix))
            {
                filePrefix = "截图";
            }

            var assetPath = AssetDatabase.GenerateUniqueAssetPath(GetSceneTexFolder() + "/" + filePrefix + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + extension);
            return SaveBytesToAsset(bytes, assetPath);
        }

        public static string SaveSceneTextFile(string text, string filePrefix, string extension)
        {
            if (string.IsNullOrWhiteSpace(filePrefix))
            {
                filePrefix = "报告";
            }

            extension = NormalizeTextExtension(extension);
            var assetPath = AssetDatabase.GenerateUniqueAssetPath(GetSceneTexFolder() + "/" + filePrefix + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + extension);
            File.WriteAllText(assetPath, text ?? string.Empty, System.Text.Encoding.UTF8);
            AssetDatabase.ImportAsset(assetPath);
            return assetPath;
        }

        private static Texture2D SaveBytesToAsset(byte[] bytes, string assetPath)
        {
            File.WriteAllBytes(assetPath, bytes);
            AssetDatabase.ImportAsset(assetPath);

            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                ApplyTextureImportSettings(importer);
            }

            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (texture == null)
            {
                throw new InvalidOperationException("图片已保存，但 Unity 没有成功导入为 Texture2D：" + assetPath);
            }

            Selection.activeObject = texture;
            return texture;
        }

        private static string NormalizeImageExtension(string extension)
        {
            extension = extension.ToLowerInvariant();
            if (extension == ".jpeg")
            {
                return ".jpg";
            }

            if (extension == ".jpg" || extension == ".png")
            {
                return extension;
            }

            return ".png";
        }

        private static string NormalizeTextExtension(string extension)
        {
            if (string.IsNullOrWhiteSpace(extension))
            {
                return ".txt";
            }

            extension = extension.ToLowerInvariant();
            return extension[0] == '.' ? extension : "." + extension;
        }

        private static bool IsSupportedImagePath(string path)
        {
            var extension = Path.GetExtension(path).ToLowerInvariant();
            return extension == ".png" || extension == ".jpg" || extension == ".jpeg";
        }

        private static Texture2D ImportNativeClipboardAsset()
        {
            var texture = TryImportNativeClipboardAsset();
            if (texture != null)
            {
                return texture;
            }

            throw new InvalidOperationException("剪贴板里没有可导入的图片。请复制图片文件路径、图片 URL，或直接复制一张位图图片。");
        }

        private static Texture2D TryImportNativeClipboardAsset()
        {
            var fileTexture = TryImportNativeClipboardFile();
            if (fileTexture != null)
            {
                return fileTexture;
            }

            return TryImportNativeClipboardImage();
        }

        private static Texture2D TryImportNativeClipboardFile()
        {
#if UNITY_EDITOR_WIN
            try
            {
                var tempPath = Path.Combine(Path.GetTempPath(), "SceneScaleAuditorClipboardFile.txt");
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }

                var escapedPath = tempPath.Replace("'", "''");
                var script = "Add-Type -AssemblyName System.Windows.Forms; " +
                             "if ([System.Windows.Forms.Clipboard]::ContainsFileDropList()) { " +
                             "$files=[System.Windows.Forms.Clipboard]::GetFileDropList(); " +
                             "foreach ($file in $files) { " +
                             "$ext=[System.IO.Path]::GetExtension($file).ToLowerInvariant(); " +
                             "if ($ext -eq '.png' -or $ext -eq '.jpg' -or $ext -eq '.jpeg') { " +
                             "[System.IO.File]::WriteAllText('" + escapedPath + "', $file, [System.Text.Encoding]::UTF8); exit 0 } } } exit 2";

                if (!RunStaPowerShell(script) || !File.Exists(tempPath))
                {
                    return null;
                }

                var sourcePath = File.ReadAllText(tempPath, System.Text.Encoding.UTF8);
                return File.Exists(sourcePath) ? ImportFile(sourcePath) : null;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                return null;
            }
#else
            return null;
#endif
        }

        private static Texture2D TryImportNativeClipboardImage()
        {
#if UNITY_EDITOR_WIN
            try
            {
                var assetPath = AssetDatabase.GenerateUniqueAssetPath(GetSceneTexFolder() + "/原画_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
                var fullPath = Path.GetFullPath(assetPath);
                var escapedPath = fullPath.Replace("'", "''");
                var script = "Add-Type -AssemblyName System.Windows.Forms; " +
                             "if ([System.Windows.Forms.Clipboard]::ContainsImage()) { " +
                             "$img=[System.Windows.Forms.Clipboard]::GetImage(); " +
                             "$img.Save('" + escapedPath + "', [System.Drawing.Imaging.ImageFormat]::Png); " +
                             "$img.Dispose(); exit 0 } exit 2";

                if (!RunStaPowerShell(script) || !File.Exists(fullPath))
                {
                    return null;
                }

                AssetDatabase.ImportAsset(assetPath);
                var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer != null)
                {
                    ApplyTextureImportSettings(importer);
                }

                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
                Selection.activeObject = texture;
                return texture;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                return null;
            }
#else
            return null;
#endif
        }

        private static bool RunStaPowerShell(string script)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -STA -ExecutionPolicy Bypass -Command \"" + script.Replace("\"", "\\\"") + "\"",
                CreateNoWindow = true,
                UseShellExecute = false
            };

            using (var process = Process.Start(startInfo))
            {
                if (process == null)
                {
                    return false;
                }

                process.WaitForExit(5000);
                return process.ExitCode == 0;
            }
        }

        public static void FixTextureImportSettings(Texture2D texture)
        {
            if (texture == null)
            {
                throw new InvalidOperationException("请先选择原画贴图。");
            }

            var assetPath = AssetDatabase.GetAssetPath(texture);
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                throw new InvalidOperationException("当前原画不是可修改导入设置的 TextureImporter 贴图。");
            }

            ApplyTextureImportSettings(importer);
        }

        private static void ApplyTextureImportSettings(TextureImporter importer)
        {
            importer.textureType = TextureImporterType.Default;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = 8192;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.isReadable = true;
            importer.SaveAndReimport();
        }

        private static string GetSceneTexFolder()
        {
            var scene = SceneManager.GetActiveScene();
            var scenePath = scene.path;
            if (string.IsNullOrEmpty(scenePath))
            {
                EnsureAssetFolder(FallbackImportFolder);
                return FallbackImportFolder;
            }

            var parentFolder = Path.GetDirectoryName(scenePath)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(parentFolder))
            {
                parentFolder = "Assets";
            }

            var mappedFolder = TryGetBattleMapTexsFolder(parentFolder);
            var texFolder = string.IsNullOrEmpty(mappedFolder) ? parentFolder + "/Texs" : mappedFolder;
            EnsureAssetFolder(texFolder);
            return texFolder;
        }

        private static string TryGetBattleMapTexsFolder(string sceneParentFolder)
        {
            if (string.IsNullOrEmpty(sceneParentFolder))
            {
                return null;
            }

            var normalized = sceneParentFolder.Replace('\\', '/');
            var sceneName = Path.GetFileName(normalized);
            if (string.IsNullOrEmpty(sceneName))
            {
                return null;
            }

            if (normalized.IndexOf("/Res/ArtEx/ModuleScenes/", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return null;
            }

            return "Assets/Res/Art/Maps/BattleMap/" + sceneName + "/Texs";
        }

        private static void EnsureAssetFolder(string folder)
        {
            var normalized = folder.Replace('\\', '/').Trim('/');
            var parts = normalized.Split('/');
            if (parts.Length == 0 || parts[0] != "Assets")
            {
                throw new InvalidOperationException("导入目录必须在 Assets 下：" + folder);
            }

            var current = "Assets";
            for (var i = 1; i < parts.Length; i++)
            {
                var next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }
    }
}
