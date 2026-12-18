namespace NcsScheduler.Models.ViewModels;

public class ImportRowViewModel
{
    public string Callsign { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? MemberNumber { get; set; }
}

/// <summary>Import preview: what the CSV will add, update, leave alone, or reject.</summary>
public class ImportPreviewViewModel
{
    /// <summary>Every row in file order with its planned action (see ControllerImportPlanner).</summary>
    public List<NcsScheduler.Helpers.ImportPlanRow> Plan { get; set; } = [];

    public IEnumerable<NcsScheduler.Helpers.ImportPlanRow> Adds =>
        Plan.Where(p => p.Action == NcsScheduler.Helpers.ImportAction.Add);
    public IEnumerable<NcsScheduler.Helpers.ImportPlanRow> Updates =>
        Plan.Where(p => p.Action == NcsScheduler.Helpers.ImportAction.Update);
    public IEnumerable<NcsScheduler.Helpers.ImportPlanRow> Errors =>
        Plan.Where(p => p.Action == NcsScheduler.Helpers.ImportAction.Error);
    public int UnchangedCount => Plan.Count(p => p.Action == NcsScheduler.Helpers.ImportAction.Unchanged);
}
