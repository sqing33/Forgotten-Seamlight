using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Shards.Core.Data
{
    /// <summary>
    /// 数据文件的来源。路径是相对数据根目录的路径,用正斜杠分隔,例如 localization/zh-Hans.json。
    /// </summary>
    public interface IContentSource
    {
        bool Exists(string relativePath);

        string ReadText(string relativePath);

        /// <summary>用于报错信息的完整位置描述。</summary>
        string Describe(string relativePath);
    }

    /// <summary>从磁盘目录读取数据文件(游戏里是 StreamingAssets/Data)。</summary>
    public sealed class DirectoryContentSource : IContentSource
    {
        private readonly string _root;

        public DirectoryContentSource(string rootDirectory)
        {
            if (string.IsNullOrEmpty(rootDirectory))
            {
                throw new ArgumentException("数据根目录不能为空。", nameof(rootDirectory));
            }

            _root = rootDirectory;
        }

        public string RootDirectory
        {
            get { return _root; }
        }

        public bool Exists(string relativePath)
        {
            return File.Exists(Resolve(relativePath));
        }

        public string ReadText(string relativePath)
        {
            return File.ReadAllText(Resolve(relativePath), Encoding.UTF8);
        }

        public string Describe(string relativePath)
        {
            return Resolve(relativePath);
        }

        private string Resolve(string relativePath)
        {
            return Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        }
    }

    /// <summary>内存里的数据文件集合,用于测试和工具。</summary>
    public sealed class InMemoryContentSource : IContentSource
    {
        private readonly Dictionary<string, string> _files = new Dictionary<string, string>(StringComparer.Ordinal);

        public InMemoryContentSource Set(string relativePath, string text)
        {
            _files[relativePath] = text;
            return this;
        }

        public bool Remove(string relativePath)
        {
            return _files.Remove(relativePath);
        }

        public bool Exists(string relativePath)
        {
            return _files.ContainsKey(relativePath);
        }

        public string ReadText(string relativePath)
        {
            string text;
            if (!_files.TryGetValue(relativePath, out text))
            {
                throw new FileNotFoundException("内存数据源里没有这个文件:" + relativePath);
            }

            return text;
        }

        public string Describe(string relativePath)
        {
            return "<内存>/" + relativePath;
        }
    }
}
