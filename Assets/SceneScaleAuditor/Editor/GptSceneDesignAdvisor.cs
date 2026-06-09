using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

namespace SceneScaleAuditor.Editor
{
    public sealed class GptSceneDesignAdvisor
    {
        private readonly string baseUrl;
        private readonly string apiKey;

        public GptSceneDesignAdvisor(string baseUrl, string apiKey)
        {
            this.baseUrl = NormalizeBaseUrl(baseUrl);
            this.apiKey = apiKey;
        }

        public SceneDesignAdvice Analyze(Texture2D sceneScreenshot)
        {
            if (sceneScreenshot == null)
            {
                throw new InvalidOperationException("请先获取主相机 Game 视图。");
            }

            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new InvalidOperationException("请先填写 API 密钥。");
            }

            var requestJson = BuildRequestJson(BuildPrompt(), LoadTextureAsDataUrl(sceneScreenshot));
            var responseJson = PostJson(baseUrl + "/chat/completions", requestJson);
            var content = ExtractMessageContent(responseJson);
            return JsonUtility.FromJson<SceneDesignAdvice>(ExtractJsonObject(content));
        }

        private static string BuildPrompt()
        {
            var builder = new StringBuilder();
            builder.AppendLine("你是资深游戏场景二次设计美术指导。请分析这张 Unity 主相机场景图，给出构图、氛围、层次、道具摆放、光影色彩的二次设计建议。");
            builder.AppendLine("只返回 JSON，不要 Markdown，不要解释。坐标为归一化 0-1，基于整张图左上角。");
            builder.AppendLine("格式：{\"summary\":\"一句总体判断\",\"suggestions\":[{\"title\":\"建议标题\",\"problem\":\"当前问题\",\"guidance\":\"具体怎么改\",\"rect\":{\"x\":0.1,\"y\":0.2,\"width\":0.3,\"height\":0.2},\"priority\":1}],\"atmosphere\":\"氛围指导\",\"composition\":\"构图指导\"}");
            builder.AppendLine("请给 4-7 条建议。rect 标出对应建议最相关的画面区域；如果是全局建议，rect 覆盖主要影响区域。priority 1 最高，3 最低。");
            builder.AppendLine("建议要具体，像给场景美术同事改图一样，例如：压暗边缘、强化中心空地引导线、增加前景遮挡、降低某组模型密度、拉开旗帜高度层级、加强暖冷对比。");
            return builder.ToString();
        }

        private string BuildRequestJson(string prompt, string sceneImage)
        {
            var request = new ChatCompletionRequest
            {
                model = "gpt-5.5",
                temperature = 0.2f,
                messages = new[]
                {
                    new ChatMessage
                    {
                        role = "user",
                        content = new[]
                        {
                            ChatContent.Text(prompt),
                            ChatContent.Image(sceneImage)
                        }
                    }
                }
            };

            return JsonUtility.ToJson(request);
        }

        private static string LoadTextureAsDataUrl(Texture2D texture)
        {
            var assetPath = AssetDatabase.GetAssetPath(texture);
            if (string.IsNullOrEmpty(assetPath))
            {
                throw new InvalidOperationException("场景截图必须是项目 Assets 内的贴图资产。");
            }

            var fullPath = Path.GetFullPath(assetPath);
            var bytes = File.ReadAllBytes(fullPath);
            return "data:image/png;base64," + Convert.ToBase64String(bytes);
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
                throw new InvalidOperationException("API 响应里没有二次设计建议。");
            }

            return response.choices[0].message.content;
        }

        private static string ExtractJsonObject(string content)
        {
            var start = content.IndexOf('{');
            var end = content.LastIndexOf('}');
            if (start < 0 || end <= start)
            {
                throw new InvalidOperationException("二次设计建议不是 JSON：" + content);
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
    }

    [Serializable]
    public sealed class SceneDesignAdvice
    {
        public string summary;
        public SceneDesignSuggestion[] suggestions;
        public string atmosphere;
        public string composition;
    }

    [Serializable]
    public sealed class SceneDesignSuggestion
    {
        public string title;
        public string problem;
        public string guidance;
        public NormalizedDesignRect rect;
        public int priority;
    }

    [Serializable]
    public sealed class NormalizedDesignRect
    {
        public float x;
        public float y;
        public float width;
        public float height;
    }
}
