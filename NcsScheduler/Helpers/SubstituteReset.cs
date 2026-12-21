using NcsScheduler.Models.Domain;

namespace NcsScheduler.Helpers;

/// <summary>
/// Undoes a one-time substitute. Schedule resolution ignores Cancelled assignments,
/// so cancelling the sub makes the session fall back to the regular (standing) NCS.
/// </summary>
public static class SubstituteReset
{
    /// <summary>Cancels every active Substitute assignment. Returns how many were cancelled.</summary>
    public static int CancelSubstitutes(IEnumerable<SessionAssignment> assignments)
    {
        var count = 0;
        foreach (var a in assignments)
        {
            if (a.AssignmentType != AssignmentType.Substitute || a.Status == AssignmentStatus.Cancelled)
                continue;
            a.Status = AssignmentStatus.Cancelled;
            count++;
        }
        return count;
    }
}
