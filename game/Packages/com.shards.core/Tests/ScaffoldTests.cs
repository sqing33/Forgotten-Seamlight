using NUnit.Framework;

namespace Shards.Core.Tests
{
    /// <summary>脚手架检查:测试工程能引用到规则核心并运行。</summary>
    public class ScaffoldTests
    {
        [Test]
        public void 测试工程能引用规则核心()
        {
            Assert.AreEqual("Shards.Core", CoreInfo.AssemblyName);
            Assert.AreEqual("Shards.Core", typeof(CoreInfo).Assembly.GetName().Name);
        }
    }
}
