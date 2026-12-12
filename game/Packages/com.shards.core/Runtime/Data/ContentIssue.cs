using System;
using System.Collections.Generic;
using System.Text;

namespace Shards.Core.Data
{
    /// <summary>数据校验发现的问题种类。</summary>
    public enum ContentIssueCode
    {
        /// <summary>必需的表文件不存在。</summary>
        MissingFile,

        /// <summary>JSON 语法错误、缺少必填字段、出现未知字段或字段类型不对。</summary>
        ParseError,

        /// <summary>id 重复(全部表共用一个 id 空间)。</summary>
        DuplicateId,

        /// <summary>引用了不存在的定义。</summary>
        DanglingReference,

        /// <summary>本地化键在简体中文文本表里不存在。</summary>
        MissingLocalizationKey,

        /// <summary>behavior 标识没有在规则核心里注册,或注册的种类不对。</summary>
        UnknownBehavior,

        /// <summary>字段取值不合规则。</summary>
        InvalidValue,
    }

    /// <summary>一条数据校验问题。</summary>
    public sealed class ContentIssue
    {
        public ContentIssue(ContentIssueCode code, string table, string id, string field, string message)
        {
            Code = code;
            Table = table;
            Id = id;
            Field = field;
            Message = message;
        }

        public ContentIssueCode Code { get; }

        /// <summary>出问题的表名或文件名。</summary>
        public string Table { get; }

        /// <summary>出问题的定义 id;与具体定义无关时为 null。</summary>
        public string Id { get; }

        /// <summary>出问题的字段;与具体字段无关时为 null。</summary>
        public string Field { get; }

        public string Message { get; }

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append('[').Append(Code).Append("] ").Append(Table);
            if (!string.IsNullOrEmpty(Id))
            {
                sb.Append(" / ").Append(Id);
            }

            if (!string.IsNullOrEmpty(Field))
            {
                sb.Append(" . ").Append(Field);
            }

            sb.Append(":").Append(Message);
            return sb.ToString();
        }
    }

    /// <summary>数据文件格式不对(单个文件层面)。</summary>
    public sealed class ContentFormatException : Exception
    {
        public ContentFormatException(string message) : base(message)
        {
        }

        public ContentFormatException(string message, Exception inner) : base(message, inner)
        {
        }
    }

    /// <summary>启动校验没有通过。消息里列出全部问题。</summary>
    public sealed class ContentValidationException : Exception
    {
        public ContentValidationException(IReadOnlyList<ContentIssue> issues) : base(BuildMessage(issues))
        {
            Issues = issues;
        }

        public IReadOnlyList<ContentIssue> Issues { get; }

        private static string BuildMessage(IReadOnlyList<ContentIssue> issues)
        {
            var sb = new StringBuilder();
            sb.Append("内容数据校验未通过,共 ").Append(issues.Count).Append(" 个问题:");
            for (int i = 0; i < issues.Count; i++)
            {
                sb.Append('\n').Append("  ").Append(issues[i]);
            }

            return sb.ToString();
        }
    }
}
