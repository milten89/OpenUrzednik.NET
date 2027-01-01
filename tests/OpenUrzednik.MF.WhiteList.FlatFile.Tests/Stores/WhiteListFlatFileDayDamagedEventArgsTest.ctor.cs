using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed class WhiteListFlatFileDayDamagedEventArgsTest
{
    [Fact]
    public void Ctor_DayWithATime_KeepsTheDateOnly()
    {
        // Arrange
        var error = new TestError("damaged");

        // Act
        var args = new WhiteListFlatFileDayDamagedEventArgs(new DateTime(2019, 11, 21, 23, 30, 0, DateTimeKind.Utc), error);

        // Assert
        args.Day.ShouldBe(new DateTime(2019, 11, 21));
        args.Day.Kind.ShouldBe(DateTimeKind.Unspecified);
        args.Error.ShouldBeSameAs(error);
    }

    [Fact]
    public void Ctor_NullError_Throws()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => new WhiteListFlatFileDayDamagedEventArgs(new DateTime(2019, 11, 21), null!)).ParamName.ShouldBe("error");
    }
}
