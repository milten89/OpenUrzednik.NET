using Bogus;

using OpenUrzednik.Nbp.UrlBuilder;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.Nbp.Tests.UrlBuilder;

public class NbpUrlBuilderFactoryTest
{
    [Theory]
    [InlineData((int)NbpTable.A, "a")]
    [InlineData((int)NbpTable.B, "b")]
    [InlineData((int)NbpTable.C, "c")]
    public void GetTableBuilder_ValidTable_ReturnsBuilderForExpectedPath(int tableValue, string expectedSegment)
    {
        // Arrange
        var table = (NbpTable)tableValue;
        var sut = new NbpUrlBuilderFactory();

        // Act
        var builder = sut.GetTableBuilder(table);

        // Assert
        builder.Latest().ShouldBe($"exchangerates/tables/{expectedSegment}");
    }

    [Theory]
    [InlineData(99)]
    [InlineData(-1)]
    public void GetTableBuilder_InvalidTable_ThrowsArgumentException(int tableValue)
    {
        // Arrange
        var table = (NbpTable)tableValue;
        var sut = new NbpUrlBuilderFactory();

        // Act && Assert
        Should.Throw<ArgumentException>(() => sut.GetTableBuilder(table))
            .ParamName.ShouldBe("table");
    }

    [Fact]
    public void GetTableBuilder_CalledTwiceWithSameTable_ReturnsSameCachedInstance()
    {
        // Arrange
        var sut = new NbpUrlBuilderFactory();

        // Act
        var first = sut.GetTableBuilder(NbpTable.A);
        var second = sut.GetTableBuilder(NbpTable.A);

        // Assert
        second.ShouldBeSameAs(first);
    }

    [Fact]
    public void GetTableBuilder_SameTableOnDifferentFactoryInstances_ReturnsSeparateInstancesWithSamePaths()
    {
        // Arrange
        var first = new NbpUrlBuilderFactory();
        var second = new NbpUrlBuilderFactory();

        // Act
        var firstBuilder = first.GetTableBuilder(NbpTable.B);
        var secondBuilder = second.GetTableBuilder(NbpTable.B);

        // Assert
        secondBuilder.ShouldNotBeSameAs(firstBuilder);
        secondBuilder.Latest().ShouldBe(firstBuilder.Latest());
    }

    [Theory]
    [InlineData((int)NbpTable.A, "a")]
    [InlineData((int)NbpTable.B, "b")]
    [InlineData((int)NbpTable.C, "c")]
    public void GetCurrencyBuilder_ValidTableAndCurrency_ReturnsBuilderForExpectedPath(int tableValue, string expectedSegment)
    {
        // Arrange
        var table = (NbpTable)tableValue;
        var faker = new Faker().WithConstantSeed();
        var currency = faker.Random.String2(3, "ABCDEFGHIJKLMNOPQRSTUVWXYZ");
        var sut = new NbpUrlBuilderFactory();

        // Act
        var builder = sut.GetCurrencyBuilder(table, currency);

        // Assert
        builder.Latest().ShouldBe($"exchangerates/rates/{expectedSegment}/{currency}");
    }

    [Fact]
    public void GetCurrencyBuilder_CurrencyRequiringEscaping_ReturnsBuilderWithEscapedSegment()
    {
        // Arrange
        var sut = new NbpUrlBuilderFactory();

        // Act
        var builder = sut.GetCurrencyBuilder(NbpTable.A, "EU R/X");

        // Assert
        builder.Latest().ShouldBe("exchangerates/rates/a/EU%20R%2FX");
    }

    [Theory]
    [InlineData(99)]
    [InlineData(-1)]
    public void GetCurrencyBuilder_InvalidTable_ThrowsArgumentException(int tableValue)
    {
        // Arrange
        var table = (NbpTable)tableValue;
        var sut = new NbpUrlBuilderFactory();

        // Act && Assert
        Should.Throw<ArgumentException>(() => sut.GetCurrencyBuilder(table, "EUR"))
            .ParamName.ShouldBe("table");
    }

    [Fact]
    public void GetCurrencyBuilder_CalledTwiceWithSameTableAndCurrency_ReturnsSameCachedInstance()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var currency = faker.Random.String2(3, "ABCDEFGHIJKLMNOPQRSTUVWXYZ");
        var sut = new NbpUrlBuilderFactory();

        // Act
        var first = sut.GetCurrencyBuilder(NbpTable.A, currency);
        var second = sut.GetCurrencyBuilder(NbpTable.A, currency);

        // Assert
        second.ShouldBeSameAs(first);
    }

    [Fact]
    public void GetCurrencyBuilder_DifferentCurrenciesForSameTable_ReturnsDifferentInstances()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var currencyA = faker.Random.String2(3, "ABCDEFGHIJKLMNOPQRSTUVWXYZ");
        var currencyB = faker.Random.String2(3, "ABCDEFGHIJKLMNOPQRSTUVWXYZ") + "X";
        var sut = new NbpUrlBuilderFactory();

        // Act
        var first = sut.GetCurrencyBuilder(NbpTable.A, currencyA);
        var second = sut.GetCurrencyBuilder(NbpTable.A, currencyB);

        // Assert
        second.ShouldNotBeSameAs(first);
    }

    [Fact]
    public void GetGoldBuilder_Always_ReturnsBuilderForExpectedPath()
    {
        // Arrange
        var sut = new NbpUrlBuilderFactory();

        // Act
        var builder = sut.GetGoldBuilder();

        // Assert
        builder.Latest().ShouldBe("cenyzlota");
    }

    [Fact]
    public void GetGoldBuilder_CalledTwice_ReturnsSameCachedInstance()
    {
        // Arrange
        var sut = new NbpUrlBuilderFactory();

        // Act
        var first = sut.GetGoldBuilder();
        var second = sut.GetGoldBuilder();

        // Assert
        second.ShouldBeSameAs(first);
    }
}
