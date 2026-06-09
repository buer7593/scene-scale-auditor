using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

namespace SceneScaleAuditor.Editor
{
    public sealed class GptReferenceDrivenDesignAdvisor
    {
        public const int MaxReferenceImages = 8;

        private readonly string baseUrl;
        private readonly string apiKey;

        public string LastRawContent { get; private set; }

        public GptReferenceDrivenDesignAdvisor(string baseUrl, string apiKey)
        {
            this.baseUrl = NormalizeBaseUrl(baseUrl);
            this.apiKey = apiKey;
        }

        public ReferenceDesignBrief AnalyzeReferences(List<Texture2D> referenceImages)
        {
            ValidateApiKey();
            ValidateReferenceImages(referenceImages);

            var content = new List<ChatContent>
            {
                ChatContent.Text(BuildReferencePrompt())
            };

            for (var i = 0; i < referenceImages.Count; i++)
            {
                content.Add(ChatContent.Text("参考图 " + (i + 1) + "："));
                content.Add(ChatContent.Image(LoadTextureAsDataUrl(referenceImages[i])));
            }

            var responseJson = PostJson(baseUrl + "/chat/completions", BuildRequestJson(content.ToArray(), 0.15f));
            LastRawContent = ExtractMessageContent(responseJson);
            ReferenceDesignBrief brief;
            try
            {
                brief = JsonUtility.FromJson<ReferenceDesignBrief>(ExtractJsonObject(LastRawContent));
            }
            catch (ReferenceDrivenDesignParseException)
            {
                throw;
            }
            catch (Exception exception)
            {
                throw new ReferenceDrivenDesignParseException("参考图分析 JSON 解析失败：" + exception.Message, LastRawContent);
            }

            if (brief == null || string.IsNullOrWhiteSpace(brief.summary))
            {
                throw new ReferenceDrivenDesignParseException("参考图分析 JSON 缺少 summary。", LastRawContent);
            }

            return brief;
        }

        public ReferenceDrivenDesignPlan AnalyzeScene(ReferenceDesignBrief brief, Texture2D sceneScreenshot, ScenePurposeInput purpose)
        {
            ValidateApiKey();
            if (brief == null)
            {
                throw new InvalidOperationException("请先分析参考图，生成参考图分析摘要。");
            }

            if (sceneScreenshot == null)
            {
                throw new InvalidOperationException("请先获取主相机 Game 视图。");
            }

            if (purpose == null)
            {
                purpose = new ScenePurposeInput();
            }

            var content = new List<ChatContent>
            {
                ChatContent.Text(BuildScenePrompt()),
                ChatContent.Text("参考图分析 JSON：\n" + JsonUtility.ToJson(brief)),
                ChatContent.Text("场景用途字段：\n" + FormatPurposeForPrompt(purpose)),
                ChatContent.Text("当前 Unity 主相机场景截图："),
                ChatContent.Image(LoadTextureAsDataUrl(sceneScreenshot))
            };

            var responseJson = PostJson(baseUrl + "/chat/completions", BuildRequestJson(content.ToArray(), 0.2f));
            LastRawContent = ExtractMessageContent(responseJson);
            ReferenceDrivenDesignPlan plan;
            try
            {
                plan = JsonUtility.FromJson<ReferenceDrivenDesignPlan>(ExtractJsonObject(LastRawContent));
            }
            catch (ReferenceDrivenDesignParseException)
            {
                throw;
            }
            catch (Exception exception)
            {
                throw new ReferenceDrivenDesignParseException("二次设计方案 JSON 解析失败：" + exception.Message, LastRawContent);
            }

            if (plan == null || string.IsNullOrWhiteSpace(plan.summary))
            {
                throw new ReferenceDrivenDesignParseException("二次设计方案 JSON 缺少 summary。", LastRawContent);
            }

            return plan;
        }

        public Texture2D GenerateReferenceImage(ReferenceDesignBrief brief, ReferenceDrivenDesignPlan plan, ScenePurposeInput purpose)
        {
            ValidateApiKey();
            if (brief == null)
            {
                throw new InvalidOperationException("请先分析参考图，生成参考图分析摘要。");
            }

            if (plan == null)
            {
                throw new InvalidOperationException("请先生成二次设计方案。");
            }

            if (purpose == null)
            {
                purpose = new ScenePurposeInput();
            }

            var requestJson = BuildImageGenerationRequestJson(BuildImageGenerationPrompt(brief, plan, purpose));
            var responseJson = PostJson(baseUrl + "/images/generations", requestJson);
            LastRawContent = responseJson;
            var bytes = ExtractGeneratedImageBytes(responseJson);
            return ArtworkClipboardImporter.SaveSceneTextureBytes(bytes, "二次设计参考图", ".png");
        }

        private static string BuildReferencePrompt()
        {
            var builder = new StringBuilder();
            builder.AppendLine("你是资深 2.5D 风格化 Unity 游戏场景美术指导。以下多张图片是项目生产参考图。");
            builder.AppendLine("请先分析每张图可借鉴的具体做法，再总结多张图共同形成的项目级设计规范。");
            builder.AppendLine("只返回 JSON，不要 Markdown，不要解释。JSON 顶层必须是对象。");
            builder.AppendLine("字段格式：{\"summary\":\"总体参考方向\",\"sharedDesignLanguage\":\"共同设计语言\",\"compositionRules\":\"构图规律\",\"colorAndLightingRules\":\"色彩与光影规律\",\"propAndDensityRules\":\"道具与疏密规律\",\"imageInsights\":[{\"index\":1,\"title\":\"参考主题\",\"usefulIdeas\":\"可借鉴设计点\",\"compositionTakeaways\":\"构图借鉴点\",\"atmosphereTakeaways\":\"氛围借鉴点\",\"applicableSceneParts\":\"适合应用到当前场景的区域或模块\"}]}");
            builder.AppendLine("不要只说高级、丰富、有氛围，要转成可执行的美术语言，例如：前景遮挡比例、中心留白、边缘围合、明暗焦点、暖冷对比、道具疏密节奏、入口/出口引导。");
            return builder.ToString();
        }

        private static string BuildScenePrompt()
        {
            var builder = new StringBuilder();
            builder.AppendLine("你是资深游戏场景二次设计美术指导。请根据参考图分析、场景用途字段和当前 Unity 主相机场景截图，输出可直接给场景美术执行的二次设计方案。");
            builder.AppendLine("只返回 JSON，不要 Markdown，不要解释。坐标 rect 为归一化 0-1，基于整张场景截图左上角。JSON 顶层必须是对象。");
            builder.AppendLine("字段格式：{\"summary\":\"总体判断\",\"targetDirection\":\"当前场景目标方向\",\"referenceApplications\":[{\"referenceIndex\":1,\"borrowedIdea\":\"借鉴点\",\"howToApply\":\"如何应用到当前场景\"}],\"currentSceneProblems\":[\"问题1\"],\"suggestions\":[{\"title\":\"建议标题\",\"problem\":\"当前问题\",\"guidance\":\"具体调整指导\",\"expectedBenefit\":\"预期收益\",\"rect\":{\"x\":0.1,\"y\":0.2,\"width\":0.3,\"height\":0.2},\"priority\":1}],\"productionNotes\":\"执行注意事项\"}");
            builder.AppendLine("请给 4-8 条 suggestions。priority 1 最高，3 最低。每条建议要优先考虑玩法可读性、美术方向和制作可执行性。");
            builder.AppendLine("如果建议来自参考图，请在 referenceApplications 或 guidance 中明确说明借鉴了哪张参考图的什么做法。");
            return builder.ToString();
        }

        private static string BuildImageGenerationPrompt(ReferenceDesignBrief brief, ReferenceDrivenDesignPlan plan, ScenePurposeInput purpose)
        {
            var builder = new StringBuilder();
            builder.AppendLine("生成一张 2.5D 风格化游戏场景二次设计参考图，画面是 Unity 主相机场景改造后的效果参考。");
            builder.AppendLine("目标：不是标注图，不要文字、编号、箭头、UI、色块框、网格线或对比说明；要像一张可以给场景美术参考的完整概念图。");
            builder.AppendLine("视角：保持俯视 2.5D / 等距偏俯视游戏镜头，中心区域保留可读的玩法/行走空间，边缘用建筑、植被、道具形成围合。");
            builder.AppendLine("场景用途：");
            builder.AppendLine(FormatPurposeForPrompt(purpose));
            builder.AppendLine("参考图总结：");
            builder.AppendLine("总体参考方向：" + brief.summary);
            builder.AppendLine("共同设计语言：" + brief.sharedDesignLanguage);
            builder.AppendLine("构图规律：" + brief.compositionRules);
            builder.AppendLine("色彩与光影规律：" + brief.colorAndLightingRules);
            builder.AppendLine("道具与疏密规律：" + brief.propAndDensityRules);
            builder.AppendLine("最终二次设计方案：");
            builder.AppendLine("总体判断：" + plan.summary);
            builder.AppendLine("目标方向：" + plan.targetDirection);
            if (plan.referenceApplications != null)
            {
                foreach (var application in plan.referenceApplications)
                {
                    if (application == null)
                    {
                        continue;
                    }

                    builder.AppendLine("参考图 " + application.referenceIndex + " 借鉴：" + application.borrowedIdea + "；落地方式：" + application.howToApply);
                }
            }

            if (plan.suggestions != null)
            {
                foreach (var suggestion in plan.suggestions)
                {
                    if (suggestion == null)
                    {
                        continue;
                    }

                    builder.AppendLine("修改建议：" + suggestion.title + "；" + suggestion.guidance + "；预期收益：" + suggestion.expectedBenefit);
                }
            }

            builder.AppendLine("画面要求：清晰、完整、可落地，材质和色彩统一，中心视觉重点明确，边缘层次丰富但不要抢中心；输出为单张横版场景概念参考图。");
            return builder.ToString();
        }

        private string BuildRequestJson(ChatContent[] content, float temperature)
        {
            var request = new ChatCompletionRequest
            {
                model = "gpt-5.5",
                temperature = temperature,
                messages = new[]
                {
                    new ChatMessage
                    {
                        role = "user",
                        content = content
                    }
                }
            };

            return JsonUtility.ToJson(request);
        }

        private static string BuildImageGenerationRequestJson(string prompt)
        {
            var request = new ImageGenerationRequest
            {
                model = "gpt-image-1",
                prompt = prompt,
                size = "1536x1024"
            };

            return JsonUtility.ToJson(request);
        }

        private static string FormatPurposeForPrompt(ScenePurposeInput purpose)
        {
            var builder = new StringBuilder();
            builder.AppendLine("场景用途/玩法类型：" + purpose.sceneUsage);
            builder.AppendLine("玩家动线：" + purpose.playerRoute);
            builder.AppendLine("镜头关注点：" + purpose.cameraFocus);
            builder.AppendLine("目标氛围：" + purpose.targetAtmosphere);
            builder.AppendLine("必须保留内容：" + purpose.mustKeep);
            builder.AppendLine("可调整范围：" + purpose.adjustableScope);
            builder.AppendLine("补充说明：" + purpose.extraNotes);
            return builder.ToString();
        }

        private static void ValidateReferenceImages(List<Texture2D> referenceImages)
        {
            if (referenceImages == null || referenceImages.Count == 0)
            {
                throw new InvalidOperationException("请先添加参考图。");
            }

            if (referenceImages.Count > MaxReferenceImages)
            {
                throw new InvalidOperationException("参考图最多支持 " + MaxReferenceImages + " 张，请先精简参考图。");
            }

            for (var i = 0; i < referenceImages.Count; i++)
            {
                if (referenceImages[i] == null)
                {
                    throw new InvalidOperationException("参考图列表中第 " + (i + 1) + " 张为空，请删除或重新选择。");
                }
            }
        }

        private void ValidateApiKey()
        {
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new InvalidOperationException("请先填写 API 密钥。");
            }
        }

        private static string LoadTextureAsDataUrl(Texture2D texture)
        {
            var assetPath = AssetDatabase.GetAssetPath(texture);
            if (string.IsNullOrEmpty(assetPath))
            {
                throw new InvalidOperationException("图片必须是项目 Assets 内的贴图资产。");
            }

            var fullPath = Path.GetFullPath(assetPath);
            var bytes = File.ReadAllBytes(fullPath);
            var extension = Path.GetExtension(fullPath).ToLowerInvariant();
            var mime = extension == ".jpg" || extension == ".jpeg" ? "image/jpeg" : "image/png";
            return "data:" + mime + ";base64," + Convert.ToBase64String(bytes);
        }

        private string PostJson(string url, string json)
        {
            using (var request = new UnityWebRequest(url, "POST"))
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader("Authorization", "Bearer " + apiKey);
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
                    throw new InvalidOperationException("API 请求失败：" + request.responseCode + " " + request.error + "\n" + request.downloadHandler.text);
                }

                return request.downloadHandler.text;
            }
        }

        private static string ExtractMessageContent(string responseJson)
        {
            var response = JsonUtility.FromJson<ChatCompletionResponse>(responseJson);
            if (response == null || response.choices == null || response.choices.Length == 0 || response.choices[0].message == null)
            {
                throw new InvalidOperationException("API 响应里没有参考图驱动设计内容。");
            }

            return response.choices[0].message.content;
        }

        private static string ExtractJsonObject(string content)
        {
            var start = content.IndexOf('{');
            var end = content.LastIndexOf('}');
            if (start < 0 || end <= start)
            {
                throw new ReferenceDrivenDesignParseException("AI 返回内容不是 JSON。", content);
            }

            return content.Substring(start, end - start + 1);
        }

        private static byte[] ExtractGeneratedImageBytes(string responseJson)
        {
            var response = JsonUtility.FromJson<ImageGenerationResponse>(responseJson);
            if (response == null || response.data == null || response.data.Length == 0)
            {
                throw new InvalidOperationException("图像生成接口没有返回 b64_json 图片数据。\n" + responseJson);
            }

            if (!string.IsNullOrWhiteSpace(response.data[0].b64_json))
            {
                return Convert.FromBase64String(response.data[0].b64_json);
            }

            if (!string.IsNullOrWhiteSpace(response.data[0].url))
            {
                return DownloadImageBytes(response.data[0].url);
            }

            throw new InvalidOperationException("图像生成接口没有返回 b64_json 或 url 图片数据。\n" + responseJson);
        }

        private static byte[] DownloadImageBytes(string imageUrl)
        {
            using (var request = UnityWebRequest.Get(imageUrl))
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
                    throw new InvalidOperationException("下载 AI 生成参考图失败：" + request.responseCode + " " + request.error + "\n" + request.downloadHandler.text);
                }

                return request.downloadHandler.data;
            }
        }

        private static string NormalizeBaseUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return "https://api.vibefree.top/v1";
            }

            url = url.Trim().TrimEnd('/');
            return url.EndsWith("/v1", StringComparison.OrdinalIgnoreCase) ? url : url + "/v1";
        }

        [Serializable]
        private sealed class ChatCompletionRequest
        {
            public string model;
            public ChatMessage[] messages;
            public float temperature;
        }

        [Serializable]
        private sealed class ImageGenerationRequest
        {
            public string model;
            public string prompt;
            public string size;
        }

        [Serializable]
        private sealed class ChatMessage
        {
            public string role;
            public ChatContent[] content;
        }

        [Serializable]
        private sealed class ChatContent
        {
            public string type;
            public string text;
            public ImageUrl image_url;

            public static ChatContent Text(string value)
            {
                return new ChatContent { type = "text", text = value };
            }

            public static ChatContent Image(string url)
            {
                return new ChatContent { type = "image_url", image_url = new ImageUrl { url = url } };
            }
        }

        [Serializable]
        private sealed class ImageUrl
        {
            public string url;
        }

        [Serializable]
        private sealed class ChatCompletionResponse
        {
            public Choice[] choices;
        }

        [Serializable]
        private sealed class Choice
        {
            public AssistantMessage message;
        }

        [Serializable]
        private sealed class AssistantMessage
        {
            public string content;
        }

        [Serializable]
        private sealed class ImageGenerationResponse
        {
            public GeneratedImageData[] data;
        }

        [Serializable]
        private sealed class GeneratedImageData
        {
            public string b64_json;
            public string url;
        }
    }

    public sealed class ReferenceDrivenDesignParseException : Exception
    {
        public readonly string RawContent;

        public ReferenceDrivenDesignParseException(string message, string rawContent) : base(message)
        {
            RawContent = rawContent;
        }
    }

    [Serializable]
    public sealed class ScenePurposeInput
    {
        public string sceneUsage;
        public string playerRoute;
        public string cameraFocus;
        public string targetAtmosphere;
        public string mustKeep;
        public string adjustableScope;
        public string extraNotes;
    }

    [Serializable]
    public sealed class ReferenceDesignBrief
    {
        public string summary;
        public string sharedDesignLanguage;
        public string compositionRules;
        public string colorAndLightingRules;
        public string propAndDensityRules;
        public ReferenceImageInsight[] imageInsights;
    }

    [Serializable]
    public sealed class ReferenceImageInsight
    {
        public int index;
        public string title;
        public string usefulIdeas;
        public string compositionTakeaways;
        public string atmosphereTakeaways;
        public string applicableSceneParts;
    }

    [Serializable]
    public sealed class ReferenceDrivenDesignPlan
    {
        public string summary;
        public string targetDirection;
        public ReferenceApplication[] referenceApplications;
        public string[] currentSceneProblems;
        public ReferenceDrivenSuggestion[] suggestions;
        public string productionNotes;
    }

    [Serializable]
    public sealed class ReferenceApplication
    {
        public int referenceIndex;
        public string borrowedIdea;
        public string howToApply;
    }

    [Serializable]
    public sealed class ReferenceDrivenSuggestion
    {
        public string title;
        public string problem;
        public string guidance;
        public string expectedBenefit;
        public NormalizedDesignRect rect;
        public int priority;
    }
}
