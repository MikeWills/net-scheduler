using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NcsScheduler.Data;
using NcsScheduler.Helpers;
using NcsScheduler.Models.Domain;
using NcsScheduler.Models.ViewModels;
using NcsScheduler.Services;

namespace NcsScheduler.Controllers;

public class ControllersController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly ICallsignLookupService _lookup;

    public ControllersController(ApplicationDbContext db, ICallsignLookupService lookup)
    {
        _db = db;
        _lookup = lookup;
    }

    [Authorize(Roles = "SuperAdmin,BandCoordinator")]
    public async Task<IActionResult> Index()
    {
        var controllers = await _db.NetControllers
            .OrderByDescending(nc => nc.IsActive)
            .ThenBy(nc => nc.Callsign)
            .ToListAsync();
        return View(controllers);
    }

    /// <summary>Returns name and email for a callsign from QRZ, for filling in the controller form.</summary>
    [Authorize(Policy = "SuperAdminOnly")]
    [HttpGet]
    public async Task<IActionResult> Lookup(string? callsign, CancellationToken cancellationToken)
    {
        var cs = (callsign ?? "").Trim().ToUpperInvariant();
        if (!Regex.IsMatch(cs, "^[A-Z0-9/]{3,15}$"))
            return Json(new CallsignLookupResult(false, Message: "Enter a valid callsign."));

        return Json(await _lookup.LookupAsync(cs, cancellationToken));
    }

    [Authorize(Policy = "SuperAdminOnly")]
    [HttpGet]
    public IActionResult Create() => View(new ControllerEditViewModel());

    [Authorize(Policy = "SuperAdminOnly")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ControllerEditViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        if (await _db.NetControllers.AnyAsync(nc => nc.Callsign == model.Callsign.ToUpper()))
        {
            ModelState.AddModelError("Callsign", "A controller with this callsign already exists.");
            return View(model);
        }

        var nc = new NetController
        {
            Callsign = model.Callsign.ToUpper(),
            MemberNumber = model.MemberNumber,
            Name = model.Name,
            Email = model.Email,
            Phone = model.Phone,
            IsActive = true
        };
        _db.NetControllers.Add(nc);
        await _db.SaveChangesAsync();

        TempData["Success"] = $"Controller {nc.Callsign} created.";
        return RedirectToAction("Index");
    }

    [Authorize(Policy = "SuperAdminOnly")]
    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var nc = await _db.NetControllers.FirstOrDefaultAsync(nc => nc.Id == id);
        if (nc is null) return NotFound();

        var vm = new ControllerEditViewModel
        {
            Id = nc.Id,
            Callsign = nc.Callsign,
            MemberNumber = nc.MemberNumber,
            Name = nc.Name,
            Email = nc.Email,
            Phone = nc.Phone,
            IsActive = nc.IsActive
        };
        return View(vm);
    }

    [Authorize(Policy = "SuperAdminOnly")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(ControllerEditViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var nc = await _db.NetControllers.FirstOrDefaultAsync(nc => nc.Id == model.Id);
        if (nc is null) return NotFound();

        nc.Callsign = model.Callsign.ToUpper();
        nc.MemberNumber = model.MemberNumber;
        nc.Name = model.Name;
        nc.Email = model.Email;
        nc.Phone = model.Phone;
        nc.IsActive = model.IsActive;

        await _db.SaveChangesAsync();
        TempData["Success"] = $"Controller {nc.Callsign} updated.";
        return RedirectToAction("Index");
    }

    [Authorize(Policy = "SuperAdminOnly")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetActive(int id, bool active)
    {
        var nc = await _db.NetControllers.FindAsync(id);
        if (nc is null) return NotFound();

        nc.IsActive = active;
        await _db.SaveChangesAsync();

        TempData["Success"] = $"Controller {nc.Callsign} {(active ? "activated" : "deactivated")}.";
        return RedirectToAction("Index");
    }

    [Authorize(Policy = "SuperAdminOnly")]
    [HttpGet]
    public IActionResult Import() => View();

    [Authorize(Policy = "SuperAdminOnly")]
    [HttpGet]
    public IActionResult DownloadTemplate()
    {
        var csv = "Callsign,Name,Email,Phone,MemberNumber\r\n" +
                  "W1ABC,Jane Smith,jane@example.com,555-1234,12345\r\n" +
                  "K9XYZ,John Doe,,555-9876,\r\n";
        var bytes = Encoding.UTF8.GetBytes(csv);
        return File(bytes, "text/csv", "ncs-import-template.csv");
    }

    [Authorize(Policy = "SuperAdminOnly")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Import(IFormFile? file)
    {
        if (file is null || file.Length == 0)
        {
            ModelState.AddModelError("", "Please select a CSV file.");
            return View();
        }

        string content;
        using (var reader = new System.IO.StreamReader(file.OpenReadStream()))
            content = await reader.ReadToEndAsync();

        var lines = content.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 2)
        {
            ModelState.AddModelError("", "The file contains no data rows.");
            return View();
        }

        var rows = new List<ImportRowViewModel>();

        // Skip header row
        foreach (var rawLine in lines.Skip(1))
        {
            var line = rawLine.Trim('\r', ' ');
            if (string.IsNullOrWhiteSpace(line)) continue;

            var cols = SplitCsvLine(line);
            rows.Add(new ImportRowViewModel
            {
                Callsign     = cols.Length > 0 ? cols[0].Trim().ToUpper() : "",
                Name         = cols.Length > 1 ? cols[1].Trim() : "",
                Email        = cols.Length > 2 ? NullIfEmpty(cols[2]) : null,
                Phone        = cols.Length > 3 ? NullIfEmpty(cols[3]) : null,
                MemberNumber = cols.Length > 4 ? NullIfEmpty(cols[4]) : null,
            });
        }

        if (rows.Count == 0)
        {
            ModelState.AddModelError("", "No data rows found in the file.");
            return View();
        }

        var vm = new ImportPreviewViewModel
        {
            Plan = ControllerImportPlanner.Plan(rows, await LoadExistingForImportAsync()),
        };
        return View("ImportPreview", vm);
    }

    [Authorize(Policy = "SuperAdminOnly")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmImport(List<ImportRowViewModel> rows)
    {
        if (rows.Count == 0)
        {
            TempData["Error"] = "No rows to import.";
            return RedirectToAction("Import");
        }

        // Re-plan against the database as it is now; the preview may be stale.
        var plan = ControllerImportPlanner.Plan(rows, await LoadExistingForImportAsync());
        var updateIds = plan.Where(p => p.Action == ImportAction.Update).Select(p => p.ExistingId!.Value).ToList();
        var tracked = await _db.NetControllers.Where(nc => updateIds.Contains(nc.Id)).ToDictionaryAsync(nc => nc.Id);

        int added = 0, updated = 0;
        foreach (var p in plan)
        {
            switch (p.Action)
            {
                case ImportAction.Add:
                    _db.NetControllers.Add(new NetController
                    {
                        Callsign     = p.Row.Callsign.ToUpper(),
                        Name         = p.Row.Name.Trim(),
                        Email        = p.Row.Email?.Trim(),
                        Phone        = p.Row.Phone?.Trim(),
                        MemberNumber = p.Row.MemberNumber?.Trim(),
                        IsActive     = true
                    });
                    added++;
                    break;
                case ImportAction.Update when tracked.TryGetValue(p.ExistingId!.Value, out var nc):
                    ControllerImportPlanner.Apply(nc, p.Row);
                    updated++;
                    break;
            }
        }

        await _db.SaveChangesAsync();

        var skipped = plan.Count(p => p.Action == ImportAction.Error);
        var msg = $"{added} controller{(added == 1 ? "" : "s")} added, {updated} updated.";
        if (skipped > 0) msg += $" {skipped} row{(skipped == 1 ? "" : "s")} skipped because the data changed since the preview.";
        TempData["Success"] = msg;
        return RedirectToAction("Index");
    }

    private async Task<List<ExistingController>> LoadExistingForImportAsync() =>
        await _db.NetControllers
            .Select(nc => new ExistingController(nc.Id, nc.Callsign, nc.MemberNumber, nc.Name, nc.Email, nc.Phone))
            .ToListAsync();

    private static string[] SplitCsvLine(string line)
    {
        var fields = new List<string>();
        var sb = new StringBuilder();
        bool inQuotes = false;
        foreach (char c in line)
        {
            if (c == '"') inQuotes = !inQuotes;
            else if (c == ',' && !inQuotes) { fields.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(c);
        }
        fields.Add(sb.ToString());
        return [.. fields];
    }

    private static string? NullIfEmpty(string s) =>
        string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
