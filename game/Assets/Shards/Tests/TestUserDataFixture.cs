using System;
using System.IO;
using NUnit.Framework;
using Shards.Game.Input;
using Shards.Game.Save;
using Shards.Game.Settings;
using UnityEngine;

/// <summary>
/// 整个 PlayMode 测试程序集的一次性准备(不在任何命名空间里,所以对程序集里的全部测试生效):
/// 把用户数据目录指到一个临时目录。测试因此既读不到、也改不了开发机上真正的设置文件。
/// 每次装载 <c>Main.unity</c> 之前再把这个目录里的设置文件删掉(见 <see cref="StartFromDefaultSettings"/>):
/// 测试里改了设置是会存盘的,不能留给下一个测试。
/// </summary>
[SetUpFixture]
public sealed class TestUserDataFixture
{
    private static string _directory;
    private string _previous;

    [OneTimeSetUp]
    public void RedirectUserData()
    {
        _previous = Environment.GetEnvironmentVariable(SettingsService.UserDataDirectoryVariable);
        _directory = Path.Combine(Application.temporaryCachePath, "shards-test-user-data-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        Environment.SetEnvironmentVariable(SettingsService.UserDataDirectoryVariable, _directory);
    }

    /// <summary>删掉测试共用的用户数据目录里的设置文件,让接下来启动的游戏从默认设置开始。</summary>
    public static void StartFromDefaultSettings()
    {
        if (_directory == null)
        {
            return;
        }

        foreach (var pattern in new[] { SettingsStore.FileName + "*", CrossingProgress.FileName + "*", KeyBindings.FileName + "*" })
        {
            foreach (var file in Directory.GetFiles(_directory, pattern))
            {
                File.Delete(file);
            }
        }
    }

    [OneTimeTearDown]
    public void RestoreUserData()
    {
        Environment.SetEnvironmentVariable(SettingsService.UserDataDirectoryVariable, _previous);
        if (_directory != null && Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }
}
