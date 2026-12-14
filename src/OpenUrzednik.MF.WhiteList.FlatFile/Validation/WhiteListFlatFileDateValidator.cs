using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Validation;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Validation;

/// <summary>
/// Accepts the days the ministry can have an archive of: any day up to tomorrow by the Warsaw calendar (a day's archive is generated
/// the evening before). A later day can't exist yet, so checking first spends no download. Old days pass: the host answers 404 for a
/// day it no longer keeps (<see cref="WhiteListFlatFileExpiredError"/>). The error is a <see cref="ValidationError{T}"/> of
/// <see cref="DateTime"/> (ADR-0005), never of the internal <c>DateOnly</c>.
/// </summary>
internal sealed class WhiteListFlatFileDateValidator(string propertyName, DateOnly value, DateOnly today) : ValueValidator<DateOnly>(propertyName, value)
{
    public override string Name => "whiteListFlatFileDate";

    public override OpenUrzednikResult Validate()
    {
        var tomorrow = today.AddDays(1);

        // DayNumber ignores the time of day a DateTime can carry on netstandard2.0.
        if (Value.DayNumber > tomorrow.DayNumber)
        {
            return OpenUrzednikResult.Failure(new ValidationError<DateTime>(
                $"'{PropertyName}' should not be later than tomorrow ({tomorrow.ToIso8601String()}, Europe/Warsaw): the ministry publishes a day's flat file the evening before.",
                Name, PropertyName, Value.ToPublicDate()));
        }

        return OpenUrzednikResult.Success();
    }
}
