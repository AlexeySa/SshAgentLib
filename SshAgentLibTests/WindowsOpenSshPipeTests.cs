// SPDX-License-Identifier: MIT
// Copyright (c) 2022 David Lechner <david@lechnology.com>

using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using dlech.SshAgentLib;
using NUnit.Framework;

namespace dlech.SshAgentLibTests
{
    [TestFixture, NonParallelizable, Platform("Win")]
    public sealed class WindowsOpenSshPipeTests
    {
        private const string pipeName = "openssh-ssh-agent";
        private const string pipePath = "//./pipe/openssh-ssh-agent";

        [Test]
        public void TestPipeSecurityIncludesCurrentAndAdditionalIdentities()
        {
            var currentUserSid = WindowsIdentity.GetCurrent().User;
            var additionalSid = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
            var allowedSids = WindowsOpenSshPipe.GetAllowedIdentitySids(
                new[] { additionalSid, additionalSid, currentUserSid }
            );

            Assert.That(allowedSids, Has.Length.EqualTo(2));
            CollectionAssert.Contains(allowedSids, currentUserSid);
            CollectionAssert.Contains(allowedSids, additionalSid);

            var security = WindowsOpenSshPipe.CreatePipeSecurity(allowedSids);
            var rules = security.GetAccessRules(
                true,
                false,
                typeof(SecurityIdentifier)
            );

            Assert.That(rules, Has.Count.EqualTo(2));
            foreach (PipeAccessRule rule in rules)
            {
                Assert.That(rule.AccessControlType, Is.EqualTo(AccessControlType.Allow));
                Assert.That(
                    rule.PipeAccessRights,
                    Is.EqualTo(
                        PipeAccessRights.ReadWrite | PipeAccessRights.CreateNewInstance
                    )
                );
            }
        }

        [Test]
        public void TestPipeSecurityDefaultsToCurrentUserOnly()
        {
            var allowedSids = WindowsOpenSshPipe.GetAllowedIdentitySids(null);

            Assert.That(allowedSids, Has.Length.EqualTo(1));
            Assert.That(allowedSids[0], Is.EqualTo(WindowsIdentity.GetCurrent().User));
        }

        [Test, NonParallelizable]
        public void TestMultipleInstancesThrowsException()
        {
            using (new WindowsOpenSshPipe((s, p) => { }))
            {
                Assert.That(
                    () => new WindowsOpenSshPipe((s2, p2) => { }),
                    Throws.TypeOf<PageantRunningException>()
                );
            }
        }

        [Test, NonParallelizable]
        public void TestDifferentPipeNamesCanRunTogether()
        {
            const string customPipeName = "keeagent-test-pipe";
            using (new WindowsOpenSshPipe((s, p) => { }))
            using (new WindowsOpenSshPipe(customPipeName, (s, p) => { }))
            using (var client = new NamedPipeClientStream(customPipeName))
            {
                client.Connect(1000);
                Assert.That(client.IsConnected, Is.True);
            }
        }

        [Test]
        public void TestCustomPipeNameRejectsPaths()
        {
            Assert.That(
                () => new WindowsOpenSshPipe(@"folder\pipe", (s, p) => { }),
                Throws.TypeOf<System.ArgumentException>()
            );
        }

        [Test, NonParallelizable]
        public void TestThatServerStopsListeningWhenDisposed()
        {
            using (new WindowsOpenSshPipe((s, p) => { }))
            {
                Assert.That(File.Exists(pipePath), "Creating pipe should create socket file");
            }
            Assert.That(!File.Exists(pipePath), "Disposing pipe should remove file.");
        }

        [Test, NonParallelizable]
        public void TestThatSequentialConnectionsWork()
        {
            using (new WindowsOpenSshPipe((s, p) => { }))
            {
                using (var client = new NamedPipeClientStream(pipeName))
                {
                    client.Connect(1000);
                }
                using (var client = new NamedPipeClientStream(pipeName))
                {
                    client.Connect(1000);
                }
            }
        }

        [Test, NonParallelizable]
        public void TestThatDisposingWhileClientIsConnectedWorks()
        {
            var callbackEvent = new AutoResetEvent(false);

            using (
                var pipe = new WindowsOpenSshPipe(
                    (s, p) =>
                    {
                        s.ReadByte();
                        callbackEvent.Set();
                        s.ReadByte();
                        callbackEvent.Set();
                    }
                )
            )
            {
                using (var client = new NamedPipeClientStream(pipeName))
                {
                    client.Connect(1000);
                    client.WriteByte(0);
                    // have to wait for callback, otherwise we might dispose server
                    // before client connection is finished
                    callbackEvent.WaitOne(1000);
                    pipe.Dispose();
                    Assert.That(() => client.WriteByte(0), Throws.TypeOf<IOException>());
                }
            }
        }
    }
}
