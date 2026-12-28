using System.Net;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.TestCommon;
using OpenUrzednik.Transport.Http;

using Shouldly;

namespace OpenUrzednik.Architecture.Tests;

// ADR-0031: every error's Metadata follows the JSON-shaped rule (TestCommon's ShouldFollowTheMetadataRule). One sample of each
// concrete public error type runs through it; a new error type needs a sample here, or the coverage test fails.
public class ErrorMetadataTest
{
    private static readonly DateTime Date = new(2026, 1, 5);

    private static readonly Dictionary<Type, Func<OpenUrzednikError>> Samples = new()
    {
        // Core
        [typeof(BadRequestError)] = () => new BadRequestError("Bad request."),
        [typeof(ConnectionFailedError)] = () => new ConnectionFailedError("Connection failed.", new IOException("Reset by peer.")),
        [typeof(ChecksumMismatchError)] = () => new ChecksumMismatchError("Checksum mismatch.", "SHA-512", new string('a', 128), new string('b', 128)),
        [typeof(IntegrityCheckFailedError)] = () => new IntegrityCheckFailedError("Integrity check failed."),
        [typeof(NotFoundError)] = () => new NotFoundError("Not found."),
        [typeof(RateLimitExceededError)] = () => new RateLimitExceededError("Too many requests.", TimeSpan.FromSeconds(30)),
        [typeof(RequestTimeoutError)] = () => new RequestTimeoutError("Timed out.", TimeSpan.FromSeconds(10)),
        [typeof(SerializationError)] = () => new SerializationError("Bad payload.", new FormatException("Unexpected token.")),
        [typeof(ServiceUnavailableError)] = () => new ServiceUnavailableError("Unavailable."),
        [typeof(UnauthorizedError)] = () => new UnauthorizedError("Unauthorized."),
        [typeof(UnknownError)] = () => new UnknownError("Unknown."),
        [typeof(ValidationError)] = () => new ValidationError("Invalid.", "rule", "name", "value"),
        [typeof(ValidationError<>)] = () => new ValidationError<DateTime>("Invalid.", "rule", "date", Date),
        [typeof(RangeValidationError<>)] = () => new RangeValidationError<DateTime>("Invalid.", "rule", "from", Date, "to", Date.AddDays(1)),

        // OpenUrzednik.Transport.Http
        [typeof(HttpBadRequestError)] = () => new HttpBadRequestError("Bad request.", HttpStatusCode.BadRequest),
        [typeof(HttpNotFoundError)] = () => new HttpNotFoundError("Not found.", HttpStatusCode.NotFound),
        [typeof(HttpRateLimitExceededError)] = () => new HttpRateLimitExceededError("Too many requests.", TimeSpan.FromSeconds(30), HttpStatusCode.TooManyRequests),
        [typeof(HttpRequestTimeoutError)] = () => new HttpRequestTimeoutError("Timed out.", HttpStatusCode.RequestTimeout),
        [typeof(HttpServiceUnavailableError)] = () => new HttpServiceUnavailableError("Unavailable.", HttpStatusCode.ServiceUnavailable),
        [typeof(HttpUnauthorizedError)] = () => new HttpUnauthorizedError("Unauthorized.", HttpStatusCode.Unauthorized),
        [typeof(HttpUnknownError)] = () => new HttpUnknownError("Unknown.", HttpStatusCode.InternalServerError),

        // OpenUrzednik.MF.WhiteList
        [typeof(WhiteListBadRequestError)] = () => new WhiteListBadRequestError("Bad request.", HttpStatusCode.BadRequest, "WL-113"),
        [typeof(WhiteListNotFoundError)] = () => new WhiteListNotFoundError("Not found.", "abc-123", new DateTimeOffset(Date, TimeSpan.FromHours(1))),
        [typeof(WhiteListQueryRejectedError)] = () => new WhiteListQueryRejectedError("Rejected.", "WL-115"),
        [typeof(WhiteListRateLimitExceededError)] = () => new WhiteListRateLimitExceededError("Too many requests.", TimeSpan.FromSeconds(30), HttpStatusCode.TooManyRequests, "WL-190"),
        [typeof(WhiteListServiceInactiveError)] = () => new WhiteListServiceInactiveError("Inactive.", "WL-196"),
        [typeof(WhiteListServiceUnavailableError)] = () => new WhiteListServiceUnavailableError("Unavailable.", HttpStatusCode.ServiceUnavailable, "WL-191"),
        [typeof(WhiteListUnknownError)] = () => new WhiteListUnknownError("Unknown.", HttpStatusCode.InternalServerError, "WL-100"),

        // OpenUrzednik.MF.WhiteList.FlatFile
        [typeof(WhiteListFlatFileArchiveNotFoundError)] = () => new WhiteListFlatFileArchiveNotFoundError("Not in the archive store.", Date),
        [typeof(WhiteListFlatFileBlockDamagedError)] = () => new WhiteListFlatFileBlockDamagedError("Damaged block.", 8_192),
        [typeof(WhiteListFlatFileChecksumInvalidError)] = () => new WhiteListFlatFileChecksumInvalidError("No valid checksum."),
        [typeof(WhiteListFlatFileChecksumMismatchError)] = () => new WhiteListFlatFileChecksumMismatchError("Checksum mismatch.", "SHA-512", new string('a', 128), new string('b', 128)),
        [typeof(WhiteListFlatFileChecksumMissingError)] = () => new WhiteListFlatFileChecksumMissingError("No checksum."),
        [typeof(WhiteListFlatFileCountMismatchError)] = () => new WhiteListFlatFileCountMismatchError("Bad length.", 3, 2, 1, 4_096, 4_000),
        [typeof(WhiteListFlatFileDateMismatchError)] = () => new WhiteListFlatFileDateMismatchError("Other day.", Date, Date.AddDays(-1)),
        [typeof(WhiteListFlatFileDayNotFoundError)] = () => new WhiteListFlatFileDayNotFoundError("Not in the hot store.", Date),
        [typeof(WhiteListFlatFileExpiredError)] = () => new WhiteListFlatFileExpiredError("Expired.", HttpStatusCode.NotFound, Date),
        [typeof(WhiteListFlatFileHeaderInvalidError)] = () => new WhiteListFlatFileHeaderInvalidError("Bad header.", "magic"),
        [typeof(WhiteListFlatFileNotPublishedError)] = () => new WhiteListFlatFileNotPublishedError("Not published.", HttpStatusCode.NotFound, Date),
        [typeof(WhiteListFlatFileNotSortedError)] = () => new WhiteListFlatFileNotSortedError("Unsorted.", WhiteListFlatFileList.Active, 7),
        [typeof(WhiteListFlatFileRateLimitExceededError)] = () => new WhiteListFlatFileRateLimitExceededError("Too many requests.", TimeSpan.FromHours(3), HttpStatusCode.TooManyRequests, true),
    };

    public static TheoryData<string> SampleTypes() => new(Samples.Keys.Select(Name));

    [Theory]
    [MemberData(nameof(SampleTypes))]
    public void Metadata_OfEveryErrorType_FollowsTheMetadataRule(string errorType)
    {
        // Arrange
        var sample = Samples.Single(sample => Name(sample.Key) == errorType);
        var error = sample.Value();

        // Act & Assert
        (error.GetType().IsGenericType ? error.GetType().GetGenericTypeDefinition() : error.GetType())
            .ShouldBe(sample.Key, "the sample builds a different type than its key");
        error.ShouldFollowTheMetadataRule();
    }

    [Fact]
    public void Samples_Always_CoverEveryConcretePublicErrorType()
    {
        // Act
        var missing = PublicSurface.Types()
            .Where(type => !type.IsAbstract && type.IsSubclassOf(typeof(OpenUrzednikError)))
            .Where(type => !Samples.ContainsKey(type))
            .Select(Name)
            .ToList();

        // Assert
        missing.ShouldBeEmpty("add a sample of each new error type");
    }

    // An app reads an error's details by its type (`is WhiteListNotFoundError`, ADR-0031), and the samples above can only build
    // public types, so every error type is public.
    [Fact]
    public void ErrorType_InAnyPackage_IsPublic()
    {
        // Act
        var hidden = SrcAssemblies.All
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.IsSubclassOf(typeof(OpenUrzednikError)))
            .Except(PublicSurface.Types())
            .Select(Name)
            .ToList();

        // Assert
        hidden.ShouldBeEmpty();
    }

    private static string Name(Type type) => type.FullName ?? type.Name;
}
