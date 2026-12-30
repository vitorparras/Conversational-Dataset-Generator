using Core.Persistence.Content.Writing;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>The refusals the writing of a group ties to the item it was at, and the ones that are of no item.</summary>
public sealed class WriteRefusalsTests
{
    [Theory]
    [InlineData("P0001")]
    [InlineData("23505")]
    [InlineData("22001")]
    [InlineData("42501")]
    [InlineData("55P03")]
    [InlineData("CE004")]
    [InlineData("CE005")]
    public void RefusalOfWhatTheItemHasIsOfItsStatement(string code) => Assert.True(WriteRefusals.IsOfTheStatement(Refused(code)));

    [Theory]
    [InlineData("40001")]
    [InlineData("40P01")]
    [InlineData("CE002")]
    [InlineData("CE006")]
    [InlineData("53100")]
    [InlineData("57014")]
    [InlineData("58030")]
    public void RefusalOfAConflictTheChainTheBatchOrTheServerIsOfNoStatement(string code) => Assert.False(WriteRefusals.IsOfTheStatement(Refused(code)));

    [Fact]
    public void ErrorThatEndsTheSessionIsOfNoStatement() => Assert.False(WriteRefusals.IsOfTheStatement(new PostgresException("zqx", "FATAL", "FATAL", "P0001")));

    private static PostgresException Refused(string code) => new("zqx", "ERROR", "ERROR", code);
}
