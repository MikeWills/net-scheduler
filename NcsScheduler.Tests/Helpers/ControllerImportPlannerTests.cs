using NcsScheduler.Helpers;
using NcsScheduler.Models.Domain;
using NcsScheduler.Models.ViewModels;

namespace NcsScheduler.Tests.Helpers;

public class ControllerImportPlannerTests
{
    private static ExistingController Existing(int id, string call, string? member,
        string name = "Old Name", string? email = "old@example.com", string? phone = "555-0000")
        => new(id, call, member, name, email, phone);

    private static ImportRowViewModel Row(string call, string? member, string name = "Old Name",
        string? email = null, string? phone = null)
        => new() { Callsign = call, MemberNumber = member, Name = name, Email = email, Phone = phone };

    private static ImportPlanRow Single(IEnumerable<ImportRowViewModel> rows, params ExistingController[] existing)
        => Assert.Single(ControllerImportPlanner.Plan(rows, existing));

    // ── New controllers ──────────────────────────────────────────────────────

    [Fact]
    public void No_match_on_callsign_or_member_number_is_added()
    {
        var p = Single([Row("N2SV", "20001")], Existing(1, "KD4K", "15137"));

        Assert.Equal(ImportAction.Add, p.Action);
        Assert.Null(p.ExistingId);
    }

    // ── Matching ─────────────────────────────────────────────────────────────

    [Fact]
    public void Callsign_match_updates_that_controller()
    {
        var p = Single([Row("kd4k", "15137", email: "new@example.com")], Existing(1, "KD4K", "15137"));

        Assert.Equal(ImportAction.Update, p.Action);
        Assert.Equal(1, p.ExistingId);
    }

    [Fact]
    public void Member_number_match_with_new_callsign_updates_and_renames()
    {
        var p = Single([Row("W4NEW", "15137")], Existing(1, "KD4K", "15137"));

        Assert.Equal(ImportAction.Update, p.Action);
        Assert.Equal(1, p.ExistingId);
        Assert.Contains("Callsign KD4K → W4NEW", p.Changes);
    }

    [Fact]
    public void Callsign_and_member_number_pointing_at_different_controllers_is_an_error()
    {
        var p = Single([Row("KD4K", "11818")], Existing(1, "KD4K", "15137"), Existing(2, "N3YRZ", "11818"));

        Assert.Equal(ImportAction.Error, p.Action);
        Assert.Contains("KD4K", p.Error);
        Assert.Contains("N3YRZ", p.Error);
    }

    [Fact]
    public void Callsign_match_with_a_different_stored_member_number_is_an_error()
    {
        // A reissued callsign: same call, different person.
        var p = Single([Row("KD4K", "99999")], Existing(1, "KD4K", "15137"));

        Assert.Equal(ImportAction.Error, p.Action);
        Assert.Contains("15137", p.Error);
        Assert.Contains("99999", p.Error);
    }

    [Fact]
    public void Callsign_match_fills_a_blank_stored_member_number()
    {
        var p = Single([Row("KD4K", "15137")], Existing(1, "KD4K", null));

        Assert.Equal(ImportAction.Update, p.Action);
        Assert.Contains("Member # (none) → 15137", p.Changes);
    }

    [Fact]
    public void Member_numbers_compare_ignoring_case_and_spaces()
    {
        var p = Single([Row("W4NEW", " ab12 ")], Existing(1, "KD4K", "AB12"));

        Assert.Equal(ImportAction.Update, p.Action);
        Assert.Equal(1, p.ExistingId);
    }

    // ── What gets overwritten ────────────────────────────────────────────────

    [Fact]
    public void Name_email_and_phone_from_the_file_overwrite_stored_values()
    {
        var p = Single([Row("KD4K", "15137", name: "New Name", email: "new@example.com", phone: "555-1111")],
            Existing(1, "KD4K", "15137"));

        Assert.Equal(ImportAction.Update, p.Action);
        Assert.Contains("Name Old Name → New Name", p.Changes);
        Assert.Contains("Email old@example.com → new@example.com", p.Changes);
        Assert.Contains("Phone 555-0000 → 555-1111", p.Changes);
    }

    [Fact]
    public void Blank_email_and_phone_in_the_file_keep_stored_values()
    {
        var p = Single([Row("KD4K", "15137", name: "Old Name", email: null, phone: null)],
            Existing(1, "KD4K", "15137"));

        Assert.Equal(ImportAction.Unchanged, p.Action);
        Assert.Empty(p.Changes);
    }

    [Fact]
    public void Identical_row_is_unchanged()
    {
        var p = Single([Row("KD4K", "15137", email: "old@example.com", phone: "555-0000")],
            Existing(1, "KD4K", "15137"));

        Assert.Equal(ImportAction.Unchanged, p.Action);
    }

    [Fact]
    public void Apply_sets_callsign_name_and_nonblank_contact_fields_only()
    {
        var nc = new NetController { Callsign = "KD4K", MemberNumber = null, Name = "Old", Email = "old@example.com", Phone = "555-0000" };

        ControllerImportPlanner.Apply(nc, Row("w4new", "15137", name: "New", email: null, phone: "555-1111"));

        Assert.Equal("W4NEW", nc.Callsign);
        Assert.Equal("15137", nc.MemberNumber);
        Assert.Equal("New", nc.Name);
        Assert.Equal("old@example.com", nc.Email); // blank in file: kept
        Assert.Equal("555-1111", nc.Phone);
    }

    // ── Duplicates inside the file ───────────────────────────────────────────

    [Fact]
    public void Same_callsign_twice_in_the_file_keeps_the_first()
    {
        var plan = ControllerImportPlanner.Plan([Row("N2SV", "1"), Row("n2sv", "2")], []);

        Assert.Equal(ImportAction.Add, plan[0].Action);
        Assert.Equal(ImportAction.Error, plan[1].Action);
        Assert.Contains("more than once", plan[1].Error);
    }

    [Fact]
    public void Same_member_number_twice_in_the_file_keeps_the_first()
    {
        var plan = ControllerImportPlanner.Plan([Row("N2SV", "20001"), Row("W1ABC", "20001")], []);

        Assert.Equal(ImportAction.Add, plan[0].Action);
        Assert.Equal(ImportAction.Error, plan[1].Action);
        Assert.Contains("more than once", plan[1].Error);
    }

    [Fact]
    public void Two_rows_matching_the_same_controller_keeps_the_first()
    {
        // Row 1 matches by callsign, row 2 by member number: both are controller 1.
        var plan = ControllerImportPlanner.Plan(
            [Row("KD4K", null, name: "A"), Row("W4NEW", "15137", name: "B")],
            [Existing(1, "KD4K", "15137")]);

        Assert.Equal(ImportAction.Update, plan[0].Action);
        Assert.Equal(ImportAction.Error, plan[1].Action);
    }

    // ── Basic validation (unchanged rules) ───────────────────────────────────

    [Theory]
    [InlineData("", "Name", null, "Callsign is required.")]
    [InlineData("N2SV", "", null, "Name is required.")]
    [InlineData("N2SV", "Name", "not-an-email", "Email address is not valid.")]
    public void Invalid_rows_are_errors(string call, string name, string? email, string expected)
    {
        var p = Single([Row(call, null, name: name, email: email)]);

        Assert.Equal(ImportAction.Error, p.Action);
        Assert.Equal(expected, p.Error);
    }
}
