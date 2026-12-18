using NcsScheduler.Models.Domain;
using NcsScheduler.Models.ViewModels;

namespace NcsScheduler.Helpers;

/// <summary>An existing net controller, as the import planner needs to see it.</summary>
public record ExistingController(int Id, string Callsign, string? MemberNumber, string Name, string? Email, string? Phone);

public enum ImportAction { Add, Update, Unchanged, Error }

public class ImportPlanRow
{
    public ImportRowViewModel Row { get; init; } = new();
    public ImportAction Action { get; init; }
    /// <summary>The matched controller, for Update and Unchanged.</summary>
    public int? ExistingId { get; init; }
    public string? ExistingCallsign { get; init; }
    public string? Error { get; init; }
    /// <summary>Human-readable field changes for an Update, e.g. "Email a → b".</summary>
    public List<string> Changes { get; init; } = [];
}

/// <summary>
/// Decides what the controller CSV import does with each row. The file is the master list:
/// a row matches an existing controller when its callsign OR its member number matches
/// (callsigns change; member numbers don't). A matched controller takes the file's callsign
/// and name, and its email and phone when those cells are not blank. A blank stored member
/// number is filled in; a different stored member number is an error (likely a reissued call).
/// </summary>
public static class ControllerImportPlanner
{
    public static List<ImportPlanRow> Plan(IEnumerable<ImportRowViewModel> rows, IReadOnlyCollection<ExistingController> existing)
    {
        var byCall = existing.ToDictionary(e => e.Callsign, StringComparer.OrdinalIgnoreCase);
        var byMember = existing
            .Where(e => !string.IsNullOrWhiteSpace(e.MemberNumber))
            .GroupBy(e => NormalizeMember(e.MemberNumber)!)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var seenCalls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenMembers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var matchedIds = new HashSet<int>();
        var plan = new List<ImportPlanRow>();

        foreach (var row in rows)
        {
            row.Callsign = (row.Callsign ?? "").Trim().ToUpperInvariant();
            var member = NormalizeMember(row.MemberNumber);

            var error = Validate(row);
            if (error is null && seenCalls.Contains(row.Callsign))
                error = $"Callsign {row.Callsign} appears more than once in this file.";
            if (error is null && member is not null && seenMembers.Contains(member))
                error = $"Member # {member} appears more than once in this file.";
            if (error is not null)
            {
                plan.Add(Fail(row, error));
                continue;
            }

            seenCalls.Add(row.Callsign);
            if (member is not null) seenMembers.Add(member);

            byCall.TryGetValue(row.Callsign, out var callMatch);
            ExistingController? memberMatch = null;
            if (member is not null) byMember.TryGetValue(member, out memberMatch);

            if (callMatch is not null && memberMatch is not null && callMatch.Id != memberMatch.Id)
            {
                plan.Add(Fail(row, $"Callsign {row.Callsign} belongs to {callMatch.Callsign}'s record but member # {member} " +
                                   $"belongs to {memberMatch.Callsign}. Fix one of them by hand first."));
                continue;
            }

            var match = callMatch ?? memberMatch;
            if (match is null)
            {
                plan.Add(new ImportPlanRow { Row = row, Action = ImportAction.Add });
                continue;
            }

            var storedMember = NormalizeMember(match.MemberNumber);
            if (member is not null && storedMember is not null &&
                !string.Equals(member, storedMember, StringComparison.OrdinalIgnoreCase))
            {
                plan.Add(Fail(row, $"{match.Callsign} is member # {storedMember} in the system but # {member} in the file. " +
                                   "The callsign may have been reissued; check it by hand."));
                continue;
            }

            if (!matchedIds.Add(match.Id))
            {
                plan.Add(Fail(row, $"Matches {match.Callsign}, which an earlier row in this file already updates."));
                continue;
            }

            var changes = Diff(match, row, member);
            plan.Add(new ImportPlanRow
            {
                Row = row,
                Action = changes.Count == 0 ? ImportAction.Unchanged : ImportAction.Update,
                ExistingId = match.Id,
                ExistingCallsign = match.Callsign,
                Changes = changes,
            });
        }

        return plan;
    }

    /// <summary>Applies a planned Update to a tracked controller (same rules as <see cref="Plan"/>).</summary>
    public static void Apply(NetController nc, ImportRowViewModel row)
    {
        nc.Callsign = row.Callsign.Trim().ToUpperInvariant();
        nc.Name = row.Name.Trim();
        if (!string.IsNullOrWhiteSpace(row.Email)) nc.Email = row.Email.Trim();
        if (!string.IsNullOrWhiteSpace(row.Phone)) nc.Phone = row.Phone.Trim();
        var member = NormalizeMember(row.MemberNumber);
        if (member is not null && string.IsNullOrWhiteSpace(nc.MemberNumber)) nc.MemberNumber = member;
    }

    private static List<string> Diff(ExistingController e, ImportRowViewModel row, string? member)
    {
        var changes = new List<string>();
        if (!string.Equals(e.Callsign, row.Callsign, StringComparison.Ordinal))
            changes.Add($"Callsign {e.Callsign} → {row.Callsign}");
        if (member is not null && string.IsNullOrWhiteSpace(e.MemberNumber))
            changes.Add($"Member # (none) → {member}");
        if (!string.Equals(e.Name, row.Name.Trim(), StringComparison.Ordinal))
            changes.Add($"Name {e.Name} → {row.Name.Trim()}");
        if (!string.IsNullOrWhiteSpace(row.Email) && !string.Equals(e.Email, row.Email.Trim(), StringComparison.OrdinalIgnoreCase))
            changes.Add($"Email {e.Email ?? "(none)"} → {row.Email.Trim()}");
        if (!string.IsNullOrWhiteSpace(row.Phone) && !string.Equals(e.Phone, row.Phone.Trim(), StringComparison.Ordinal))
            changes.Add($"Phone {e.Phone ?? "(none)"} → {row.Phone.Trim()}");
        return changes;
    }

    private static string? Validate(ImportRowViewModel row)
    {
        if (string.IsNullOrWhiteSpace(row.Callsign)) return "Callsign is required.";
        if (string.IsNullOrWhiteSpace(row.Name)) return "Name is required.";
        if (!string.IsNullOrWhiteSpace(row.Email))
        {
            try { _ = new System.Net.Mail.MailAddress(row.Email.Trim()); }
            catch (FormatException) { return "Email address is not valid."; }
        }
        return null;
    }

    private static string? NormalizeMember(string? member) =>
        string.IsNullOrWhiteSpace(member) ? null : member.Trim();

    private static ImportPlanRow Fail(ImportRowViewModel row, string error) =>
        new() { Row = row, Action = ImportAction.Error, Error = error };
}
