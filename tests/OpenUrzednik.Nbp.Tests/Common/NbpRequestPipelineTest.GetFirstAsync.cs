using System.Net;

using NSubstitute;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Nbp.Dto;
using OpenUrzednik.TestCommon;
using OpenUrzednik.Transport.Http;

using Shouldly;

namespace OpenUrzednik.Nbp.Tests.Common;

public sealed partial class NbpRequestPipelineTest
{
    [Fact]
    public async Task GetFirstAsync_ValidationFails_DoesNotBuildPathOrSend()
    {
        // Arrange
        var sut = CreateSut(Json("[]"), out var handler);
        var error = new ValidationError("Invalid.", "rule", "name", null);
        var pathBuilt = false;
        using var span = CreateRecordingSpan();

        // Act
        var result = await sut.GetFirstAsync<GoldPriceDto, decimal>(span, "Operation", OpenUrzednikResult.Failure(error), () =>
        {
            pathBuilt = true;
            return "cenyzlota";
        }, JsonContext.GoldPriceDtoArray, dto => dto.Price, TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeSameAs(error);
        pathBuilt.ShouldBeFalse();
        handler.Request.ShouldBeNull();
    }

    [Fact]
    public async Task GetFirstAsync_SeveralItems_MapsFirstItem()
    {
        // Arrange
        var sut = CreateSut(Json("""[{"data":"2026-08-20","cena":522.32},{"data":"2026-08-21","cena":530.10}]"""), out _);

        // Act
        var result = await sut.GetFirstAsync<GoldPriceDto, decimal>(Substitute.For<IOpenUrzednikSpan>(), "Operation", OpenUrzednikResult.Success(),
            () => "cenyzlota", JsonContext.GoldPriceDtoArray, dto => dto.Price, TestContext.Current.CancellationToken);

        // Assert
        result.Value.ShouldBe(522.32m);
    }

    [Fact]
    public async Task GetFirstAsync_EmptyArray_ReturnsNotFoundErrorWithoutStatusCode()
    {
        // Arrange
        var sut = CreateSut(Json("[]"), out _);
        using var span = CreateRecordingSpan();

        // Act
        var result = await sut.GetFirstAsync<GoldPriceDto, decimal>(span, "Operation", OpenUrzednikResult.Success(),
            () => "cenyzlota", JsonContext.GoldPriceDtoArray, dto => dto.Price, TestContext.Current.CancellationToken);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<NotFoundError>();
        error.Metadata.ContainsKey(HttpStatusExtensions.StatusCodeMetadataKey).ShouldBeFalse();
        // RecordError (one error) sets only the error.type tag; RecordErrors also adds events.
        span.Received(1).SetTag("error.type", NotFoundError.ErrorCode);
    }

    [Fact]
    public async Task GetFirstAsync_RequestFails_RecordsErrorsAndDoesNotMap()
    {
        // Arrange
        var sut = CreateSut(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable), out _);
        using var span = CreateRecordingSpan();
        var mapped = false;

        // Act
        var result = await sut.GetFirstAsync<GoldPriceDto, decimal>(span, "Operation", OpenUrzednikResult.Success(), () => "cenyzlota", JsonContext.GoldPriceDtoArray, dto =>
        {
            mapped = true;
            return dto.Price;
        }, TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<HttpServiceUnavailableError>();
        mapped.ShouldBeFalse();
        span.Received(1).AddEvent("error", "error.type", ServiceUnavailableError.ErrorCode);
    }

    [Fact]
    public async Task GetFirstAsync_CallerSynchronizationContext_DoesNotResumeOnIt()
    {
        // Arrange
        var sut = CreateAsyncSut("""[{"data":"2026-08-20","cena":522.32}]""");

        // Act
        var posts = await CountingSynchronizationContext.CountPostsAsync(() => sut.GetFirstAsync<GoldPriceDto, decimal>(Substitute.For<IOpenUrzednikSpan>(),
            "Operation", OpenUrzednikResult.Success(), () => "cenyzlota", JsonContext.GoldPriceDtoArray, dto => dto.Price, TestContext.Current.CancellationToken));

        // Assert
        posts.ShouldBe(0);
    }
}
