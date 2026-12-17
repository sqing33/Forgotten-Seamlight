using System.Collections.Generic;
using NUnit.Framework;
using Shards.Game.Rooms;
using UnityEngine;

namespace Shards.Tests
{
    /// <summary>光路求解的纯数学验收:反射、挡光、擦边、终止与照射查询。</summary>
    public sealed class StainedGlassLightPathTests
    {
        private const float BeamHeight = 1.2f;

        private static List<StainedGlassEmitterDef> Emitters(params Vector2[] directions)
        {
            var list = new List<StainedGlassEmitterDef>();
            foreach (var direction in directions)
            {
                list.Add(new StainedGlassEmitterDef { From = Vector2.zero, Direction = direction, Color = Color.red });
            }

            return list;
        }

        private static StainedGlassObstacle Box(float x, float z, float sizeX, float sizeZ, float top, float yaw = 0f)
            => new StainedGlassObstacle { Center = new Vector2(x, z), Size = new Vector2(sizeX, sizeZ), Yaw = yaw, Base = 0f, Top = top };

        [Test]
        public void ReflectsOffMirrorAtFortyFiveDegrees()
        {
            var mirrors = new List<StainedGlassMirrorDef>
            {
                new StainedGlassMirrorDef { Position = new Vector2(5f, 0f), YawDegrees = 45f },
            };
            var segments = StainedGlassLightPath.Solve(Emitters(Vector2.right), mirrors, null, 20f, 20f, BeamHeight);
            Assert.That(segments, Has.Count.EqualTo(2));
            Assert.That(segments[0].To.x, Is.EqualTo(4.5f).Within(0.01f));
            Assert.That(segments[0].To.y, Is.EqualTo(0f).Within(0.01f));
            Assert.That(segments[1].To.x, Is.EqualTo(4.5f).Within(0.01f));
            Assert.That(segments[1].To.y, Is.EqualTo(20f).Within(0.01f), "45° 镜面把 +X 光折向 +Z。");
        }

        [Test]
        public void BlockedByCoverBox_BehindMirrorIsNotReached()
        {
            var mirrors = new List<StainedGlassMirrorDef>
            {
                new StainedGlassMirrorDef { Position = new Vector2(8f, 0f), YawDegrees = 45f },
            };
            var obstacles = new List<StainedGlassObstacle> { Box(5f, 0f, 2f, 2f, 2.2f) };
            var segments = StainedGlassLightPath.Solve(Emitters(Vector2.right), mirrors, obstacles, 20f, 20f, BeamHeight);
            Assert.That(segments, Has.Count.EqualTo(1), "掩体挡光,棱镜照不到。");
            Assert.That(segments[0].To.x, Is.EqualTo(4f).Within(0.01f));
        }

        [Test]
        public void PlatformLowerThanBeam_DoesNotBlock_HigherOneDoes()
        {
            var low = new List<StainedGlassObstacle> { Box(5f, 0f, 2f, 2f, 0.8f) };
            var over = StainedGlassLightPath.Solve(Emitters(Vector2.right), null, low, 10f, 10f, BeamHeight);
            Assert.That(over, Has.Count.EqualTo(1));
            Assert.That(over[0].To.x, Is.EqualTo(10f).Within(0.01f), "低于光束的平台不挡光。");

            var high = new List<StainedGlassObstacle> { Box(5f, 0f, 2f, 2f, 2f) };
            var under = StainedGlassLightPath.Solve(Emitters(Vector2.right), null, high, 10f, 10f, BeamHeight);
            Assert.That(under[0].To.x, Is.EqualTo(4f).Within(0.01f), "高于光束的平台挡光。");
        }

        [Test]
        public void GrazingIncidence_PassesThroughMirror()
        {
            var mirrors = new List<StainedGlassMirrorDef>
            {
                new StainedGlassMirrorDef { Position = new Vector2(5f, 0f), YawDegrees = 90f },
            };
            var segments = StainedGlassLightPath.Solve(Emitters(Vector2.right), mirrors, null, 10f, 10f, BeamHeight);
            Assert.That(segments, Has.Count.EqualTo(1), "擦边入射不反射。");
            Assert.That(segments[0].To.x, Is.EqualTo(10f).Within(0.01f));
        }

        [Test]
        public void PingPongMirrors_TerminateAtMaxBounces()
        {
            var mirrors = new List<StainedGlassMirrorDef>
            {
                new StainedGlassMirrorDef { Position = new Vector2(2f, 0f), YawDegrees = 180f },
                new StainedGlassMirrorDef { Position = new Vector2(-3f, 0f), YawDegrees = 0f },
            };
            var segments = StainedGlassLightPath.Solve(Emitters(Vector2.right), mirrors, null, 20f, 20f, BeamHeight);
            Assert.That(segments, Has.Count.EqualTo(StainedGlassLightPath.MaxBounces + 2), "来回反射在次数上限处终止。");
        }

        [Test]
        public void IlluminatedQuery_UsesSegmentExtent()
        {
            var segments = new List<StainedGlassBeamSegment>
            {
                new StainedGlassBeamSegment(Vector2.zero, new Vector2(10f, 0f), Color.red, 0),
            };
            Assert.That(StainedGlassLightPath.IsIlluminated(segments, new Vector2(5f, 0.5f), 0.9f), Is.True);
            Assert.That(StainedGlassLightPath.IsIlluminated(segments, new Vector2(5f, 3f), 0.9f), Is.False);
            Assert.That(StainedGlassLightPath.IsIlluminated(segments, new Vector2(12f, 0f), 0.9f), Is.False, "光段终点之外不算照到。");
            Assert.That(StainedGlassLightPath.IsIlluminated(segments, new Vector2(-2f, 0f), 0.9f), Is.False);
        }

        [Test]
        public void MirrorNormal_IsPerpendicularToSurfaceDirection()
        {
            var n0 = StainedGlassLightPath.MirrorNormal(0f);
            Assert.That(n0.x, Is.EqualTo(1f).Within(0.0001f));
            Assert.That(n0.y, Is.EqualTo(0f).Within(0.0001f));
            var n90 = StainedGlassLightPath.MirrorNormal(90f);
            Assert.That(n90.x, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(n90.y, Is.EqualTo(-1f).Within(0.0001f));
            var normal = StainedGlassLightPath.MirrorNormal(30f);
            var surface = new Vector2(Mathf.Sin(30f * Mathf.Deg2Rad), Mathf.Cos(30f * Mathf.Deg2Rad));
            Assert.That(Vector2.Dot(normal, surface), Is.EqualTo(0f).Within(0.0001f));
        }
    }
}
