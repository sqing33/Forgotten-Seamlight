using System;
using System.IO;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Shards.Game.Settings;
using UnityEngine;

namespace Shards.Tests
{
    public sealed class ReadingPreferencesTests
    {
        private string _directory;
        private ReadingPreferences _reading;
        private string ReadingFile => Path.Combine(_directory, "reading.json");
        private string SettingsFile => SettingsStore.PathIn(_directory);

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Application.temporaryCachePath, "shards-reading-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            _reading = new ReadingPreferences(_directory);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        [Test]
        public void Changes_NotifyOncePerEffectiveChange_AndResetTogether()
        {
            var changes = 0;
            _reading.Changed += () => changes++;
            _reading.TextScale = float.NaN;
            _reading.TextScale = 1.2f;
            _reading.TextScale = float.PositiveInfinity;
            Assert.That(changes, Is.Zero);
            _reading.TextScale = 1.15f;
            _reading.TextScale = 1.15f;
            _reading.HighContrast = true;
            Assert.That(changes, Is.EqualTo(2));
            _reading.ResetToDefaults();
            _reading.ResetToDefaults();
            Assert.That(changes, Is.EqualTo(3));
            Assert.That(_reading.TextScale, Is.EqualTo(1f));
            Assert.That(_reading.HighContrast, Is.False);
        }

        [Test]
        public void ExplicitLoad_RestoresBothOptions_AndLeavesLegacySettingsUntouched()
        {
            const string legacy = @"{""masterVolume"":0.25,""invertY"":true}";
            File.WriteAllText(SettingsFile, legacy);
            File.WriteAllText(ReadingFile + ".tmp", "{");
            Assert.That(_reading.Load(), Is.EqualTo(SettingsLoadStatus.Missing));
            Assert.That(File.Exists(ReadingFile), Is.False);
            _reading.TextScale = 1.15f;
            Assert.That(_reading.Save(), Is.True);
            Assert.That((float)JObject.Parse(File.ReadAllText(ReadingFile))["textScale"], Is.EqualTo(1.15f));
            _reading.TextScale = 1.3f;
            _reading.HighContrast = true;
            Assert.That(_reading.Save(), Is.True);
            Assert.That(File.Exists(ReadingFile + ".tmp"), Is.False);

            var next = new ReadingPreferences(_directory);
            Assert.That(next.TextScale, Is.EqualTo(1f));
            var changes = 0;
            next.Changed += () => changes++;
            Assert.That(next.Load(), Is.EqualTo(SettingsLoadStatus.Loaded));
            Assert.That(next.TextScale, Is.EqualTo(1.3f));
            Assert.That(next.HighContrast, Is.True);
            Assert.That(changes, Is.EqualTo(1));
            Assert.That(File.ReadAllText(SettingsFile), Is.EqualTo(legacy));
        }

        [TestCase("{")]
        [TestCase("[]")]
        public void CorruptReadingFile_RecoversOnlyReadingDefaults(string content)
        {
            File.WriteAllText(ReadingFile, content);
            _reading.HighContrast = true;
            Assert.That(_reading.Load(), Is.EqualTo(SettingsLoadStatus.Corrupt));
            Assert.That(_reading.HighContrast, Is.False);
            Assert.That(_reading.Load(), Is.EqualTo(SettingsLoadStatus.Loaded));
            Assert.That(File.Exists(SettingsFile), Is.False);
        }

        [Test]
        public void HugeInteger_DoesNotLoseOtherFields_InEitherFile()
        {
            File.WriteAllText(ReadingFile, @"{""textScale"":999999999999999999999999,""highContrast"":true}");
            Assert.That(_reading.Load(), Is.EqualTo(SettingsLoadStatus.Loaded));
            Assert.That(_reading.TextScale, Is.EqualTo(1f));
            Assert.That(_reading.HighContrast, Is.True);

            File.WriteAllText(SettingsFile, @"{""sfxVolume"":999999999999999999999999,""invertY"":true}");
            var settings = new GameSettings(new SettingsConfig());
            Assert.That(new SettingsStore(SettingsFile).Load(settings), Is.EqualTo(SettingsLoadStatus.Loaded));
            Assert.That(settings.SfxVolume, Is.EqualTo(1f));
            Assert.That(settings.InvertY, Is.True);
        }

        [TestCase("3")]
        [TestCase("\"3\"")]
        [TestCase("null")]
        [TestCase("999999999999999999999999")]
        public void FutureVersion_PreservesOriginals_EvenAfterChangesAndReset(string version)
        {
            var future = @"{""version"":" + version + @",""unknown"":true}";
            File.WriteAllText(ReadingFile, future);
            File.WriteAllText(SettingsFile, future);
            Assert.That(_reading.Load(), Is.EqualTo(SettingsLoadStatus.UnsupportedVersion));
            Assert.That(_reading.IsReadOnly, Is.True);
            _reading.HighContrast = true;
            _reading.ResetToDefaults();
            Assert.That(_reading.Save(), Is.False);
            Assert.That(new ReadingPreferences(_directory).Save(), Is.False);
            Assert.That(File.ReadAllText(ReadingFile), Is.EqualTo(future));

            var store = new SettingsStore(SettingsFile);
            var settings = new GameSettings(new SettingsConfig());
            Assert.That(store.Load(settings), Is.EqualTo(SettingsLoadStatus.UnsupportedVersion));
            settings.MasterVolume = 0.25f;
            Assert.That(store.Save(settings), Is.False);
            Assert.That(File.ReadAllText(SettingsFile), Is.EqualTo(future));
        }

        [Test]
        public void BlockedTempPath_FailsSaveAndKeepsLastCompleteFile()
        {
            Assert.That(_reading.Save(), Is.True);
            var before = File.ReadAllText(ReadingFile);
            Directory.CreateDirectory(ReadingFile + ".tmp");
            _reading.HighContrast = true;
            Assert.That(_reading.Save(), Is.False);
            Assert.That(File.ReadAllText(ReadingFile), Is.EqualTo(before));
        }
    }
}
