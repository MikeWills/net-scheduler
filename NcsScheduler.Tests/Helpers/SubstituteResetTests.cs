using NcsScheduler.Helpers;
using NcsScheduler.Models.Domain;

namespace NcsScheduler.Tests.Helpers;

public class SubstituteResetTests
{
    private static SessionAssignment A(AssignmentType type, AssignmentStatus status)
        => new() { AssignmentType = type, Status = status };

    [Fact]
    public void Confirmed_substitute_is_cancelled()
    {
        var sub = A(AssignmentType.Substitute, AssignmentStatus.Confirmed);

        var count = SubstituteReset.CancelSubstitutes([sub]);

        Assert.Equal(1, count);
        Assert.Equal(AssignmentStatus.Cancelled, sub.Status);
    }

    [Fact]
    public void Volunteers_and_backups_are_left_alone()
    {
        var vol = A(AssignmentType.Volunteer, AssignmentStatus.Scheduled);
        var backup = A(AssignmentType.Backup, AssignmentStatus.Confirmed);

        var count = SubstituteReset.CancelSubstitutes([vol, backup]);

        Assert.Equal(0, count);
        Assert.Equal(AssignmentStatus.Scheduled, vol.Status);
        Assert.Equal(AssignmentStatus.Confirmed, backup.Status);
    }

    [Fact]
    public void Already_cancelled_substitutes_are_not_counted()
    {
        var old = A(AssignmentType.Substitute, AssignmentStatus.Cancelled);

        Assert.Equal(0, SubstituteReset.CancelSubstitutes([old]));
    }

    [Fact]
    public void Regular_assignments_are_left_alone()
    {
        var reg = A(AssignmentType.Regular, AssignmentStatus.Confirmed);

        Assert.Equal(0, SubstituteReset.CancelSubstitutes([reg]));
        Assert.Equal(AssignmentStatus.Confirmed, reg.Status);
    }
}
