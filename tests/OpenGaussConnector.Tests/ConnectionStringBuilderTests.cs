using System;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    public class ConnectionStringBuilderTests
    {
        [SkippableFact]
        public void Basic()
        {
            var builder = new OpenGaussConnectionStringBuilder();
            Assert.Empty(builder);
            Assert.True(builder.ContainsKey("server"));
            builder.Host = "myhost";
            Assert.Equal("myhost", builder["host"]);
            Assert.Single(builder);
            Assert.Equal("Host=myhost", builder.ConnectionString);
            builder.Remove("HOST");
            Assert.Equal("", builder["host"]);
            Assert.Empty(builder);
        }

        [SkippableFact]
        public void From_string()
        {
            var builder = new OpenGaussConnectionStringBuilder();
            builder.ConnectionString = "Host=myhost;EF Template Database=foo";
            Assert.Equal("myhost", builder.Host);
            Assert.Equal("foo", builder.EntityTemplateDatabase);
        }

        [SkippableFact]
        public void TryGetValue()
        {
            var builder = new OpenGaussConnectionStringBuilder();
            builder.ConnectionString = "Host=myhost";
            Assert.True(builder.TryGetValue("Host", out var value));
            Assert.Equal("myhost", value);
            Assert.False(builder.TryGetValue("SomethingUnknown", out value));
        }

        [SkippableFact]
        public void Remove()
        {
            var builder = new OpenGaussConnectionStringBuilder();
            builder.SslMode = SslMode.Require;
            Assert.Equal(SslMode.Require, builder["SSL Mode"]);
            builder.Remove("SSL Mode");
            Assert.Equal("", builder.ConnectionString);
            builder.CommandTimeout = 120;
            Assert.Equal(120, builder["Command Timeout"]);
            builder.Remove("Command Timeout");
            Assert.Equal("", builder.ConnectionString);
        }

        [SkippableFact]
        public void Clear()
        {
            var builder = new OpenGaussConnectionStringBuilder { Host = "myhost" };
            builder.Clear();
            Assert.Empty(builder);
            Assert.Equal("", builder["host"]);
            Assert.Null(builder.Host);
        }

        [SkippableFact]
        public void Removing_resets_to_default()
        {
            var builder = new OpenGaussConnectionStringBuilder();
            Assert.Equal(OpenGaussConnection.DefaultPort, builder.Port);
            builder.Port = 8;
            builder.Remove("Port");
            Assert.Equal(OpenGaussConnection.DefaultPort, builder.Port);
        }

        [SkippableFact]
        public void Setting_to_null_resets_to_default()
        {
            var builder = new OpenGaussConnectionStringBuilder();
            Assert.Equal(OpenGaussConnection.DefaultPort, builder.Port);
            builder.Port = 8;
            builder["Port"] = null;
            Assert.Equal(OpenGaussConnection.DefaultPort, builder.Port);
        }

        [SkippableFact]
        public void Enum()
        {
            var builder = new OpenGaussConnectionStringBuilder();
            builder.ConnectionString = "SslMode=Require";
            Assert.Equal(SslMode.Require, builder.SslMode);
            Assert.Single(builder);
        }

        [SkippableFact]
        public void Clone()
        {
            var builder = new OpenGaussConnectionStringBuilder();
            builder.Host = "myhost";
            var builder2 = builder.Clone();
            Assert.Equal("myhost", builder2.Host);
            Assert.Equal("myhost", builder2["Host"]);
            Assert.Equal(OpenGaussConnection.DefaultPort, builder.Port);
        }

        [SkippableFact]
        public void Conversion_error_throws()
        {
            var builder = new OpenGaussConnectionStringBuilder();
            {
                var __ex = Assert.Throws<ArgumentException>(() => builder["Port"] = "hello");
                Assert.Contains("Port", __ex.Message);
            }

        }

        [SkippableFact]
        public void Invalid_connection_string_throws()
        {
            var builder = new OpenGaussConnectionStringBuilder();
            {
                var __ex = Assert.Throws<ArgumentException>(() => builder.ConnectionString = "Server=127.0.0.1;User Id=opengauss_tests;Pooling:false");
            }

        }

        [SkippableFact]
        public void Rewrite_batched_inserts_round_trips()
        {
            var builder = new OpenGaussConnectionStringBuilder();
            Assert.False(builder.ReWriteBatchedInserts);
            builder.ReWriteBatchedInserts = true;
            Assert.True(new OpenGaussConnectionStringBuilder(builder.ConnectionString).ReWriteBatchedInserts);
            Assert.True(new OpenGaussConnectionStringBuilder("ReWriteBatchedInserts=true").ReWriteBatchedInserts);
        }
    }
}
