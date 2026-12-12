using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace Shards.Core.Data
{
    /// <summary>数据文件统一的 JSON 约定:键名用小驼峰,枚举写成小驼峰字符串,出现未知字段算错误。</summary>
    public static class ContentJson
    {
        public static JsonSerializer CreateSerializer()
        {
            var settings = new JsonSerializerSettings
            {
                MissingMemberHandling = MissingMemberHandling.Error,
                Culture = CultureInfo.InvariantCulture,
                ContractResolver = new DefaultContractResolver
                {
                    NamingStrategy = new CamelCaseNamingStrategy
                    {
                        ProcessDictionaryKeys = false,
                        OverrideSpecifiedNames = false,
                    },
                },
            };
            settings.Converters.Add(new StringEnumConverter(new CamelCaseNamingStrategy(), false));
            return JsonSerializer.Create(settings);
        }

        /// <summary>解析一个数据文件的文本。允许注释;同一对象里键名重复算错误。</summary>
        public static JToken Parse(string text)
        {
            var loadSettings = new JsonLoadSettings
            {
                CommentHandling = CommentHandling.Ignore,
                DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error,
            };
            return JToken.Parse(text, loadSettings);
        }
    }
}
