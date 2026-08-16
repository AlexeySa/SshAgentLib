//
// UnixAgentTest.cs
//
// Author(s): David Lechner <david@lechnology.com>
//
// Copyright (c) 2012-2013 David Lechner
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in
// all copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
// THE SOFTWARE.

using System;
using System.IO;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using dlech.SshAgentLib;
using Mono.Unix;
using NUnit.Framework;

namespace dlech.SshAgentLibTests
{
    [TestFixture]
    [Platform(Exclude = "Win")]
    public class UnixAgentTest
    {
        /// <summary>
        /// Tests that the socket file is deleted on Dispose.
        /// </summary>
        [Test]
        public void TestUnixAgentDispose()
        {
            const string socketFileName = "test1.socket";

            if (File.Exists(socketFileName))
            {
                File.Delete(socketFileName);
            }

            using (var agent = new UnixAgent())
            {
                agent.StartUnixSocket(socketFileName);
                Assert.That(File.Exists(socketFileName), Is.True, "Failed to create socket file");
            }
            // check that temporary directory was cleaned up after dispose
            Assert.That(File.Exists(socketFileName), Is.False, "Socket file was not deleted");
        }

        [Test]
        public void TestUnixAgentBadMessage()
        {
            const string socketFileName = "test2.socket";

            if (File.Exists(socketFileName))
            {
                File.Delete(socketFileName);
            }

            using (var agent = new UnixAgent())
            {
                agent.StartUnixSocket(socketFileName);
                using (var client = new Mono.Unix.UnixClient(socketFileName))
                using (var stream = client.GetStream())
                {
                    var message = new byte[] { 0, 0, 0, 0 };
                    stream.Write(message, 0, message.Length); // send garbage
                    stream.Flush();
                    var reply = new byte[5];
                    stream.Read(reply, 0, reply.Length);
                    var expected = new byte[]
                    {
                        0,
                        0,
                        0,
                        1,
                        (byte)Agent.Message.SSH_AGENT_FAILURE,
                    };
                    Assert.That(reply, Is.EqualTo(expected));
                }
            }
        }

        [Test]
        public void TestUnixAgentGoodMessage()
        {
            const string socketFileName = "test3.socket";

            if (File.Exists(socketFileName))
            {
                File.Delete(socketFileName);
            }

            using (var agent = new UnixAgent())
            {
                agent.StartUnixSocket(socketFileName);
                using (var client = new Mono.Unix.UnixClient(socketFileName))
                using (var stream = client.GetStream())
                {
                    var message = new byte[]
                    {
                        0,
                        0,
                        0,
                        1,
                        (byte)Agent.Message.SSH2_AGENTC_REQUEST_IDENTITIES,
                    };
                    stream.Write(message, 0, message.Length); // send message
                    stream.Flush();
                    var reply = new byte[9];
                    stream.Read(reply, 0, reply.Length);
                    var expected = new byte[]
                    {
                        0,
                        0,
                        0,
                        5,
                        (byte)Agent.Message.SSH2_AGENT_IDENTITIES_ANSWER,
                        0,
                        0,
                        0,
                        0,
                    };
                    Assert.That(reply, Is.EqualTo(expected));
                }
            }
        }

        [Test]
        public void TestUnixSocketPermissions()
        {
            var ownerOnlyPath = Path.GetTempFileName();
            File.Delete(ownerOnlyPath);
            var additionalUsersPath = Path.GetTempFileName();
            File.Delete(additionalUsersPath);

            try
            {
                using (var ownerOnlyAgent = new UnixAgent())
                {
                    ownerOnlyAgent.StartUnixSocket(ownerOnlyPath);
                    Assert.That(
                        GetAccessPermissions(ownerOnlyPath),
                        Is.EqualTo(
                            FileAccessPermissions.UserRead
                            | FileAccessPermissions.UserWrite
                        )
                    );
                }

                using (var additionalUsersAgent = new UnixAgent())
                {
                    additionalUsersAgent.StartUnixSocket(
                        additionalUsersPath,
                        peer => peer.UserId == UnixAgent.GetCurrentUserId()
                    );
                    Assert.That(
                        GetAccessPermissions(additionalUsersPath),
                        Is.EqualTo(
                            FileAccessPermissions.UserRead
                            | FileAccessPermissions.UserWrite
                            | FileAccessPermissions.GroupRead
                            | FileAccessPermissions.GroupWrite
                            | FileAccessPermissions.OtherRead
                            | FileAccessPermissions.OtherWrite
                        )
                    );
                }
            }
            finally
            {
                File.Delete(ownerOnlyPath);
                File.Delete(additionalUsersPath);
            }
        }

        [Test]
        public void TestUnixSocketAuthorizesPeerBeforeServingRequest()
        {
            var socketPath = Path.GetTempFileName();
            File.Delete(socketPath);
            UnixPeerCredentials acceptedPeer = null;

            try
            {
                using (var agent = new UnixAgent())
                {
                    agent.StartUnixSocket(socketPath, peer =>
                    {
                        acceptedPeer = peer;
                        return peer.UserId == UnixAgent.GetCurrentUserId();
                    });

                    using (var client = new Mono.Unix.UnixClient(socketPath))
                    using (var stream = client.GetStream())
                    {
                        var message = new byte[]
                        {
                            0, 0, 0, 1,
                            (byte)Agent.Message.SSH2_AGENTC_REQUEST_IDENTITIES,
                        };
                        stream.Write(message, 0, message.Length);
                        stream.Flush();
                        var reply = new byte[9];
                        Assert.That(stream.Read(reply, 0, reply.Length), Is.GreaterThan(0));
                    }

                    Assert.That(acceptedPeer, Is.Not.Null);
                    Assert.That(acceptedPeer.UserId, Is.EqualTo(UnixAgent.GetCurrentUserId()));
                }
            }
            finally
            {
                File.Delete(socketPath);
            }
        }

        [Test]
        public void TestUnixSocketRejectsUnauthorizedPeer()
        {
            var socketPath = Path.GetTempFileName();
            File.Delete(socketPath);
            using (var authorizationChecked = new ManualResetEvent(false))
            {
                try
                {
                    using (var agent = new UnixAgent())
                    {
                        agent.StartUnixSocket(socketPath, peer =>
                        {
                            authorizationChecked.Set();
                            return false;
                        });

                        using (var client = new Mono.Unix.UnixClient(socketPath))
                        using (var stream = client.GetStream())
                        {
                            stream.ReadTimeout = 2000;
                            Assert.That(authorizationChecked.WaitOne(2000), Is.True);
                            Assert.That(stream.ReadByte(), Is.EqualTo(-1));
                        }
                    }
                }
                finally
                {
                    File.Delete(socketPath);
                }
            }
        }

        [Test]
        public void TestRestrictedUnixSocketsAreIndependentAndCleanedUp()
        {
            var mainPath = Path.GetTempFileName();
            File.Delete(mainPath);
            var restrictedPath = Path.GetTempFileName();
            File.Delete(restrictedPath);

            using (var agent = new UnixAgent())
            {
                agent.StartUnixSocket(mainPath);
                agent.StartRestrictedUnixSocket(restrictedPath, key => true, null);
                Assert.That(File.Exists(mainPath), Is.True);
                Assert.That(File.Exists(restrictedPath), Is.True);

                agent.StopRestrictedUnixSocket(restrictedPath);
                Assert.That(File.Exists(mainPath), Is.True);
                Assert.That(File.Exists(restrictedPath), Is.False);
            }

            Assert.That(File.Exists(mainPath), Is.False);
        }

        private static FileAccessPermissions GetAccessPermissions(string path)
        {
            const FileAccessPermissions accessMask =
                FileAccessPermissions.UserReadWriteExecute
                | FileAccessPermissions.GroupReadWriteExecute
                | FileAccessPermissions.OtherReadWriteExecute;
            return UnixFileSystemInfo.GetFileSystemEntry(path).FileAccessPermissions
                & accessMask;
        }
    }
}
