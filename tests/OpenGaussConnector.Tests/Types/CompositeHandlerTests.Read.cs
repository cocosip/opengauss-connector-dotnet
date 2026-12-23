using System;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests.Types
{
    public partial class CompositeHandlerTests
    {
        void Read<T>(Action<Func<T>, T> assert, string? schema = null)
            where T : IComposite, IInitializable, new()
        {
            var composite = new T();
            composite.Initialize();
            Read(composite, assert, schema);
        }

        void Read<T>(T composite, Action<Func<T>, T> assert, string? schema = null)
            where T : IComposite
        {
            using var connection = OpenAndMapComposite(composite, schema, nameof(Read), out var name);
            using var command = new OpenGaussCommand($"SELECT ROW({composite.GetValues()})::{name}", connection);
            using var reader = command.ExecuteReader();

            reader.Read();
            assert(() => reader.GetFieldValue<T>(0), composite);
        }

        [SkippableFact]
        public void Read_class_with_property() =>
    Read<ClassWithProperty>((execute, expected) => OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected.Value, execute().Value));

        [SkippableFact]
        public void Read_class_with_field() =>
    Read<ClassWithField>((execute, expected) => OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected.Value, execute().Value));

        [SkippableFact]
        public void Read_struct_with_property() =>
    Read<StructWithProperty>((execute, expected) => OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected.Value, execute().Value));

        [SkippableFact]
        public void Read_struct_with_field() =>
    Read<StructWithField>((execute, expected) => OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected.Value, execute().Value));

        [SkippableFact]
        public void Read_type_with_two_properties() =>
    Read<TypeWithTwoProperties>((execute, expected) =>
    {
        var actual = execute();
        Assert.Equal(expected.IntValue, actual.IntValue);
        Assert.Equal(expected.StringValue, actual.StringValue);
    });

        [SkippableFact]
        public void Read_type_with_two_properties_inverted() =>
    Read<TypeWithTwoPropertiesReversed>((execute, expected) =>
    {
        var actual = execute();
        Assert.Equal(expected.IntValue, actual.IntValue);
        Assert.Equal(expected.StringValue, actual.StringValue);
    });

        [SkippableFact]
        public void Read_type_with_private_property_throws() =>
    Read(new TypeWithPrivateProperty(), (execute, expected) => Assert.Throws<InvalidOperationException>(() => execute()));

        [SkippableFact]
        public void Read_type_with_private_getter() =>
    Read(new TypeWithPrivateGetter(), (execute, expected) => execute());

        [SkippableFact]
        public void Read_type_with_private_setter_throws() =>
    Read(new TypeWithPrivateSetter(), (execute, expected) => Assert.Throws<InvalidOperationException>(() => execute()));

        [SkippableFact]
        public void Read_type_without_getter() =>
    Read(new TypeWithoutGetter(), (execute, expected) => execute());

        [SkippableFact]
        public void Read_type_without_setter_throws() =>
    Read(new TypeWithoutSetter(), (execute, expected) => Assert.Throws<InvalidOperationException>(() => execute()));

        [SkippableFact]
        public void Read_type_with_explicit_property_name() =>
    Read(new TypeWithExplicitPropertyName { MyValue = HelloSlonik }, (execute, expected) => Assert.Equal(expected.MyValue, execute().MyValue));

        [SkippableFact]
        public void Read_type_with_explicit_parameter_name() =>
    Read(new TypeWithExplicitParameterName(HelloSlonik), (execute, expected) => OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected.Value, execute().Value));

        [SkippableFact]
        public void Read_type_with_more_properties_than_attributes() =>
     Read(new TypeWithMorePropertiesThanAttributes(), (execute, expected) =>
     {
         var actual = execute();
         Assert.Null(actual.StringValue);
     });

        [SkippableFact]
        public void Read_type_with_less_properties_than_attributes_throws() =>
    Read(new TypeWithLessPropertiesThanAttributes(), (execute, expected) => Assert.Throws<InvalidOperationException>(() => execute()));

        [SkippableFact]
        public void Read_type_with_less_parameters_than_attributes_throws() =>
    Read(new TypeWithLessParametersThanAttributes(TheAnswer), (execute, expected) => Assert.Throws<InvalidOperationException>(() => execute()));

        [SkippableFact]
        public void Read_type_with_more_parameters_than_attributes_throws() =>
    Read(new TypeWithMoreParametersThanAttributes(TheAnswer, HelloSlonik), (execute, expected) => Assert.Throws<InvalidOperationException>(() => execute()));

        [SkippableFact]
        public void Read_type_with_one_parameter() =>
    Read(new TypeWithOneParameter(1), (execute, expected) => Assert.Equal(expected.Value1, execute().Value1));

        [SkippableFact]
        public void Read_type_with_two_parameters() =>
    Read(new TypeWithTwoParameters(TheAnswer, HelloSlonik), (execute, expected) =>
    {
        var actual = execute();
        Assert.Equal(expected.IntValue, actual.IntValue);
        Assert.Equal(expected.StringValue, actual.StringValue);
    });

        [SkippableFact]
        public void Read_type_with_two_parameters_reversed() =>
    Read(new TypeWithTwoParametersReversed(HelloSlonik, TheAnswer), (execute, expected) =>
    {
        var actual = execute();
        Assert.Equal(expected.IntValue, actual.IntValue);
        Assert.Equal(expected.StringValue, actual.StringValue);
    });

        [SkippableFact]
        public void Read_type_with_nine_parameters() =>
    Read(new TypeWithNineParameters(1, 2, 3, 4, 5, 6, 7, 8, 9), (execute, expected) =>
    {
        var actual = execute();
        Assert.Equal(expected.Value1, actual.Value1);
        Assert.Equal(expected.Value2, actual.Value2);
        Assert.Equal(expected.Value3, actual.Value3);
        Assert.Equal(expected.Value4, actual.Value4);
        Assert.Equal(expected.Value5, actual.Value5);
        Assert.Equal(expected.Value6, actual.Value6);
        Assert.Equal(expected.Value7, actual.Value7);
        Assert.Equal(expected.Value8, actual.Value8);
        Assert.Equal(expected.Value9, actual.Value9);
    });
    }
}
