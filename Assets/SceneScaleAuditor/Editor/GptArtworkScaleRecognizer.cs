using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SceneScaleAuditor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

namespace SceneScaleAuditor.Editor
{
    public sealed class GptArtworkScaleRecognizer : IArtworkScaleRecognizer
    {
        private readonly string baseUrl;
        private readonly string apiKey;
        private readonly string model;

        public GptArtworkScaleRecognizer(string baseUrl, string apiKey, string model)
        {
            this.baseUrl = NormalizeBaseUrl(baseUrl);
            this.apiKey = apiKey;
            this.model = string.IsNullOrWhiteSpace(model) ? "gpt-5.4-mini" : model.Trim();
        }

        public IReadOnlyList<ArtworkScaleAnnotation> Recognize(Texture2D artwork, ReferenceScaleDatabase database)
        {
            if (artwork == null)
            {
                throw new InvalidOperationException("请先选择原画贴图。");
            }

            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new InvalidOperationException("请先填写 API 密钥。");
            }

            var imageDataUrl = LoadTextureAsDataUrl(artwork);
            var prompt = BuildPrompt(database);
            var requestJson = BuildRequestJson(prompt, imageDataUrl);
            var responseJson = PostJson(baseUrl + "/chat/completions", requestJson);
            var content = ExtractMessageContent(responseJson);
            var payload = JsonUtility.FromJson<GptRecognitionPayload>(ExtractJsonObject(content));
            return ConvertPayload(payload);
        }

        public string TestConnection()
        {
            var responseJson = GetJson(baseUrl + "/models");
            return responseJson.Contains("\"" + model + "\"") ? "连接成功，找到模型：" + model : "连接成功，但模型列表里未直接找到：" + model;
        }

        private string BuildRequestJson(string prompt, string imageDataUrl)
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
                            ChatContent.Image(imageDataUrl)
                        }
                    }
                }
            };

            return JsonUtility.ToJson(request);
        }

        private static string BuildPrompt(ReferenceScaleDatabase database)
        {
            var builder = new StringBuilder();
            builder.AppendLine("你是游戏美术场景比例检查助手。识别原画里的主要可建模物件，并估算真实世界尺寸。");
            builder.AppendLine("只返回 JSON，不要 Markdown，不要解释。坐标使用图片归一化坐标 0-1。尺寸单位是米。");
            builder.AppendLine("格式：{\"objects\":[{\"label\":\"门\",\"rect\":{\"x\":0.1,\"y\":0.1,\"width\":0.2,\"height\":0.4},\"estimatedSizeMeters\":{\"x\":0.9,\"y\":2.1,\"z\":0.05},\"sceneNameContains\":\"door,gate,men,门\",\"confidence\":0.8}]}");
            builder.AppendLine("sceneNameContains 必须包含英文关键词、中文名、中文拼音全拼，多个词用英文逗号分隔。例如帐篷输出 tent,camp,zhangpeng,yingdi,帐篷,营地。");
            builder.AppendLine("如果无法判断绝对尺寸，请根据常见真实物体给保守估计。优先选择门、人、车、桌椅、窗、楼梯、栏杆、灯、树等有比例参考价值的物体。");

            if (database != null && database.ObjectSizes.Count > 0)
            {
                builder.AppendLine("项目参考尺寸：");
                foreach (var item in database.ObjectSizes)
                {
                    builder.AppendLine(string.Format(
                        CultureInfo.InvariantCulture,
                        "- {0}: {1:0.###},{2:0.###},{3:0.###} 米; aliases={4}",
                        item.objectName,
                        item.realWorldSizeMeters.x,
                        item.realWorldSizeMeters.y,
                        item.realWorldSizeMeters.z,
                        item.aliases));
                }
            }

            return builder.ToString();
        }

        private static IReadOnlyList<ArtworkScaleAnnotation> ConvertPayload(GptRecognitionPayload payload)
        {
            var annotations = new List<ArtworkScaleAnnotation>();
            if (payload == null || payload.objects == null)
            {
                return annotations;
            }

            foreach (var obj in payload.objects)
            {
                if (obj == null || string.IsNullOrWhiteSpace(obj.label))
                {
                    continue;
                }

                var rect = obj.rect ?? new NormalizedRect { x = 0.1f, y = 0.1f, width = 0.2f, height = 0.2f };
                var size = obj.estimatedSizeMeters ?? new EstimatedSize { x = 1f, y = 1f, z = 1f };

                annotations.Add(new ArtworkScaleAnnotation
                {
                    label = obj.label,
                    normalizedRect = new Rect(
                        Mathf.Clamp01(rect.x),
                        Mathf.Clamp01(rect.y),
                        Mathf.Clamp01(rect.width),
                        Mathf.Clamp01(rect.height)),
                    expectedSizeMeters = new Vector3(
                        Mathf.Max(0.0001f, size.x),
                        Mathf.Max(0.0001f, size.y),
                        Mathf.Max(0.0001f, size.z)),
                    sceneNameContains = string.IsNullOrWhiteSpace(obj.sceneNameContains) ? obj.label : obj.sceneNameContains
                });
            }

            return annotations;
        }

        private static string LoadTextureAsDataUrl(Texture2D artwork)
        {
            var assetPath = AssetDatabase.GetAssetPath(artwork);
            if (string.IsNullOrEmpty(assetPath))
            {
                throw new InvalidOperationException("原画必须是项目 Assets 内的贴图资产。");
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
                var bodyRaw = Encoding.UTF8.GetBytes(json);
                request.uploadHandler = new UploadHandlerRaw(bodyRaw);
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader("Authorization", "Bearer " + apiKey);
                return SendBlocking(request);
            }
        }

        private string GetJson(string url)
        {
            using (var request = UnityWebRequest.Get(url))
            {
                request.SetRequestHeader("Authorization", "Bearer " + apiKey);
                return SendBlocking(request);
            }
        }

        private static string SendBlocking(UnityWebRequest request)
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
                throw new InvalidOperationException("API 请求失败：" + request.responseCode + " " + request.error + "\n" + request.downloadHandler.text);
            }

            return request.downloadHandler.text;
        }

        private static string ExtractMessageContent(string responseJson)
        {
            var response = JsonUtility.FromJson<ChatCompletionResponse>(responseJson);
            if (response == null || response.choices == null || response.choices.Length == 0 || response.choices[0].message == null)
            {
                throw new InvalidOperationException("API 响应里没有 message.content。");
            }

            return response.choices[0].message.content;
        }

        private static string ExtractJsonObject(string content)
        {
            var start = content.IndexOf('{');
            var end = content.LastIndexOf('}');
            if (start < 0 || end <= start)
            {
                throw new InvalidOperationException("识别结果不是 JSON：" + content);
            }

            return content.Substring(start, end - start + 1);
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

        [Serializable]
        private sealed class GptRecognitionPayload
        {
            public GptRecognizedObject[] objects;
        }

        [Serializable]
        private sealed class GptRecognizedObject
        {
            public string label;
            public NormalizedRect rect;
            public EstimatedSize estimatedSizeMeters;
            public string sceneNameContains;
            public float confidence;
        }

        [Serializable]
        private sealed class NormalizedRect
        {
            public float x;
            public float y;
            public float width;
            public float height;
        }

        [Serializable]
        private sealed class EstimatedSize
        {
            public float x;
            public float y;
            public float z;
        }
    }
}
