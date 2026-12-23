using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace OpenGaussConnector.Tests
{

    public class NotificationTests : TestBase
    {
        static string NewChannel() => "notify_" + Guid.NewGuid().ToString("N");

        static async Task RequireListenSupportAsync(OpenGaussConnection conn)
        {
            var threadPool = await conn.ExecuteScalarAsync("SHOW enable_thread_pool");
            if (string.Equals(threadPool?.ToString(), "on", StringComparison.OrdinalIgnoreCase))
                Skip.If(true, "LISTEN/NOTIFY is not supported in thread pool mode on openGauss; run with enable_thread_pool=off.");
        }

        [SkippableFact]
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

            Assert.True(conn.Wait(5000));
            Assert.NotNull(received);
            Assert.Equal(channel, received!.Channel);
            Assert.Equal("payload-1", received.Payload);
            Assert.NotEqual(0, received.PID);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        public async Task Wait_with_timeout_returns_false_and_keeps_connection_usable()
        {
            await using var conn = await OpenConnectionAsync();

            Assert.False(conn.Wait(100));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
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
            Assert.True(receivedMessage);
            Assert.NotNull(received);
            Assert.Equal(channel, received!.Channel);
            Assert.Equal("payload-async", received.Payload);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        public async Task WaitAsync_with_timeout_returns_false_and_keeps_connection_usable()
        {
            await using var conn = await OpenConnectionAsync();

            Assert.False(await conn.WaitAsync(100));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        public async Task WaitAsync_honours_cancellation_and_keeps_connection_usable()
        {
            await using var conn = await OpenConnectionAsync();

            {
                var __ex = Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await conn.WaitAsync(5000, new CancellationToken(true))).GetAwaiter().GetResult();
            }

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));

            using var cts = new CancellationTokenSource(500);
            {
                var __ex = Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await conn.WaitAsync(5000, cts.Token)).GetAwaiter().GetResult();
            }

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        public async Task Wait_is_not_supported_in_multiplexing_mode()
        {
            await using var conn = await OpenConnectionAsync(csb => csb.Multiplexing = true);

            Assert.Throws<NotSupportedException>(() => conn.Wait(100));
            Assert.ThrowsAsync<NotSupportedException>(() => conn.WaitAsync(100)).GetAwaiter().GetResult();
        }
    }
}
