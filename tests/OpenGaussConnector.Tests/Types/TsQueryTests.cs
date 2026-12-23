using System.Threading.Tasks;
using System.Collections.Generic;
using OpenGaussConnector.Types;
using Xunit;

namespace OpenGaussConnector.Tests.Types
{

    public abstract class TsQueryTests : TypeHandlerTestBase<OpenGaussTsQuery>
    {
        public TsQueryTests(MultiplexingMode multiplexingMode, bool useTypeName) : base(
            multiplexingMode,
            useTypeName ? null : OpenGaussDbType.TsQuery,
            useTypeName ? "tsquery" : null)
        { }

        [SkippableTheory]
        [MemberData(nameof(TestCases))]
        public Task Read(string query, OpenGaussTsQuery expected) => ReadCore(query, expected);

        [SkippableTheory]
        [MemberData(nameof(TestCases))]
        public Task Write(string query, OpenGaussTsQuery expected) => WriteCore(query, expected);

        public static IEnumerable<object[]> TestCases() => new[]
        {
            new object[]
            {
                "$$'a'$$::tsquery",
                new OpenGaussTsQueryLexeme("a")
            },
            new object[]
            {
                "$$!'a'$$::tsquery",
                new OpenGaussTsQueryNot(
                    new OpenGaussTsQueryLexeme("a"))
            },
            new object[]
            {
                "$$'a' | 'b'$$::tsquery",
                new OpenGaussTsQueryOr(
                    new OpenGaussTsQueryLexeme("a"),
                    new OpenGaussTsQueryLexeme("b"))
            },
            new object[]
            {
                "$$'a' & 'b'$$::tsquery",
                new OpenGaussTsQueryAnd(
                    new OpenGaussTsQueryLexeme("a"),
                    new OpenGaussTsQueryLexeme("b"))
            },
            //new object[]
            //{
            //    "$$'a' <-> 'b'$$::tsquery",
            //    new OpenGaussTsQueryFollowedBy(
            //        new OpenGaussTsQueryLexeme("a"), 1, new OpenGaussTsQueryLexeme("b"))
            //},
            //new object[]
            //{
            //    "$$('a' & !('c' | 'd')) & (!!'a' & 'b') | 'ä' | 'x' <-> 'y' | 'x' <10> 'y' | 'd' <0> 'e' | 'f'$$::tsquery",
            //    new OpenGaussTsQueryOr(
            //        new OpenGaussTsQueryOr(
            //            new OpenGaussTsQueryOr(
            //                new OpenGaussTsQueryOr(
            //                    new OpenGaussTsQueryOr(
            //                        new OpenGaussTsQueryAnd(
            //                            new OpenGaussTsQueryAnd(
            //                                new OpenGaussTsQueryLexeme("a"),
            //                                new OpenGaussTsQueryNot(
            //                                    new OpenGaussTsQueryOr(
            //                                        new OpenGaussTsQueryLexeme("c"),
            //                                        new OpenGaussTsQueryLexeme("d")))),
            //                            new OpenGaussTsQueryAnd(
            //                                new OpenGaussTsQueryNot(
            //                                    new OpenGaussTsQueryNot(
            //                                        new OpenGaussTsQueryLexeme("a"))),
            //                                new OpenGaussTsQueryLexeme("b"))),
            //                        new OpenGaussTsQueryLexeme("ä")),
            //                    new OpenGaussTsQueryFollowedBy(
            //                        new OpenGaussTsQueryLexeme("x"), 1, new OpenGaussTsQueryLexeme("y"))),
            //                new OpenGaussTsQueryFollowedBy(
            //                    new OpenGaussTsQueryLexeme("x"), 10, new OpenGaussTsQueryLexeme("y"))),
            //            new OpenGaussTsQueryFollowedBy(
            //                new OpenGaussTsQueryLexeme("d"), 0, new OpenGaussTsQueryLexeme("e"))),
            //        new OpenGaussTsQueryLexeme("f"))
            //}
        };
    }
    public class TsQueryTests_Case0 : TsQueryTests
    {
        public TsQueryTests_Case0() : base(MultiplexingMode.NonMultiplexing, false) { }
    }

    public class TsQueryTests_Case1 : TsQueryTests
    {
        public TsQueryTests_Case1() : base(MultiplexingMode.NonMultiplexing, true) { }
    }

    public class TsQueryTests_Case2 : TsQueryTests
    {
        public TsQueryTests_Case2() : base(MultiplexingMode.Multiplexing, false) { }
    }

    public class TsQueryTests_Case3 : TsQueryTests
    {
        public TsQueryTests_Case3() : base(MultiplexingMode.Multiplexing, true) { }
    }

}
