using System.Data;
using OpenGaussConnector.Types;
using Xunit;

namespace OpenGaussConnector.Tests
{
    public class ParameterTypeMappingTests
    {
        [Fact]
        public void Time_type_has_canonical_data_type_name()
        {
            var parameter = new OpenGaussParameter("p", OpenGaussDbType.Time);
            Assert.Equal("time without time zone", parameter.DataTypeName);
            Assert.Equal(OpenGaussDbType.Time, parameter.OpenGaussDbType);
            Assert.Equal(DbType.Time, parameter.DbType);
        }

#if NET6_0_OR_GREATER
        [Fact]
        public void TimeOnly_parameter_has_canonical_data_type_name()
        {
            var parameter = new OpenGaussParameter("p", new System.TimeOnly(12, 34, 56));
            Assert.Equal("time without time zone", parameter.DataTypeName);
            Assert.Equal(OpenGaussDbType.Time, parameter.OpenGaussDbType);
            Assert.Equal(DbType.Time, parameter.DbType);
        }
#endif
    }
}
