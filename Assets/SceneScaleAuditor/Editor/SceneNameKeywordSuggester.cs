using System;
using System.Collections.Generic;
using System.Linq;

namespace SceneScaleAuditor.Editor
{
    public static class SceneNameKeywordSuggester
    {
        private static readonly Dictionary<string, string[]> Keywords = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            { "门", new[] { "door", "gate", "men", "门" } },
            { "人", new[] { "human", "person", "character", "ren", "juese", "人", "角色" } },
            { "车", new[] { "car", "vehicle", "che", "车辆", "车" } },
            { "树", new[] { "tree", "shu", "树" } },
            { "石", new[] { "stone", "rock", "shi", "shitou", "石", "石头" } },
            { "帐篷", new[] { "tent", "camp", "zhangpeng", "yingdi", "帐篷", "营地" } },
            { "营地", new[] { "camp", "tent", "yingdi", "zhangpeng", "营地", "帐篷" } },
            { "桌", new[] { "table", "desk", "zhuo", "zhuozi", "桌", "桌子" } },
            { "椅", new[] { "chair", "seat", "yi", "yizi", "椅", "椅子" } },
            { "窗", new[] { "window", "chuang", "窗", "窗户" } },
            { "楼梯", new[] { "stair", "stairs", "ladder", "louti", "taijie", "楼梯", "台阶" } },
            { "栏杆", new[] { "rail", "railing", "fence", "langan", "weilan", "栏杆", "围栏" } },
            { "灯", new[] { "lamp", "light", "deng", "灯" } },
            { "桥", new[] { "bridge", "qiao", "桥" } },
            { "屋", new[] { "house", "building", "wu", "fangzi", "建筑", "房子", "屋" } },
            { "建筑", new[] { "building", "house", "jianzhu", "fangzi", "建筑", "房子" } },
            { "箱", new[] { "box", "crate", "xiang", "xiangzi", "箱", "箱子" } },
            { "桶", new[] { "barrel", "bucket", "tong", "mutong", "桶", "木桶" } },
            { "船", new[] { "boat", "ship", "chuan", "船" } },
            { "路", new[] { "road", "path", "lu", "daolu", "道路", "路" } }
        };

        public static string Complete(string label, string existing)
        {
            var values = new List<string>();
            AddTokens(values, existing);
            AddTokens(values, label);

            foreach (var pair in Keywords)
            {
                if (Contains(label, pair.Key) || Contains(existing, pair.Key) || pair.Value.Any(token => Contains(label, token) || Contains(existing, token)))
                {
                    AddTokens(values, string.Join(",", pair.Value));
                }
            }

            return string.Join(",", values.Distinct(StringComparer.OrdinalIgnoreCase));
        }

        private static void AddTokens(List<string> values, string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            var tokens = text.Split(new[] { ',', ';', ' ', '，', '；' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var token in tokens)
            {
                var value = token.Trim();
                if (value.Length > 0)
                {
                    values.Add(value);
                }
            }
        }

        private static bool Contains(string source, string value)
        {
            return !string.IsNullOrWhiteSpace(source) && source.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
