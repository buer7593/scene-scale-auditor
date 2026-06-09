using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace SceneScaleAuditor.Editor
{
    public static class SceneScaleAnalyzer
    {
        public static List<ScaleAuditResult> Analyze(ScaleAuditSettings settings)
        {
            var results = new List<ScaleAuditResult>();
            var sceneObjects = FindRenderableObjects(settings.IncludeInactive);

            foreach (var annotation in settings.Annotations)
            {
                var matched = FindBestMatch(sceneObjects, annotation.sceneNameContains);
                if (matched == null)
                {
                    results.Add(new ScaleAuditResult
                    {
                        Annotation = annotation,
                        Status = "Missing scene match"
                    });
                    continue;
                }

                var bounds = CalculateWorldBounds(matched);
                var expected = SanitizeSize(annotation.expectedSizeMeters);
                var actual = SanitizeSize(bounds.size);
                var delta = actual - expected;
                var percent = new Vector3(
                    Percent(delta.x, expected.x),
                    Percent(delta.y, expected.y),
                    Percent(delta.z, expected.z));

                results.Add(new ScaleAuditResult
                {
                    Annotation = annotation,
                    MatchedObject = matched,
                    WorldBounds = bounds,
                    DeltaMeters = delta,
                    DeltaPercent = percent,
                    UniformScaleRatio = AverageAxisRatio(actual, expected),
                    Status = GetStatus(percent, settings.WarningPercent, settings.ErrorPercent)
                });
            }

            return results;
        }

        public static string ExportCsv(IReadOnlyList<ScaleAuditResult> results)
        {
            var path = EditorUtility.SaveFilePanel(
                "导出场景比例检测 CSV",
                Application.dataPath,
                "scene-scale-audit.csv",
                "csv");

            if (string.IsNullOrEmpty(path))
            {
                return null;
            }

            var builder = new StringBuilder();
            builder.AppendLine("Label,Scene Object,Expected X,Expected Y,Expected Z,Actual X,Actual Y,Actual Z,Delta X %,Delta Y %,Delta Z %,Uniform Ratio,Status");

            foreach (var result in results)
            {
                var expected = result.Annotation.expectedSizeMeters;
                var actual = result.WorldBounds.size;
                builder.AppendCsv(result.Annotation.label);
                builder.AppendCsv(result.MatchedObject != null ? result.MatchedObject.name : string.Empty);
                builder.AppendCsv(expected.x);
                builder.AppendCsv(expected.y);
                builder.AppendCsv(expected.z);
                builder.AppendCsv(actual.x);
                builder.AppendCsv(actual.y);
                builder.AppendCsv(actual.z);
                builder.AppendCsv(result.DeltaPercent.x);
                builder.AppendCsv(result.DeltaPercent.y);
                builder.AppendCsv(result.DeltaPercent.z);
                builder.AppendCsv(result.UniformScaleRatio);
                builder.AppendCsv(result.Status, true);
            }

            File.WriteAllText(path, builder.ToString(), Encoding.UTF8);
            AssetDatabase.Refresh();
            return path;
        }

        private static IReadOnlyList<GameObject> FindRenderableObjects(bool includeInactive)
        {
#if UNITY_2022_2_OR_NEWER
            return UnityEngine.Object
                .FindObjectsByType<Renderer>(includeInactive ? FindObjectsInactive.Include : FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Select(renderer => renderer.gameObject)
                .Distinct()
                .ToList();
#else
            return UnityEngine.Object
                .FindObjectsOfType<Renderer>(includeInactive)
                .Select(renderer => renderer.gameObject)
                .Distinct()
                .ToList();
#endif
        }

        private static GameObject FindBestMatch(IReadOnlyList<GameObject> objects, string nameContains)
        {
            if (string.IsNullOrWhiteSpace(nameContains))
            {
                return null;
            }

            var tokens = nameContains
                .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(token => token.Trim())
                .Where(token => token.Length > 0)
                .ToArray();

            return objects
                .Select(obj => new
                {
                    Object = obj,
                    Score = tokens.Count(token => obj.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                })
                .Where(item => item.Score > 0)
                .OrderByDescending(item => item.Score)
                .ThenBy(item => item.Object.name.Length)
                .Select(item => item.Object)
                .FirstOrDefault();
        }

        private static Bounds CalculateWorldBounds(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                return new Bounds(root.transform.position, Vector3.zero);
            }

            var bounds = renderers[0].bounds;
            for (var i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            return bounds;
        }

        private static Vector3 SanitizeSize(Vector3 size)
        {
            return new Vector3(Mathf.Max(size.x, 0.0001f), Mathf.Max(size.y, 0.0001f), Mathf.Max(size.z, 0.0001f));
        }

        private static float Percent(float delta, float expected)
        {
            return Mathf.Abs(expected) < 0.0001f ? 0f : delta / expected * 100f;
        }

        private static float AverageAxisRatio(Vector3 actual, Vector3 expected)
        {
            var ratios = new List<float>(3);
            if (expected.x > 0.0001f) ratios.Add(actual.x / expected.x);
            if (expected.y > 0.0001f) ratios.Add(actual.y / expected.y);
            if (expected.z > 0.0001f) ratios.Add(actual.z / expected.z);
            return ratios.Count == 0 ? 1f : ratios.Average();
        }

        private static string GetStatus(Vector3 percent, float warningPercent, float errorPercent)
        {
            var max = Mathf.Max(Mathf.Abs(percent.x), Mathf.Abs(percent.y), Mathf.Abs(percent.z));
            if (max >= errorPercent) return "Error";
            if (max >= warningPercent) return "Warning";
            return "OK";
        }

        private static void AppendCsv(this StringBuilder builder, string value, bool endLine = false)
        {
            builder.Append('"');
            builder.Append((value ?? string.Empty).Replace("\"", "\"\""));
            builder.Append('"');
            builder.Append(endLine ? '\n' : ',');
        }

        private static void AppendCsv(this StringBuilder builder, float value, bool endLine = false)
        {
            builder.Append(value.ToString("0.####", CultureInfo.InvariantCulture));
            builder.Append(endLine ? '\n' : ',');
        }
    }
}
