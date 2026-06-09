using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

namespace SceneScaleAuditor.Editor
{
    public sealed class GptCompositionAnalyzer
    {
        private readonly string baseUrl;
        private readonly string apiKey;
        private readonly string model;

        public GptCompositionAnalyzer(string baseUrl, string apiKey, string model)
        {
            this.baseUrl = NormalizeBaseUrl(baseUrl);
            this.apiKey = apiKey;
            this.model = string.IsNullOrWhiteSpace(model) ? "gpt-5.4-mini" : model.Trim();
        }

        public string Analyze(Texture2D referenceArtwork, Texture2D sceneScreenshot)
        {
            if (referenceArtwork == null)
            {
                throw new InvalidOperationException("请先选择原画参考图。");
            }

            if (sceneScreenshot == null)
            {
                throw new InvalidOperationException("请先粘贴或选择场景截图。");
            }

            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new InvalidOperationException("请先填写 API 密钥。");
            }

            var requestJson = BuildRequestJson(
                BuildPrompt(),
                LoadTextureAsDataUrl(referenceArtwork),
                LoadTextureAsDataUrl(sceneScreenshot));
            var responseJson = PostJson(baseUrl + "/chat/completions", requestJson);
            return ExtractMessageContent(responseJson);
        }

        private string BuildRequestJson(string prompt, string referenceImage, string sceneImage)
        {
            var request = new ChatCompletionRequest
            {
                model = model,
                temperature = 0f,
                messages = new[]
                {
                    new ChatMessage
                    {
                        role = "user",
                        content = new[]
                        {
                            ChatContent.Text(prompt),
                            ChatContent.Text("第一张是原画参考图。"),
                            ChatContent.Image(referenceImage),
                            ChatContent.Text("第二张是 Unity 场景截图。"),
                            ChatContent.Image(sceneImage)
                        }
                    }
                }
            };

            return JsonUtility.ToJson(request);
        }

        private static string BuildPrompt()
        {
            var builder = new StringBuilder();
            builder.AppendLine("你是资深游戏场景美术和镜头构图检查员。请对比两张图：第一张是原画参考，第二张是 Unity 场景截图。");
            builder.AppendLine("重点判断：镜头角度、画面裁切、主空间大小、帐篷/栅栏/旗帜/道具等模型相对比例、摆放位置、疏密关系、留白、透视感是否接近。");
            builder.AppendLine("不要按真实世界尺寸硬算，只按画面构图和相对比例判断。");
            builder.AppendLine("请用中文输出，结构固定为：");
            builder.AppendLine("总体判断：一句话。");
            builder.AppendLine("主要问题：列出 3-6 条，每条包含 原画表现 / 当前场景 / 建议调整。");
            builder.AppendLine("优先修改：列出 1-3 条最值得先改的内容。");
            builder.AppendLine("如果差异来自截图 UI、黑边或 Game 视图工具栏，请忽略它们，只比较画面内容。");
            return builder.ToString();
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
                throw new InvalidOperationException("API 响应里没有分析文本。");
            }

            return response.choices[0].message.content;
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
    }
}
