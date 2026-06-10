using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using SceneScaleAuditor;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace SceneScaleAuditor.Editor
{
    public sealed class SceneScaleAuditorWindow : EditorWindow
    {
        private const string WindowTitle = "场景构图检测器 v3.0";
        private readonly ScaleAuditSettings settings = new ScaleAuditSettings();
        private readonly List<ScaleAuditResult> results = new List<ScaleAuditResult>();
        private ReferenceScaleDatabase database;
        private Vector2 scroll;
        private string apiBaseUrl;
        private string apiKey;
        private string apiModel;
        private string apiStatus;
        private Texture2D sceneScreenshot;
        private string compositionReport;
        private Vector2 compositionReportScroll;
        private SceneDesignAdvice designAdvice;
        private Texture2D designIllustration;
        private string designAdviceText;
        private Vector2 designAdviceScroll;
        private readonly List<Texture2D> referenceImages = new List<Texture2D>();
        private readonly ScenePurposeInput scenePurpose = new ScenePurposeInput();
        private ReferenceDesignBrief referenceDesignBrief;
        private ReferenceDrivenDesignPlan referenceDrivenPlan;
        private Texture2D referenceDrivenGeneratedImage;
        private string referenceBriefText;
        private string referenceDrivenPlanText;
        private string referenceDrivenRawResponse;
        private string referenceDrivenReportPath;
        private string referenceDrivenImageError;
        private Vector2 referenceBriefScroll;
        private Vector2 referenceDrivenPlanScroll;
        private Vector2 referenceRawResponseScroll;

        private const string ApiBaseUrlPrefsKey = "SceneScaleAuditor.ApiBaseUrl";
        private const string ApiKeyPrefsKey = "SceneScaleAuditor.ApiKey";
        private const string ApiModelPrefsKey = "SceneScaleAuditor.ApiModel";

        [MenuItem("Tools/Xx工具箱/场景比例检测器")]
        public static void Open()
        {
            GetWindow<SceneScaleAuditorWindow>(WindowTitle);
        }

        private void OnEnable()
        {
            apiBaseUrl = EditorPrefs.GetString(ApiBaseUrlPrefsKey, "https://api.vibefree.top");
            apiKey = EditorPrefs.GetString(ApiKeyPrefsKey, string.Empty);
            apiModel = EditorPrefs.GetString(ApiModelPrefsKey, "gpt-5.4-mini");
            if (apiModel == "gpt-5.4")
            {
                apiModel = "gpt-5.4-mini";
                EditorPrefs.SetString(ApiModelPrefsKey, apiModel);
            }

            if (settings.Annotations.Count == 0)
            {
                settings.Annotations.Add(new ArtworkScaleAnnotation());
            }
        }

        private void OnGUI()
        {
            titleContent = new GUIContent(WindowTitle);
            HandlePasteShortcut();
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField(WindowTitle, EditorStyles.boldLabel);
            DrawApiStatus();
            DrawApiSettings();
            EditorGUILayout.Space(8f);
            DrawMobilePerformanceReference();
            EditorGUILayout.Space(8f);
            DrawArtworkSection();
            EditorGUILayout.Space(8f);
            DrawCompositionSection();
            EditorGUILayout.Space(8f);
            DrawDesignAdviceSection();
            EditorGUILayout.Space(8f);
            DrawReferenceDrivenDesignSection();
            EditorGUILayout.EndScrollView();
        }

        private void DrawApiStatus()
        {
            if (!string.IsNullOrEmpty(apiStatus))
            {
                EditorGUILayout.HelpBox(apiStatus, MessageType.Info);
                EditorGUILayout.Space(6f);
            }
        }

        private void DrawApiSettings()
        {
            EditorGUILayout.LabelField("API 设置", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            apiBaseUrl = EditorGUILayout.TextField("API 端点", apiBaseUrl);
            apiModel = EditorGUILayout.TextField("构图对比模型", apiModel);
            apiKey = EditorGUILayout.PasswordField("API 密钥", apiKey);
            if (EditorGUI.EndChangeCheck())
            {
                EditorPrefs.SetString(ApiBaseUrlPrefsKey, apiBaseUrl);
                EditorPrefs.SetString(ApiModelPrefsKey, apiModel);
                EditorPrefs.SetString(ApiKeyPrefsKey, apiKey);
            }
        }

        private static void DrawMobilePerformanceReference()
        {
            EditorGUILayout.LabelField("手机端空场景性能参考", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "以下数值用于不加角色、不加战斗特效、不加战斗 UI 的空场景 / 静态场景参考。最终压力仍以真机 Profiler 和 Game Stats 当前视图为准。",
                MessageType.Info);

            // 给制作同学快速对照用，只保留最常用的几项预算，不在工具里展开过长说明。
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("低端安卓：可见 Tris 5-10 万；Batches 建议 150 以下；SetPass 建议 30 以下。");
                EditorGUILayout.LabelField("中端机：可见 Tris 10-20 万；Batches 建议 200 以下；SetPass 30-60 可接受。");
                EditorGUILayout.LabelField("表现型副本：可见 Tris 20-30 万需谨慎；Batches 200-300 要重点观察。");
                EditorGUILayout.LabelField("勾边会让 Stats 里的 Tris 接近翻倍，背景、地面、墙体和大量重复道具优先关实时勾边。");
                EditorGUILayout.LabelField("灯光建议：1 盏主方向光以内；实时阴影 0-1 盏；Point Light 尽量 Baked；Reflection Probe 优先 256-512 且 Baked。");
            }
        }

        private void DrawArtworkSection()
        {
            EditorGUILayout.LabelField("原画", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("原画贴图");
                settings.Artwork = (Texture2D)EditorGUILayout.ObjectField(settings.Artwork, typeof(Texture2D), false, GUILayout.Height(EditorGUIUtility.singleLineHeight));
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("从剪贴板导入原画"))
                {
                    ImportArtworkFromClipboard();
                }

                using (new EditorGUI.DisabledScope(settings.Artwork == null))
                {
                    if (GUILayout.Button("修复当前原画尺寸设置", GUILayout.Width(150f)))
                    {
                        FixCurrentArtworkImportSettings();
                    }
                }

                if (GUILayout.Button("清空原画", GUILayout.Width(90f)))
                {
                    settings.Artwork = null;
                }
            }

            if (settings.Artwork != null)
            {
                EditorGUILayout.LabelField("原图尺寸", settings.Artwork.width + " x " + settings.Artwork.height + "，比例 " + ((float)settings.Artwork.width / settings.Artwork.height).ToString("0.###") + ":1");
                var rect = GetArtworkPreviewRect(settings.Artwork);
                EditorGUILayout.LabelField("预览尺寸", Mathf.RoundToInt(rect.width) + " x " + Mathf.RoundToInt(rect.height));
                EditorGUI.DrawRect(new Rect(rect.x - 1f, rect.y - 1f, rect.width + 2f, rect.height + 2f), new Color(0.08f, 0.08f, 0.08f));
                GUI.DrawTexture(rect, settings.Artwork, ScaleMode.StretchToFill, false);
                DrawAnnotationOverlays(rect);
            }

            settings.WarningPercent = EditorGUILayout.Slider("警告阈值 %", settings.WarningPercent, 1f, 50f);
            settings.ErrorPercent = EditorGUILayout.Slider("错误阈值 %", settings.ErrorPercent, settings.WarningPercent, 100f);
            settings.IncludeInactive = EditorGUILayout.Toggle("包含未激活物体", settings.IncludeInactive);
        }

        private void DrawDatabaseSection()
        {
            EditorGUILayout.LabelField("参考尺寸库", EditorStyles.boldLabel);
            database = (ReferenceScaleDatabase)EditorGUILayout.ObjectField("尺寸库", database, typeof(ReferenceScaleDatabase), false);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("创建默认尺寸库"))
                {
                    CreateDefaultDatabase();
                }

                using (new EditorGUI.DisabledScope(database == null))
                {
                    if (GUILayout.Button("从尺寸库添加候选物件"))
                    {
                        AddSuggestionsFromDatabase();
                    }
                }
            }
        }

        private void DrawGptSection()
        {
            EditorGUILayout.LabelField("GPT 原画识别", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            apiBaseUrl = EditorGUILayout.TextField("API 端点", apiBaseUrl);
            apiModel = EditorGUILayout.TextField("模型", apiModel);
            apiKey = EditorGUILayout.PasswordField("API 密钥", apiKey);
            if (EditorGUI.EndChangeCheck())
            {
                EditorPrefs.SetString(ApiBaseUrlPrefsKey, apiBaseUrl);
                EditorPrefs.SetString(ApiModelPrefsKey, apiModel);
                EditorPrefs.SetString(ApiKeyPrefsKey, apiKey);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(settings.Artwork == null))
                {
                    if (GUILayout.Button("识别原画并生成参考尺寸", GUILayout.Height(28f)))
                    {
                        RunApiAction(() =>
                        {
                            var recognizer = new GptArtworkScaleRecognizer(apiBaseUrl, apiKey, apiModel);
                            var annotations = recognizer.Recognize(settings.Artwork, database);
                            settings.Annotations.Clear();
                            settings.Annotations.AddRange(annotations);
                            CompleteSceneNameKeywords();
                            apiStatus = "识别完成，生成参考物件数量：" + annotations.Count;
                        });
                    }
                }
            }

            if (!string.IsNullOrEmpty(apiStatus))
            {
                EditorGUILayout.HelpBox(apiStatus, MessageType.Info);
            }
        }

        private void DrawCompositionSection()
        {
            EditorGUILayout.LabelField("构图与比例对比", EditorStyles.boldLabel);
            sceneScreenshot = (Texture2D)EditorGUILayout.ObjectField("场景截图", sceneScreenshot, typeof(Texture2D), false);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("获取主相机 Game 视图"))
                {
                    CaptureSceneScreenshotFromMainCamera();
                }

                using (new EditorGUI.DisabledScope(settings.Artwork == null || sceneScreenshot == null))
                {
                    if (GUILayout.Button("对比原画和场景构图", GUILayout.Height(24f)))
                    {
                        RunApiAction(() =>
                        {
                            var analyzer = new GptCompositionAnalyzer(apiBaseUrl, apiKey, apiModel);
                            compositionReport = analyzer.Analyze(settings.Artwork, sceneScreenshot);
                            apiStatus = "构图对比完成。";
                        });
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(compositionReport))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("分析结果", EditorStyles.boldLabel);
                    if (GUILayout.Button("复制结果", GUILayout.Width(80f)))
                    {
                        EditorGUIUtility.systemCopyBuffer = compositionReport;
                    }

                    if (GUILayout.Button("清空", GUILayout.Width(60f)))
                    {
                        compositionReport = string.Empty;
                        return;
                    }
                }

                compositionReportScroll = EditorGUILayout.BeginScrollView(
                    compositionReportScroll,
                    GUI.skin.box,
                    GUILayout.MinHeight(260f),
                    GUILayout.MaxHeight(520f));
                compositionReport = EditorGUILayout.TextArea(
                    compositionReport,
                    GUILayout.ExpandHeight(true),
                    GUILayout.MinHeight(Mathf.Max(260f, GUI.skin.textArea.CalcHeight(new GUIContent(compositionReport), Mathf.Max(200f, EditorGUIUtility.currentViewWidth - 48f)))));
                EditorGUILayout.EndScrollView();
            }
        }

        private void DrawDesignAdviceSection()
        {
            EditorGUILayout.LabelField("GPT5.5 二次设计建议", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("获取主相机场景图", GUILayout.Height(28f)))
                {
                    CaptureSceneScreenshotFromMainCamera();
                }

                using (new EditorGUI.DisabledScope(sceneScreenshot == null))
                {
                    if (GUILayout.Button("分析并生成示意图", GUILayout.Height(28f)))
                    {
                        RunApiAction(() =>
                        {
                            var advisor = new GptSceneDesignAdvisor(apiBaseUrl, apiKey);
                            designAdvice = advisor.Analyze(sceneScreenshot);
                            designAdviceText = FormatDesignAdvice(designAdvice);
                            designIllustration = DesignAdviceIllustrationGenerator.Generate(sceneScreenshot, designAdvice);
                            apiStatus = "二次设计建议完成，示意图已生成：" + AssetDatabase.GetAssetPath(designIllustration);
                        });
                    }
                }
            }

            if (designIllustration != null)
            {
                EditorGUILayout.ObjectField("示意图", designIllustration, typeof(Texture2D), false);
                var rect = GetArtworkPreviewRect(designIllustration);
                EditorGUI.DrawRect(new Rect(rect.x - 1f, rect.y - 1f, rect.width + 2f, rect.height + 2f), new Color(0.08f, 0.08f, 0.08f));
                GUI.DrawTexture(rect, designIllustration, ScaleMode.StretchToFill, false);
            }

            if (!string.IsNullOrWhiteSpace(designAdviceText))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("二次设计建议", EditorStyles.boldLabel);
                    if (GUILayout.Button("复制建议", GUILayout.Width(80f)))
                    {
                        EditorGUIUtility.systemCopyBuffer = designAdviceText;
                    }

                    if (GUILayout.Button("清空", GUILayout.Width(60f)))
                    {
                        designAdviceText = string.Empty;
                        designAdvice = null;
                        designIllustration = null;
                        return;
                    }
                }

                designAdviceScroll = EditorGUILayout.BeginScrollView(
                    designAdviceScroll,
                    GUI.skin.box,
                    GUILayout.MinHeight(260f),
                    GUILayout.MaxHeight(520f));
                designAdviceText = EditorGUILayout.TextArea(
                    designAdviceText,
                    GUILayout.ExpandHeight(true),
                    GUILayout.MinHeight(Mathf.Max(260f, GUI.skin.textArea.CalcHeight(new GUIContent(designAdviceText), Mathf.Max(200f, EditorGUIUtility.currentViewWidth - 48f)))));
                EditorGUILayout.EndScrollView();
            }
        }

        private void DrawReferenceDrivenDesignSection()
        {
            EditorGUILayout.LabelField("参考图驱动二次设计方案", EditorStyles.boldLabel);
            DrawReferenceImagesList();
            DrawScenePurposeFields();

            var hasReferenceImages = GetValidReferenceImageCount() > 0;
            var tooManyReferenceImages = GetValidReferenceImageCount() > GptReferenceDrivenDesignAdvisor.MaxReferenceImages;
            if (tooManyReferenceImages)
            {
                EditorGUILayout.HelpBox("参考图最多支持 " + GptReferenceDrivenDesignAdvisor.MaxReferenceImages + " 张，请删除多余参考图后再分析。", MessageType.Warning);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!hasReferenceImages || tooManyReferenceImages))
                {
                    if (GUILayout.Button("分析参考图", GUILayout.Height(28f)))
                    {
                        RunReferenceDrivenApiAction(AnalyzeReferenceImagesOnly);
                    }
                }

                using (new EditorGUI.DisabledScope(referenceDesignBrief == null || sceneScreenshot == null))
                {
                    if (GUILayout.Button("生成二次设计方案和参考图", GUILayout.Height(28f)))
                    {
                        RunReferenceDrivenApiAction(GenerateReferenceDrivenPlanOnly);
                    }
                }

                using (new EditorGUI.DisabledScope(!hasReferenceImages || tooManyReferenceImages || sceneScreenshot == null))
                {
                    if (GUILayout.Button("一键分析并生成参考图", GUILayout.Height(28f)))
                    {
                        RunReferenceDrivenApiAction(() =>
                        {
                            AnalyzeReferenceImagesOnly();
                            GenerateReferenceDrivenPlanOnly();
                        });
                    }
                }
            }

            if (sceneScreenshot == null)
            {
                EditorGUILayout.HelpBox("可以先分析参考图；生成最终方案前需要获取主相机场景图。", MessageType.Info);
            }

            DrawReferenceBriefOutput();
            DrawReferenceDrivenPlanOutput();
            DrawReferenceDrivenRawResponseOutput();
        }

        private void DrawReferenceImagesList()
        {
            EditorGUILayout.LabelField("参考图", EditorStyles.boldLabel);
            for (var i = 0; i < referenceImages.Count; i++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    referenceImages[i] = (Texture2D)EditorGUILayout.ObjectField("参考图 " + (i + 1), referenceImages[i], typeof(Texture2D), false);
                    if (GUILayout.Button("删除", GUILayout.Width(60f)))
                    {
                        referenceImages.RemoveAt(i);
                        i--;
                    }
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("从文件夹选择参考图", GUILayout.Width(150f)))
                {
                    ImportReferenceImagesFromFiles();
                }

                if (GUILayout.Button("添加空位", GUILayout.Width(80f)))
                {
                    referenceImages.Add(null);
                }

                using (new EditorGUI.DisabledScope(referenceImages.Count == 0))
                {
                    if (GUILayout.Button("清空参考图", GUILayout.Width(110f)))
                    {
                        referenceImages.Clear();
                        referenceDesignBrief = null;
                        referenceBriefText = string.Empty;
                    }
                }

                EditorGUILayout.LabelField("当前数量：" + GetValidReferenceImageCount() + " / " + GptReferenceDrivenDesignAdvisor.MaxReferenceImages);
            }
        }

        private void ImportReferenceImagesFromFiles()
        {
            var paths = OpenReferenceImageFilesPanel();
            if (paths == null || paths.Length == 0)
            {
                return;
            }

            var importedCount = 0;
            foreach (var path in paths)
            {
                if (GetValidReferenceImageCount() >= GptReferenceDrivenDesignAdvisor.MaxReferenceImages)
                {
                    apiStatus = "参考图最多支持 " + GptReferenceDrivenDesignAdvisor.MaxReferenceImages + " 张，已导入前 " + importedCount + " 张。";
                    break;
                }

                var texture = ArtworkClipboardImporter.ImportImageFile(path, "参考图");
                referenceImages.Add(texture);
                importedCount++;
            }

            if (importedCount > 0)
            {
                referenceDesignBrief = null;
                referenceBriefText = string.Empty;
                apiStatus = "已导入参考图：" + importedCount + " 张。";
            }
        }

        private static string[] OpenReferenceImageFilesPanel()
        {
#if UNITY_EDITOR_WIN
            var tempPath = Path.Combine(Path.GetTempPath(), "SceneScaleAuditorReferenceImages.txt");
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }

            var escapedPath = tempPath.Replace("'", "''");
            var script = "Add-Type -AssemblyName System.Windows.Forms; " +
                         "$dialog = New-Object System.Windows.Forms.OpenFileDialog; " +
                         "$dialog.Title = '选择参考图'; " +
                         "$dialog.Filter = '图片文件 (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg'; " +
                         "$dialog.Multiselect = $true; " +
                         "$dialog.RestoreDirectory = $true; " +
                         "if ($dialog.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) { " +
                         "[System.IO.File]::WriteAllLines('" + escapedPath + "', $dialog.FileNames, [System.Text.Encoding]::UTF8); exit 0 } exit 2";

            if (!RunStaPowerShell(script) || !File.Exists(tempPath))
            {
                return new string[0];
            }

            return File.ReadAllLines(tempPath, Encoding.UTF8);
#else
            var path = EditorUtility.OpenFilePanel("选择参考图", string.Empty, "png,jpg,jpeg");
            return string.IsNullOrEmpty(path) ? new string[0] : new[] { path };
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

                process.WaitForExit(30000);
                return process.ExitCode == 0;
            }
        }

        private void DrawScenePurposeFields()
        {
            EditorGUILayout.LabelField("场景用途", EditorStyles.boldLabel);
            scenePurpose.sceneUsage = EditorGUILayout.TextField("场景用途/玩法类型", scenePurpose.sceneUsage);
            scenePurpose.playerRoute = EditorGUILayout.TextField("玩家动线", scenePurpose.playerRoute);
            scenePurpose.cameraFocus = EditorGUILayout.TextField("镜头关注点", scenePurpose.cameraFocus);
            scenePurpose.targetAtmosphere = EditorGUILayout.TextField("目标氛围", scenePurpose.targetAtmosphere);
            scenePurpose.mustKeep = EditorGUILayout.TextField("必须保留内容", scenePurpose.mustKeep);
            scenePurpose.adjustableScope = EditorGUILayout.TextField("可调整范围", scenePurpose.adjustableScope);
            EditorGUILayout.LabelField("补充说明");
            scenePurpose.extraNotes = EditorGUILayout.TextArea(scenePurpose.extraNotes ?? string.Empty, GUILayout.MinHeight(60f));
        }

        private void DrawReferenceBriefOutput()
        {
            if (string.IsNullOrWhiteSpace(referenceBriefText))
            {
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("参考图分析", EditorStyles.boldLabel);
                if (GUILayout.Button("复制分析", GUILayout.Width(80f)))
                {
                    EditorGUIUtility.systemCopyBuffer = referenceBriefText;
                }
            }

            referenceBriefScroll = EditorGUILayout.BeginScrollView(referenceBriefScroll, GUI.skin.box, GUILayout.MinHeight(180f), GUILayout.MaxHeight(360f));
            DrawWrappedOutputText(referenceBriefText);
            EditorGUILayout.EndScrollView();
        }

        private void DrawReferenceDrivenPlanOutput()
        {
            if (referenceDrivenGeneratedImage != null)
            {
                EditorGUILayout.ObjectField("AI 生成参考图", referenceDrivenGeneratedImage, typeof(Texture2D), false);
                var rect = GetArtworkPreviewRect(referenceDrivenGeneratedImage);
                EditorGUI.DrawRect(new Rect(rect.x - 1f, rect.y - 1f, rect.width + 2f, rect.height + 2f), new Color(0.08f, 0.08f, 0.08f));
                GUI.DrawTexture(rect, referenceDrivenGeneratedImage, ScaleMode.StretchToFill, false);
            }
            else if (!string.IsNullOrWhiteSpace(referenceDrivenImageError))
            {
                EditorGUILayout.HelpBox("AI 生成参考图失败：" + referenceDrivenImageError, MessageType.Warning);
            }

            if (!string.IsNullOrWhiteSpace(referenceDrivenReportPath))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("报告", referenceDrivenReportPath);
                    if (GUILayout.Button("复制路径", GUILayout.Width(80f)))
                    {
                        EditorGUIUtility.systemCopyBuffer = referenceDrivenReportPath;
                    }

                    if (GUILayout.Button("打开位置", GUILayout.Width(80f)))
                    {
                        EditorUtility.RevealInFinder(Path.GetFullPath(referenceDrivenReportPath));
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(referenceDrivenPlanText))
            {
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("二次设计方案", EditorStyles.boldLabel);
                if (GUILayout.Button("复制方案", GUILayout.Width(80f)))
                {
                    EditorGUIUtility.systemCopyBuffer = referenceDrivenPlanText;
                }

                if (GUILayout.Button("清空", GUILayout.Width(60f)))
                {
                    referenceDrivenPlanText = string.Empty;
                    referenceDrivenPlan = null;
                    referenceDrivenGeneratedImage = null;
                    referenceDrivenReportPath = string.Empty;
                    return;
                }
            }

            referenceDrivenPlanScroll = EditorGUILayout.BeginScrollView(referenceDrivenPlanScroll, GUI.skin.box, GUILayout.MinHeight(260f), GUILayout.MaxHeight(520f));
            DrawWrappedOutputText(referenceDrivenPlanText);
            EditorGUILayout.EndScrollView();
        }

        private void DrawReferenceDrivenRawResponseOutput()
        {
            if (string.IsNullOrWhiteSpace(referenceDrivenRawResponse))
            {
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("AI 原始返回", EditorStyles.boldLabel);
                if (GUILayout.Button("复制原文", GUILayout.Width(80f)))
                {
                    EditorGUIUtility.systemCopyBuffer = referenceDrivenRawResponse;
                }

                if (GUILayout.Button("清空原文", GUILayout.Width(80f)))
                {
                    referenceDrivenRawResponse = string.Empty;
                    return;
                }
            }

            referenceRawResponseScroll = EditorGUILayout.BeginScrollView(referenceRawResponseScroll, GUI.skin.box, GUILayout.MinHeight(160f), GUILayout.MaxHeight(320f));
            DrawWrappedOutputText(referenceDrivenRawResponse);
            EditorGUILayout.EndScrollView();
        }

        private void DrawAnnotationSection()
        {
            EditorGUILayout.LabelField("原画物件", EditorStyles.boldLabel);

            for (var i = 0; i < settings.Annotations.Count; i++)
            {
                var annotation = settings.Annotations[i];
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                using (new EditorGUILayout.HorizontalScope())
                {
                    annotation.label = EditorGUILayout.TextField("标签", annotation.label);
                    if (GUILayout.Button("移除", GUILayout.Width(80f)))
                    {
                        settings.Annotations.RemoveAt(i);
                        i--;
                        EditorGUILayout.EndVertical();
                        continue;
                    }
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    annotation.sceneNameContains = EditorGUILayout.TextField("场景名称包含", annotation.sceneNameContains);
                    if (GUILayout.Button("补拼音", GUILayout.Width(70f)))
                    {
                        annotation.sceneNameContains = SceneNameKeywordSuggester.Complete(annotation.label, annotation.sceneNameContains);
                    }
                }
                annotation.expectedSizeMeters = EditorGUILayout.Vector3Field("期望尺寸 米", annotation.expectedSizeMeters);
                annotation.normalizedRect = EditorGUILayout.RectField("原画框选 0-1", annotation.normalizedRect);
                EditorGUILayout.EndVertical();
            }

            if (GUILayout.Button("添加原画物件"))
            {
                settings.Annotations.Add(new ArtworkScaleAnnotation());
            }
        }

        private void DrawAuditControls()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("分析当前场景", GUILayout.Height(32f)))
                {
                    results.Clear();
                    results.AddRange(SceneScaleAnalyzer.Analyze(settings));
                }

                using (new EditorGUI.DisabledScope(results.Count == 0))
                {
                    if (GUILayout.Button("导出 CSV", GUILayout.Height(32f)))
                    {
                        var path = SceneScaleAnalyzer.ExportCsv(results);
                        if (!string.IsNullOrEmpty(path))
                        {
                            Debug.Log($"场景比例检测器已导出 CSV: {path}");
                        }
                    }
                }
            }
        }

        private void DrawResults()
        {
            if (results.Count == 0)
            {
                return;
            }

            EditorGUILayout.LabelField("检测结果", EditorStyles.boldLabel);
            foreach (var result in results)
            {
                var color = GUI.color;
                GUI.color = result.Status == "Error" ? new Color(1f, 0.62f, 0.62f) :
                    result.Status == "Warning" ? new Color(1f, 0.88f, 0.5f) : new Color(0.72f, 1f, 0.72f);

                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                GUI.color = color;

                EditorGUILayout.LabelField($"{result.Annotation.label} - {result.Status}", EditorStyles.boldLabel);
                EditorGUILayout.ObjectField("匹配场景物体", result.MatchedObject, typeof(GameObject), true);
                EditorGUILayout.Vector3Field("期望尺寸 米", result.Annotation.expectedSizeMeters);
                EditorGUILayout.Vector3Field("实际尺寸 米", result.WorldBounds.size);
                EditorGUILayout.Vector3Field("差值 米", result.DeltaMeters);
                EditorGUILayout.Vector3Field("差值百分比", result.DeltaPercent);
                EditorGUILayout.FloatField("平均缩放比例", result.UniformScaleRatio);
                EditorGUILayout.EndVertical();
            }
        }

        private void DrawAnnotationOverlays(Rect imageRect)
        {
            Handles.BeginGUI();
            foreach (var annotation in settings.Annotations)
            {
                var rect = new Rect(
                    imageRect.x + annotation.normalizedRect.x * imageRect.width,
                    imageRect.y + annotation.normalizedRect.y * imageRect.height,
                    annotation.normalizedRect.width * imageRect.width,
                    annotation.normalizedRect.height * imageRect.height);

                Handles.color = Color.cyan;
                Handles.DrawAAPolyLine(2f,
                    new Vector3(rect.xMin, rect.yMin),
                    new Vector3(rect.xMax, rect.yMin),
                    new Vector3(rect.xMax, rect.yMax),
                    new Vector3(rect.xMin, rect.yMax),
                    new Vector3(rect.xMin, rect.yMin));
                GUI.Label(new Rect(rect.xMin + 4f, rect.yMin + 2f, 160f, 20f), annotation.label, EditorStyles.whiteLabel);
            }
            Handles.EndGUI();
        }

        private Rect GetArtworkPreviewRect(Texture2D texture)
        {
            var availableWidth = Mathf.Max(160f, EditorGUIUtility.currentViewWidth - 28f);
            var aspect = texture.height > 0 ? (float)texture.width / texture.height : 1f;
            var height = availableWidth / Mathf.Max(0.0001f, aspect);
            height = Mathf.Clamp(height, 160f, 420f);
            var width = height * aspect;

            if (width > availableWidth)
            {
                width = availableWidth;
                height = width / Mathf.Max(0.0001f, aspect);
            }

            var layoutRect = GUILayoutUtility.GetRect(availableWidth, height, GUILayout.ExpandWidth(true));
            return new Rect(layoutRect.x, layoutRect.y, width, height);
        }

        private void CreateDefaultDatabase()
        {
            var asset = CreateInstance<ReferenceScaleDatabase>();
            var serialized = new SerializedObject(asset);
            var sizes = serialized.FindProperty("objectSizes");
            sizes.arraySize = 5;
            SetDefaultSize(sizes.GetArrayElementAtIndex(0), "Human", new Vector3(0.45f, 1.75f, 0.28f), "human,person,character,ren,juese,人,角色");
            SetDefaultSize(sizes.GetArrayElementAtIndex(1), "Door", new Vector3(0.9f, 2.1f, 0.05f), "door,gate,men,门");
            SetDefaultSize(sizes.GetArrayElementAtIndex(2), "Chair", new Vector3(0.55f, 0.9f, 0.55f), "chair,seat,yi,yizi,椅,椅子");
            SetDefaultSize(sizes.GetArrayElementAtIndex(3), "Table", new Vector3(1.4f, 0.75f, 0.8f), "table,desk,zhuo,zhuozi,桌,桌子");
            SetDefaultSize(sizes.GetArrayElementAtIndex(4), "Car", new Vector3(1.8f, 1.5f, 4.5f), "car,vehicle,che,车辆,车");
            serialized.ApplyModifiedPropertiesWithoutUndo();

            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/SceneScaleAuditor/参考尺寸库.asset");
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();
            database = asset;
            Selection.activeObject = asset;
        }

        private static void SetDefaultSize(SerializedProperty property, string name, Vector3 size, string aliases)
        {
            property.FindPropertyRelative("objectName").stringValue = name;
            property.FindPropertyRelative("realWorldSizeMeters").vector3Value = size;
            property.FindPropertyRelative("aliases").stringValue = aliases;
        }

        private void AddSuggestionsFromDatabase()
        {
            foreach (var size in database.ObjectSizes)
            {
                settings.Annotations.Add(new ArtworkScaleAnnotation
                {
                    label = size.objectName,
                    expectedSizeMeters = size.realWorldSizeMeters,
                    sceneNameContains = SceneNameKeywordSuggester.Complete(size.objectName, string.IsNullOrWhiteSpace(size.aliases) ? size.objectName : size.aliases)
                });
            }
        }

        private void CompleteSceneNameKeywords()
        {
            foreach (var annotation in settings.Annotations)
            {
                annotation.sceneNameContains = SceneNameKeywordSuggester.Complete(annotation.label, annotation.sceneNameContains);
            }
        }

        private static string FormatDesignAdvice(SceneDesignAdvice advice)
        {
            if (advice == null)
            {
                return "没有返回二次设计建议。";
            }

            var lines = new List<string>();
            if (!string.IsNullOrWhiteSpace(advice.summary))
            {
                lines.Add("总体判断：" + advice.summary);
                lines.Add(string.Empty);
            }

            if (!string.IsNullOrWhiteSpace(advice.composition))
            {
                lines.Add("构图指导：" + advice.composition);
                lines.Add(string.Empty);
            }

            if (!string.IsNullOrWhiteSpace(advice.atmosphere))
            {
                lines.Add("氛围指导：" + advice.atmosphere);
                lines.Add(string.Empty);
            }

            if (advice.suggestions != null && advice.suggestions.Length > 0)
            {
                lines.Add("具体建议：");
                for (var i = 0; i < advice.suggestions.Length; i++)
                {
                    var item = advice.suggestions[i];
                    if (item == null)
                    {
                        continue;
                    }

                    lines.Add((i + 1) + ". " + item.title + "（优先级 " + item.priority + "）");
                    lines.Add("问题：" + item.problem);
                    lines.Add("建议：" + item.guidance);
                    lines.Add(string.Empty);
                }
            }

            return string.Join("\n", lines.ToArray());
        }

        private void AnalyzeReferenceImagesOnly()
        {
            var advisor = new GptReferenceDrivenDesignAdvisor(apiBaseUrl, apiKey);
            referenceDesignBrief = advisor.AnalyzeReferences(GetValidReferenceImages());
            referenceDrivenRawResponse = advisor.LastRawContent;
            referenceBriefText = FormatReferenceDesignBrief(referenceDesignBrief);
            apiStatus = "参考图分析完成。";
        }

        private void GenerateReferenceDrivenPlanOnly()
        {
            var advisor = new GptReferenceDrivenDesignAdvisor(apiBaseUrl, apiKey);
            referenceDrivenPlan = advisor.AnalyzeScene(referenceDesignBrief, sceneScreenshot, scenePurpose);
            referenceDrivenRawResponse = advisor.LastRawContent;
            referenceDrivenPlanText = FormatReferenceDrivenPlan(referenceDrivenPlan);
            referenceDrivenImageError = string.Empty;
            try
            {
                referenceDrivenGeneratedImage = advisor.GenerateReferenceImage(referenceDesignBrief, referenceDrivenPlan, scenePurpose);
            }
            catch (System.Exception exception)
            {
                referenceDrivenGeneratedImage = null;
                referenceDrivenImageError = exception.Message;
                Debug.LogException(exception);
            }
            referenceDrivenReportPath = SaveReferenceDrivenMarkdownReport();
            apiStatus = referenceDrivenGeneratedImage == null
                ? "参考图驱动二次设计方案完成，但 AI 生成参考图失败：" + referenceDrivenImageError
                : "参考图驱动二次设计方案完成，AI 生成参考图和报告已生成：" + referenceDrivenReportPath;
            apiStatus = "参考图驱动二次设计方案完成，报告已生成：" + referenceDrivenReportPath;
            apiStatus = referenceDrivenGeneratedImage == null
                ? "参考图驱动二次设计方案完成，但 AI 生成参考图失败：" + referenceDrivenImageError
                : "参考图驱动二次设计方案完成，AI 生成参考图和报告已生成：" + referenceDrivenReportPath;
        }

        private void RunReferenceDrivenApiAction(System.Action action)
        {
            try
            {
                apiStatus = "请求中...";
                Repaint();
                action();
            }
            catch (ReferenceDrivenDesignParseException exception)
            {
                apiStatus = "JSON 解析失败：" + exception.Message;
                referenceDrivenRawResponse = exception.RawContent;
                Debug.LogException(exception);
            }
            catch (System.Exception exception)
            {
                apiStatus = exception.Message;
                Debug.LogException(exception);
            }
        }

        private List<Texture2D> GetValidReferenceImages()
        {
            var valid = new List<Texture2D>();
            foreach (var image in referenceImages)
            {
                if (image != null)
                {
                    valid.Add(image);
                }
            }

            return valid;
        }

        private int GetValidReferenceImageCount()
        {
            var count = 0;
            foreach (var image in referenceImages)
            {
                if (image != null)
                {
                    count++;
                }
            }

            return count;
        }

        private static string FormatReferenceDesignBrief(ReferenceDesignBrief brief)
        {
            if (brief == null)
            {
                return "没有返回参考图分析。";
            }

            var lines = new List<string>();
            AddLabeledLine(lines, "总体参考方向", brief.summary);
            AddLabeledLine(lines, "共同设计语言", brief.sharedDesignLanguage);
            AddLabeledLine(lines, "构图规律", brief.compositionRules);
            AddLabeledLine(lines, "色彩与光影规律", brief.colorAndLightingRules);
            AddLabeledLine(lines, "道具与疏密规律", brief.propAndDensityRules);

            if (brief.imageInsights != null && brief.imageInsights.Length > 0)
            {
                lines.Add("单张参考图可借鉴点：");
                for (var i = 0; i < brief.imageInsights.Length; i++)
                {
                    var insight = brief.imageInsights[i];
                    if (insight == null)
                    {
                        continue;
                    }

                    lines.Add(insight.index + ". " + insight.title);
                    AddIndentedLine(lines, "可借鉴设计点", insight.usefulIdeas);
                    AddIndentedLine(lines, "构图借鉴点", insight.compositionTakeaways);
                    AddIndentedLine(lines, "氛围借鉴点", insight.atmosphereTakeaways);
                    AddIndentedLine(lines, "适用区域", insight.applicableSceneParts);
                    lines.Add(string.Empty);
                }
            }

            return string.Join("\n", lines.ToArray());
        }

        private static string FormatReferenceDrivenPlan(ReferenceDrivenDesignPlan plan)
        {
            if (plan == null)
            {
                return "没有返回二次设计方案。";
            }

            var lines = new List<string>();
            AddLabeledLine(lines, "总体判断", plan.summary);
            AddLabeledLine(lines, "目标方向", plan.targetDirection);

            if (plan.referenceApplications != null && plan.referenceApplications.Length > 0)
            {
                lines.Add("参考图借鉴：");
                foreach (var application in plan.referenceApplications)
                {
                    if (application == null)
                    {
                        continue;
                    }

                    lines.Add("- 参考图 " + application.referenceIndex + "：" + application.borrowedIdea);
                    AddIndentedLine(lines, "落地方式", application.howToApply);
                }
                lines.Add(string.Empty);
            }

            if (plan.currentSceneProblems != null && plan.currentSceneProblems.Length > 0)
            {
                lines.Add("当前主要问题：");
                for (var i = 0; i < plan.currentSceneProblems.Length; i++)
                {
                    lines.Add((i + 1) + ". " + plan.currentSceneProblems[i]);
                }
                lines.Add(string.Empty);
            }

            if (plan.suggestions != null && plan.suggestions.Length > 0)
            {
                lines.Add("具体建议：");
                for (var i = 0; i < plan.suggestions.Length; i++)
                {
                    var item = plan.suggestions[i];
                    if (item == null)
                    {
                        continue;
                    }

                    lines.Add((i + 1) + ". " + item.title + "（优先级 " + item.priority + "）");
                    AddIndentedLine(lines, "问题", item.problem);
                    AddIndentedLine(lines, "建议", item.guidance);
                    AddIndentedLine(lines, "预期收益", item.expectedBenefit);
                    lines.Add(string.Empty);
                }
            }

            AddLabeledLine(lines, "执行注意事项", plan.productionNotes);
            return string.Join("\n", lines.ToArray());
        }

        private static void DrawWrappedOutputText(string text)
        {
            var displayText = MakeOutputTextReadable(text);
            var style = new GUIStyle(EditorStyles.textArea)
            {
                wordWrap = true,
                richText = false,
                alignment = TextAnchor.UpperLeft,
                padding = new RectOffset(6, 6, 6, 6)
            };
            var width = Mathf.Max(200f, EditorGUIUtility.currentViewWidth - 88f);
            var height = Mathf.Max(48f, style.CalcHeight(new GUIContent(displayText), width));

            EditorGUILayout.TextArea(
                displayText,
                style,
                GUILayout.Width(width),
                GUILayout.MinHeight(height));
        }

        private static string MakeOutputTextReadable(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
            var builder = new StringBuilder(normalized.Length + 32);
            for (var i = 0; i < normalized.Length; i++)
            {
                var current = normalized[i];
                builder.Append(current);

                if (!ShouldBreakAfter(current))
                {
                    continue;
                }

                if (i + 1 < normalized.Length && normalized[i + 1] != '\n')
                {
                    builder.Append('\n');
                }
            }

            return builder.ToString();
        }

        private static bool ShouldBreakAfter(char value)
        {
            return value == '。' || value == '；' || value == '！' || value == '？';
        }

        private static void AddLabeledLine(List<string> lines, string label, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            lines.Add(label + "：" + value);
            lines.Add(string.Empty);
        }

        private static void AddIndentedLine(List<string> lines, string label, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            lines.Add("  " + label + "：" + value);
        }

        private string SaveReferenceDrivenMarkdownReport()
        {
            var markdown = BuildReferenceDrivenMarkdownReport();
            return ArtworkClipboardImporter.SaveSceneTextFile(markdown, "二次设计方案", ".md");
        }

        private string BuildReferenceDrivenMarkdownReport()
        {
            var builder = new StringBuilder();
            builder.AppendLine("# 参考图驱动二次设计方案");
            builder.AppendLine();
            builder.AppendLine("- 生成时间：" + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            builder.AppendLine("- 当前场景截图：" + AssetDatabase.GetAssetPath(sceneScreenshot));
            builder.AppendLine("- AI 生成参考图：" + (referenceDrivenGeneratedImage == null ? string.Empty : AssetDatabase.GetAssetPath(referenceDrivenGeneratedImage)));
            builder.AppendLine();
            builder.AppendLine("## 参考图");
            var validImages = GetValidReferenceImages();
            for (var i = 0; i < validImages.Count; i++)
            {
                builder.AppendLine("- 参考图 " + (i + 1) + "：" + AssetDatabase.GetAssetPath(validImages[i]));
            }
            builder.AppendLine();
            builder.AppendLine("## 场景用途");
            builder.AppendLine("- 场景用途/玩法类型：" + scenePurpose.sceneUsage);
            builder.AppendLine("- 玩家动线：" + scenePurpose.playerRoute);
            builder.AppendLine("- 镜头关注点：" + scenePurpose.cameraFocus);
            builder.AppendLine("- 目标氛围：" + scenePurpose.targetAtmosphere);
            builder.AppendLine("- 必须保留内容：" + scenePurpose.mustKeep);
            builder.AppendLine("- 可调整范围：" + scenePurpose.adjustableScope);
            builder.AppendLine("- 补充说明：" + scenePurpose.extraNotes);
            builder.AppendLine();
            builder.AppendLine("## 参考图分析");
            builder.AppendLine(referenceBriefText);
            builder.AppendLine();
            builder.AppendLine("## 二次设计方案");
            builder.AppendLine(referenceDrivenPlanText);
            return builder.ToString();
        }

        private void RunApiAction(System.Action action)
        {
            try
            {
                apiStatus = "请求中...";
                Repaint();
                action();
            }
            catch (System.Exception exception)
            {
                apiStatus = exception.Message;
                Debug.LogException(exception);
            }
        }

        private void ImportArtworkFromClipboard()
        {
            try
            {
                settings.Artwork = ArtworkClipboardImporter.ImportFromClipboard();
                apiStatus = "已从剪贴板导入原画到资源目录 Texs：" + settings.Artwork.width + " x " + settings.Artwork.height + "，" + AssetDatabase.GetAssetPath(settings.Artwork);
                Repaint();
            }
            catch (System.Exception exception)
            {
                apiStatus = exception.Message;
                Debug.LogException(exception);
            }
        }

        private void CaptureSceneScreenshotFromMainCamera()
        {
            try
            {
                var size = GameViewScreenshotCapture.GetDefaultGameViewSize();
                sceneScreenshot = GameViewScreenshotCapture.CaptureMainCamera(size.x, size.y);
                apiStatus = "已获取主相机 Game 视图到资源目录 Texs：" + sceneScreenshot.width + " x " + sceneScreenshot.height + "，" + AssetDatabase.GetAssetPath(sceneScreenshot);
                Repaint();
            }
            catch (System.Exception exception)
            {
                apiStatus = exception.Message;
                Debug.LogException(exception);
            }
        }

        private void FixCurrentArtworkImportSettings()
        {
            try
            {
                ArtworkClipboardImporter.FixTextureImportSettings(settings.Artwork);
                var path = AssetDatabase.GetAssetPath(settings.Artwork);
                settings.Artwork = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                apiStatus = "已修复当前原画导入设置：" + settings.Artwork.width + " x " + settings.Artwork.height + "，" + path;
                Repaint();
            }
            catch (System.Exception exception)
            {
                apiStatus = exception.Message;
                Debug.LogException(exception);
            }
        }

        private void HandlePasteShortcut()
        {
            var current = Event.current;
            if (current == null || current.type != EventType.KeyDown || current.keyCode != KeyCode.V)
            {
                return;
            }

            if (!current.control && !current.command)
            {
                return;
            }

            if (EditorGUIUtility.editingTextField)
            {
                return;
            }

            if (!ArtworkClipboardImporter.CanImportClipboard() && !string.IsNullOrWhiteSpace(EditorGUIUtility.systemCopyBuffer))
            {
                return;
            }

            ImportArtworkFromClipboard();
            current.Use();
        }
    }
}
