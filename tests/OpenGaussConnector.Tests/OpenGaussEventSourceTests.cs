using System.Threading.Tasks;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics.Tracing;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{

    public class OpenGaussEventSourceTests : TestBase
    , IAsyncLifetime
    {
        [Fact]
        public void Command_start_stop()
        {
            using (var conn = OpenConnection())
            {
                // There is a new pool created, which sends a few queries to load pg types
                ClearEvents();
                conn.ExecuteScalar("SELECT 1");
            }

            var commandStart = _events.Single(e => e.EventId == OpenGaussEventSource.CommandStartId);
            Assert.Equal("CommandStart", commandStart.EventName);

            var commandStop = _events.Single(e => e.EventId == OpenGaussEventSource.CommandStopId);
            Assert.Equal("CommandStop", commandStop.EventName);
        }

        public void EnableEventSource()
        {
            _listener = new TestEventListener(_events);
            _listener.EnableEvents(OpenGaussSqlEventSource.Log, EventLevel.Informational);
        }

        public void DisableEventSource()
        {
            _listener.DisableEvents(OpenGaussSqlEventSource.Log);
            _listener.Dispose();
        }

        public void ClearEvents() => _events.Clear();

        TestEventListener _listener = null!;

        readonly List<EventWrittenEventArgs> _events = new();

        class TestEventListener : EventListener
        {
            readonly List<EventWrittenEventArgs> _events;
            public TestEventListener(List<EventWrittenEventArgs> events) => _events = events;
            protected override void OnEventWritten(EventWrittenEventArgs eventData) => _events.Add(eventData);
        }

        public ValueTask InitializeAsync()
        {
            EnableEventSource();
            ClearEvents();
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            DisableEventSource();
            return ValueTask.CompletedTask;
        }
    }
}
