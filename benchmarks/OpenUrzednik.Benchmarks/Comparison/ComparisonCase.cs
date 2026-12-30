namespace OpenUrzednik.Benchmarks.Comparison;

/// <summary>One check of the library comparison (#465): a NIP and an account, and the answer the package gave on the data set's day.</summary>
/// <param name="Name">What the case stands for: <see cref="ComparisonSet.ListedName"/>, <see cref="ComparisonSet.MissAtMaskedBankName"/>,
/// <see cref="ComparisonSet.VirtualHitName"/> or <see cref="ComparisonSet.CandidateName"/>.</param>
/// <param name="Nip">The NIP's 10 digits.</param>
/// <param name="Account">The account's 26 digits.</param>
/// <param name="Answer">The answer (<see cref="ComparisonSet.Answer"/>), which each side checks its own against.</param>
internal sealed record ComparisonCase(string Name, string Nip, string Account, string Answer);
