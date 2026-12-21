using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace OpenGaussConnector.Tests
{
    [NonParallelizable]
    public class NotificationTests : TestBase
    {
        static string NewChannel() => "notify_" + Guid.NewGuid().ToString("N");

        static async Task RequireListenSupportAsync(OpenGaussConnection conn)
        {
            var threadPool = await conn.ExecuteScalarAsync("SHOW enable_thread_pool");
            if (string.Equals(threadPool?.ToString(), "on", StringComparison.OrdinalIgnoreCase))
                Assert.Ignore("LISTEN/NOTIFY is not supported in thread pool mode on openGauss; run with enable_thread_pool=off.");
        }

        [Test]
        public async Task Wait_receives_listen_notify()
        {
            var channel = NewChannel();
            await using var conn = await OpenConnectionAsync();
            await RequireListenSupportAsync(conn);
            await using var notifier = await OpenConnectionAsync();

            OpenGaussNotificationEventArgs? received = null;
            conn.Notification += (_, e) => received = e;

            await conn.ExecuteNonQueryAsync($"LISTEN {channel}");
            await notifier.ExecuteNonQueryAsync($"NOTIFY {channel}, 'payload-1'");

            Assert.That(conn.Wait(5000), Is.True);
            Assert.That(received, Is.Not.Null);
            Assert.That(received!.Channel, Is.EqualTo(channel));
            Assert.That(received.Payload, Is.EqualTo("payload-1"));
            Assert.That(received.PID, Is.Not.Zero);
            Assert.That(await conn.ExecuteScalarAsync("SELECT 1"), Is.EqualTo(1));
        }

        [Test]
        public async Task Wait_with_timeout_returns_false_and_keeps_connection_usable()
        {
            await using var conn = await OpenConnectionAsync();

            Assert.That(conn.Wait(100), Is.False);
            Assert.That(await conn.ExecuteScalarAsync("SELECT 1"), Is.EqualTo(1));
        }

        [Test]
        public async Task WaitAsync_receives_listen_notify()
        {
            var channel = NewChannel();
            await using var conn = await OpenConnectionAsync();
            await RequireListenSupportAsync(conn);
            await using var notifier = await OpenConnectionAsync();

            OpenGaussNotificationEventArgs? received = null;
            conn.Notification += (_, e) => received = e;

            await conn.ExecuteNonQueryAsync($"LISTEN {channel}");
            await notifier.ExecuteNonQueryAsync($"NOTIFY {channel}, 'payload-async'");

            var receivedMessage = await conn.WaitAsync(5000);
            Assert.That(receivedMessage, Is.True);
            Assert.That(received, Is.Not.Null);
            Assert.That(received!.Channel, Is.EqualTo(channel));
            Assert.That(received.Payload, Is.EqualTo("payload-async"));
            Assert.That(await conn.ExecuteScalarAsync("SELECT 1"), Is.EqualTo(1));
        }

        [Test]
        public async Task WaitAsync_with_timeout_returns_false_and_keeps_connection_usable()
        {
            await using var conn = await OpenConnectionAsync();

            Assert.That(await conn.WaitAsync(100), Is.False);
            Assert.That(await conn.ExecuteScalarAsync("SELECT 1"), Is.EqualTo(1));
        }

        [Test]
        public async Task WaitAsync_honours_cancellation_and_keeps_connection_usable()
        {
            await using var conn = await OpenConnectionAsync();

            Assert.That(
                async () => await conn.WaitAsync(5000, new CancellationToken(true)),
                Throws.InstanceOf<OperationCanceledException>());
            Assert.That(await conn.ExecuteScalarAsync("SELECT 1"), Is.EqualTo(1));

            using var cts = new CancellationTokenSource(500);
            Assert.That(
                async () => await conn.WaitAsync(5000, cts.Token),
                Throws.InstanceOf<OperationCanceledException>());
            Assert.That(await conn.ExecuteScalarAsync("SELECT 1"), Is.EqualTo(1));
        }

        [Test]
        public async Task Wait_is_not_supported_in_multiplexing_mode()
        {
            await using var conn = await OpenConnectionAsync(csb => csb.Multiplexing = true);

            Assert.Throws<NotSupportedException>(() => conn.Wait(100));
            Assert.ThrowsAsync<NotSupportedException>(() => conn.WaitAsync(100));
        }
    }
}
