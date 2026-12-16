using System;
using AdoNet.Specification.Tests;
using Xunit;

namespace OpenGaussConnector.Specification.Tests
{
    public sealed class OpenGaussDataReaderTests : DataReaderTestBase<OpenGaussSelectValueFixture>
    {
        public OpenGaussDataReaderTests(OpenGaussSelectValueFixture fixture)
            : base(fixture) {}

        // Npgsql/openGauss semantics: GetTextReader on a NULL string column throws InvalidCastException.
        public override void GetTextReader_returns_empty_for_null_String()
            => Assert.Throws<InvalidCastException>(() => base.GetTextReader_returns_empty_for_null_String());
    }
}
