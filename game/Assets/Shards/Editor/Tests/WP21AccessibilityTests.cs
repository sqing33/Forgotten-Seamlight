using System;
using NUnit.Framework;
using Shards.Game.Rendering.Readability;
using Shards.Game.Settings;
using UnityEngine;

namespace Shards.Editor.Tests
{
    /// <summary>
    /// WP-21 无障碍:色觉替代三套方案覆盖敌方预警、己方轨迹、精英、首领、掉落与出口六个语义类别,
    /// 每套都保持主色/描边对比与高亮芯亮度,并且两两可分。
    /// </summary>
    public sealed class WP21AccessibilityTests
    {
        private static readonly ReadabilityRole[] SixCategories =
        {
            ReadabilityRole.HostileDanger,
            ReadabilityRole.FriendlyAttack,
            ReadabilityRole.EliteMarker,
            ReadabilityRole.BossMarker,
            ReadabilityRole.Pickup,
            ReadabilityRole.ExitMarker,
        };

        private static readonly ColorVisionMode[] Schemes =
        {
            ColorVisionMode.Protanopia,
            ColorVisionMode.Deuteranopia,
            ColorVisionMode.Tritanopia,
        };

        [TearDown]
        public void RestoreDefaultPalette() => ReadabilityPalette.SetColorVision(ColorVisionMode.Off);

        [Test]
        public void ThreeAlternativeColorVisionSchemesExist_BesidesOff()
        {
            Assert.That(Schemes.Length, Is.EqualTo(3), "WP-21:色觉替代 3 套。");
            Assert.That(Enum.GetValues(typeof(ColorVisionMode)).Length, Is.EqualTo(4), "默认关闭加三套替代色觉。");
            Assert.That(ColorVisionMode.Off, Is.EqualTo((ColorVisionMode)0));
        }

        [Test]
        public void Palette_CoversTheSixColorVisionCategories_WithinTheShaderCapacity()
        {
            Assert.That(ReadabilityPalette.Capacity, Is.GreaterThanOrEqualTo(Enum.GetValues(typeof(ReadabilityRole)).Length));
            foreach (var role in SixCategories)
            {
                Assert.DoesNotThrow(() => ReadabilityPalette.Get(role));
            }

            Assert.That((int)ReadabilityRole.EliteMarker, Is.GreaterThan((int)ReadabilityRole.Pickup), "新增角色不能改变已有角色的下标。");
            Assert.That((int)ReadabilityRole.BossMarker, Is.GreaterThan((int)ReadabilityRole.EliteMarker));
            Assert.That((int)ReadabilityRole.ExitMarker, Is.GreaterThan((int)ReadabilityRole.BossMarker));
        }

        [TestCase(ColorVisionMode.Protanopia)]
        [TestCase(ColorVisionMode.Deuteranopia)]
        [TestCase(ColorVisionMode.Tritanopia)]
        public void ColorVisionScheme_CoversSixCategories_WithContrastAndDistinctFills(ColorVisionMode mode)
        {
            foreach (var role in SixCategories)
            {
                var colors = ReadabilityPalette.Get(role, mode);
                Assert.That(ReadabilityPalette.ContrastRatio(colors.Fill, colors.Edge), Is.GreaterThanOrEqualTo(3f),
                    $"{mode}/{role}:主色与描边对比度不足。");
                Assert.That(ReadabilityPalette.RelativeLuminance(colors.Core), Is.GreaterThan(ReadabilityPalette.RelativeLuminance(colors.Fill)),
                    $"{mode}/{role}:高亮芯应比主色亮。");
            }

            for (var i = 0; i < SixCategories.Length; i++)
            for (var j = i + 1; j < SixCategories.Length; j++)
            {
                var a = ReadabilityPalette.Get(SixCategories[i], mode).Fill;
                var b = ReadabilityPalette.Get(SixCategories[j], mode).Fill;
                Assert.That(Distance(a, b), Is.GreaterThan(0.05f),
                    $"{mode}:{SixCategories[i]} 与 {SixCategories[j]} 的主色太接近。");
            }
        }

        [Test]
        public void SetColorVision_SwitchesTheActivePalette_AndRestoresAreRecorded()
        {
            Assert.That(ReadabilityPalette.ActiveMode, Is.EqualTo(ColorVisionMode.Off));
            foreach (var mode in Schemes)
            {
                ReadabilityPalette.SetColorVision(mode);
                Assert.That(ReadabilityPalette.ActiveMode, Is.EqualTo(mode));
                Assert.That(ReadabilityPalette.GetActive(ReadabilityRole.HostileDanger).Fill, Is.EqualTo(ReadabilityPalette.Get(ReadabilityRole.HostileDanger, mode).Fill));
            }
            ReadabilityPalette.SetColorVision((ColorVisionMode)99);
            Assert.That(ReadabilityPalette.ActiveMode, Is.EqualTo(ColorVisionMode.Off), "认不出的方案回退默认配色。");
        }

        [Test]
        public void ColorVisionSettings_RoundTripThroughGameSettings_AndClamp()
        {
            var config = new SettingsConfig();
            var settings = new GameSettings(config);
            Assert.That(settings.ColorVision, Is.EqualTo(ColorVisionMode.Off));
            Assert.That(settings.FlashStrength, Is.EqualTo(1f));
            Assert.That(settings.PostProcessStrength, Is.EqualTo(1f));
            Assert.That(settings.HoldToToggle, Is.False);

            var changed = 0;
            settings.Changed += () => changed++;
            settings.ColorVision = ColorVisionMode.Tritanopia;
            settings.FlashStrength = 0.4f;
            settings.PostProcessStrength = 0.25f;
            settings.HoldToToggle = true;
            Assert.That(changed, Is.EqualTo(4));
            Assert.That(settings.Snapshot().ColorVision, Is.EqualTo(ColorVisionMode.Tritanopia));

            settings.FlashStrength = 5f;
            Assert.That(settings.FlashStrength, Is.EqualTo(1f), "闪烁强度被收进 0 到 1。");
            settings.PostProcessStrength = -1f;
            Assert.That(settings.PostProcessStrength, Is.Zero);
            settings.ColorVision = (ColorVisionMode)42;
            Assert.That(settings.ColorVision, Is.EqualTo(ColorVisionMode.Off), "认不出的色觉方案用默认值。");
        }

        [Test]
        public void ColorVisionStrings_MapToStableSettingsFileNames()
        {
            foreach (var mode in Schemes)
            {
                var name = SettingsStore.ColorVisionName(mode);
                Assert.That(SettingsStore.TryParseColorVision(name, out var parsed), Is.True);
                Assert.That(parsed, Is.EqualTo(mode));
            }
            Assert.That(SettingsStore.ColorVisionName(ColorVisionMode.Off), Is.EqualTo("off"));
            Assert.That(SettingsStore.TryParseColorVision("nonsense", out _), Is.False);
        }

        private static float Distance(Color a, Color b)
        {
            var dr = a.r - b.r;
            var dg = a.g - b.g;
            var db = a.b - b.b;
            return Mathf.Sqrt(dr * dr + dg * dg + db * db);
        }
    }
}
