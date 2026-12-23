namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// The ministry's 17 test pairs (<c>dane_testowe.txt</c>, provenance in <c>Fixtures/PROVENANCE.md</c>) against its test day
/// <c>20191121.json</c>: 14 match a hash of the file directly (12 active, 2 exempt), the other 3 through the file's one mask
/// (<c>XX10205561YYYYXXXXXXXXXXXX</c>), all active. Checked with a plain Python chain on 23.12.2026. No NIP of them is in the file alone.
/// The three virtual accounts have invalid check digits (the mask hides them as <c>X</c>), so the verifier rejects them as input; the
/// tests check them through the mask candidates and a store instead.
/// </summary>
internal static class MinistryTestPairs
{
    internal static readonly (string Nip, string Account, VatStatus Status, bool VirtualAccount)[] All =
    [
        ("9810000054", "70102035709724546729803218", VatStatus.Active, false),
        ("1120000322", "83249000054243980827278527", VatStatus.Active, false),
        ("1120000428", "89926400093578089389446762", VatStatus.Active, false),
        ("1810004094", "39102055610000370202959088", VatStatus.Active, false),
        ("1120000411", "33144010558221640315760086", VatStatus.Exempt, false),
        ("1810004094", "17102055612150976534289857", VatStatus.Active, true),
        ("1810004094", "19102055612143765789973554", VatStatus.Active, true),
        ("1810004094", "38102055610000320209756141", VatStatus.Active, false),
        ("1120000351", "98124062349989896801925550", VatStatus.Exempt, false),
        ("1810004094", "29102055614444789887664831", VatStatus.Active, true),
        ("1810004094", "23102055610000340209684145", VatStatus.Active, false),
        ("1130013160", "57102010550000910200159426", VatStatus.Active, false),
        ("1130013160", "53102011560000740200072686", VatStatus.Active, false),
        ("1130013160", "31102011560000730200166736", VatStatus.Active, false),
        ("5838154651", "63102011560000710200483933", VatStatus.Active, false),
        ("5838154651", "24102055610000360209622046", VatStatus.Active, false),
        ("9889982762", "63102011560000710200483933", VatStatus.Active, false),
    ];

    /// <summary>The pairs that match through the mask: their accounts' check digits are invalid.</summary>
    public static TheoryData<string, string> Virtual()
    {
        var data = new TheoryData<string, string>();
        foreach (var pair in All.Where(pair => pair.VirtualAccount))
            data.Add(pair.Nip, pair.Account);
        return data;
    }

    /// <summary>The pairs that match a hash of the file directly.</summary>
    public static TheoryData<string, string> Direct()
    {
        var data = new TheoryData<string, string>();
        foreach (var pair in All.Where(pair => !pair.VirtualAccount))
            data.Add(pair.Nip, pair.Account);
        return data;
    }
}
