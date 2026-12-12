using System;
using System.IO;
using NUnit.Framework;
using Shards.Game.Settings;
using UnityEngine;

/// <summary>
/// 整个 PlayMode 测试程序集的一次性准备(不在任何命名空间里,所以对程序集里的全部测试生效):
/// 把用户数据目录指到一个临时目录。测试因此既读不到、也改不了开发机上真正的设置文件,
/// 每次测试运行都从默认设置开始。
/// </summary>
[SetUpFixture]
public sealed class TestUserDataFixture
{
    private string _previous;
    private string _directory;

    [OneTimeSetUp]
    public void RedirectUserData()
    {
        _previous = Environment.GetEnvironmentVariable(SettingsService.UserDataDirectoryVariable);
        _directory = Path.Combine(Application.temporaryCachePath, "shards-test-user-data-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        Environment.SetEnvironmentVariable(SettingsService.UserDataDirectoryVariable, _directory);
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
