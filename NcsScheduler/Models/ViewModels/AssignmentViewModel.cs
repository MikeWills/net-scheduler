using NcsScheduler.Models.Domain;

namespace NcsScheduler.Models.ViewModels;

/// <summary>An upcoming session covered by a one-time sub; Regular is the NCS it reverts to (null = none).</summary>
public record ActiveSubItem(NetSession Session, NetController Sub, NetController? Regular);

public class AssignmentSlotItem
{
    public NetSession Session { get; set; } = null!;
    public NetController? StandingController { get; set; }
    public List<SessionAssignment> Volunteers { get; set; } = [];
}
