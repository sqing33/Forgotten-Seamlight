using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using Shards.Game.Boot;
using Shards.Game.Flow;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Shards.Tests
{
    public sealed class JourneyPilotTests
    {
        [Test]
        public void WithoutPilotEvenGodAndSeedDoNothing()
        {
            Assert.That(JourneyPilotOptions.Parse(Array.Empty<string>()), Is.Null);
            Assert.That(JourneyPilotOptions.Parse(new[] { "-shardsGod", "-shardsSeed", "17" }), Is.Null);
        }

        [Test]
        public void ClockOverrideNeedsAnExplicitPilotAndFlag()
        {
            Assert.That(JourneyPilotOptions.Parse(new[] { "-shardsFixedStep" }), Is.Null);
            const string args = "-shardsPilot defend -shardsSeed 3 -shardsPilotDir evidence";
            Assert.That(JourneyPilotOptions.Parse(args.Split(' ')).FixedStep, Is.False);
            Assert.That(JourneyPilotOptions.Parse((args + " -shardsFixedStep").Split(' ')).FixedStep, Is.True);
        }

        [TestCase("defend", false)]
        [TestCase("full", false)]
        [TestCase("high", true)]
        [TestCase("low", true)]
        [TestCase("two", false)]
        [TestCase("death", false)]
        [TestCase("abandon", false)]
        [TestCase("again", false)]
        [TestCase("crossing", true)]
        [TestCase("crossing-stop", true)]
        [TestCase("resume", true)]
        [TestCase("crossing-death", true)]
        [TestCase("first-reenter", false)]
        public void OnlyExplicitGodFlagEnablesProtection(string mode, bool god)
        {
            var options = JourneyPilotOptions.Parse(new[] { "-shardsPilot", mode, "-shardsSeed", "17",
                "-shardsPilotDir", "pilot-output", "-shardsTimeout", "123", "-shardsDoors", "1,0,2", god ? "-shardsGod" : "-windowed" });
            Assert.That(options.Mode, Is.EqualTo(mode));
            Assert.That(options.God, Is.EqualTo(god));
            Assert.That(options.Timeout, Is.EqualTo(123));
            Assert.That(options.Directory, Is.EqualTo(Path.GetFullPath("pilot-output")));
        }

        [Test]
        public void FullModeDefaultsToNoRerouteControlArm_AndRerouteIsOptIn()
        {
            var plain = JourneyPilotOptions.Parse(new[] { "-shardsPilot", "full", "-shardsSeed", "3", "-shardsPilotDir", "evidence" });
            Assert.That(plain.Reroute, Is.False, "full 默认应保留不绕行的原版对照臂。");
            var opted = JourneyPilotOptions.Parse(new[] { "-shardsPilot", "full", "-shardsSeed", "3", "-shardsPilotDir", "evidence", "-shardsReroute" });
            Assert.That(opted.Reroute, Is.True, "-shardsReroute 应显式开启绕行。");
            var defend = JourneyPilotOptions.Parse(new[] { "-shardsPilot", "defend", "-shardsSeed", "3", "-shardsPilotDir", "evidence" });
            Assert.That(defend.Reroute, Is.False);
        }

        [Test]
        public void FocusProbeOptionParsesSecondsAndRejectsInvalidValues()
        {
            var options = JourneyPilotOptions.Parse(new[] { "-shardsPilot", "resume", "-shardsSeed", "3", "-shardsPilotDir", "evidence", "-shardsPilotFocusProbe", "12.5" });
            Assert.That(options.FocusProbeAt, Is.EqualTo(12.5f));
            Assert.Throws<ArgumentException>(() => JourneyPilotOptions.Parse(new[] { "-shardsPilot", "resume", "-shardsSeed", "3", "-shardsPilotDir", "evidence", "-shardsPilotFocusProbe", "0" }));
            Assert.Throws<ArgumentException>(() => JourneyPilotOptions.Parse(new[] { "-shardsPilot", "resume", "-shardsSeed", "3", "-shardsPilotDir", "evidence", "-shardsPilotFocusProbe" }));
        }

        [Test]
        public void BareFlagUsesFullRouteAndExistingScreenshotDirectoryArgument()
        {
            var options = JourneyPilotOptions.Parse(new[] { "-shardsPilot", "-shardsSeed", "-9", "-shardsScreenshotDir", "pilot" });
            Assert.That(options.Mode, Is.EqualTo("full"));
            Assert.That(options.God, Is.False);
            Assert.That(options.Directory, Is.EqualTo(Path.GetFullPath("pilot")));
        }

        [TestCase("-shardsPilot -shardsSeed 42")]
        [TestCase("-shardsPilot -shardsPilotDir evidence")]
        [TestCase("-shardsPilot two -shardsSeed 42 -shardsPilotDir evidence -shardsGod")]
        [TestCase("-shardsPilot death -shardsSeed 42 -shardsPilotDir evidence -shardsGod")]
        [TestCase("-shardsPilot defend -shardsSeed 3 -shardsPilotDir evidence -shardsGod")]
        [TestCase("-shardsPilot again -shardsSeed 3 -shardsPilotDir evidence -shardsGod")]
        [TestCase("-shardsPilot first-reenter -shardsSeed 3 -shardsPilotDir evidence -shardsGod")]
        [TestCase("-shardsPilot unknown -shardsSeed 42 -shardsPilotDir evidence")]
        [TestCase("-shardsPilot -shardsSeed 42 -shardsPilotDir evidence -shardsTimeout 0")]
        [TestCase("-shardsPilot -shardsSeed 42 -shardsPilotDir evidence -shardsDoors 3")]
        public void InvalidInvocationIsRejectedBeforeAddingDevices(string command)
        {
            Assert.Throws<ArgumentException>(() => JourneyPilotOptions.Parse(command.Split(' ')));
        }
    }

    public sealed class JourneyPilotDisabledTests : SimulatedInputTestBase
    {
        [UnityTest]
        public IEnumerator NormalMainMenuDoesNotInstallDevicesOrStartAutomatically()
        {
            yield return null;
            Assert.That(Bootstrap.GetComponent<JourneyPilot>(), Is.Null);
            Assert.That(InputSystem.devices.Count, Is.EqualTo(2));
            Assert.That(Bootstrap.Flow.Current, Is.EqualTo(FlowStateId.MainMenu));
            Assert.That(Bootstrap.Journey.Run, Is.Null);
        }
    }
}
