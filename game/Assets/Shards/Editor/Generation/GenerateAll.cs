namespace Shards.Editor.Generation
{
    /// <summary>
    /// 资产生成的总入口:<c>tools/unity.ps1 generate</c> 通过 <c>-executeMethod</c> 调用。
    /// 之后新增的生成脚本(材质、风格档案等)都挂到这里,保证一条命令能重建 <c>Assets/Generated/</c>。
    /// </summary>
    public static class GenerateAll
    {
        public static void Run()
        {
            MainSceneGenerator.Generate();
            UiAssetsGenerator.Generate();
            ProjectSetup.Apply();
            Characters.CharacterRigGenerator.Generate();
            RenderingProjectSetup.Apply();
        }
    }
}
