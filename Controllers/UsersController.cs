using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using POS_MT.Data;
using POS_MT.Interfaces;
using POS_MT.Models;
using POS_MT.Services;
using POS_MT.ViewModels;

namespace POS_MT.Controllers;

[Authorize(Policy = "AdminOnly")]
public class UsersController : Controller
{
    private readonly POSDbContext _db;
    private readonly IAuditService _audit;
    private readonly IPasswordHashService _hash;
    private readonly IUserSchemaService _userSchema;
    private readonly ILogger<UsersController> _logger;

    public UsersController(
        POSDbContext db,
        IAuditService audit,
        IPasswordHashService hash,
        IUserSchemaService userSchema,
        ILogger<UsersController> logger)
    {
        _db = db;
        _audit = audit;
        _hash = hash;
        _userSchema = userSchema;
        _logger = logger;
    }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        await _userSchema.EnsureSchemaAsync(ct);

        // Normalize legacy "Admin" role labels to Administrator.
        // Never fail the page if rename is blocked (short RoleName column, permissions, etc.).
        try
        {
            await _db.Users
                .Where(x => x.RoleName == "Admin")
                .ExecuteUpdateAsync(
                    s => s.SetProperty(u => u.RoleName, AppRoles.Administrator),
                    ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not normalize legacy Admin role labels on Users/Index.");
        }

        return View(await _db.Users.AsNoTracking().OrderBy(x => x.UserName).ToListAsync(ct));
    }

    public async Task<IActionResult> Create(CancellationToken ct)
    {
        await LoadLookupsAsync(ct);
        return View(new UserFormViewModel { IsActive = true, RoleName = "Cashier" });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(UserFormViewModel model, CancellationToken ct)
    {
        NormalizeOptionalFields(model);
        ValidateUserForm(model, requirePassword: true);

        if (!ModelState.IsValid)
        {
            await LoadLookupsAsync(ct);
            return View(model);
        }

        var userName = model.UserName.Trim();
        if (await _db.Users.AnyAsync(x => x.UserName == userName, ct))
        {
            ModelState.AddModelError(nameof(model.UserName), "Username already exists.");
            await LoadLookupsAsync(ct);
            return View(model);
        }

        var e = new User
        {
            UserName = userName,
            FullName = model.FullName.Trim(),
            PasswordHash = _hash.Hash(model.Password!),
            MobileNo = NormalizeName(model.MobileNo),
            Email = NormalizeName(model.Email),
            RoleName = AppRoles.Normalize(model.RoleName),
            UserType = NormalizeName(model.UserType),
            TerminalName = NormalizeName(model.TerminalName)!,
            Branch = NormalizeName(model.Branch),
            IsActive = model.IsActive,
            CreatedDate = DateTime.Now
        };

        try
        {
            _db.Users.Add(e);
            await _db.SaveChangesAsync(ct);
            await _audit.WriteAsync("Create", "Users", e.Uid.ToString(), $"Created user {e.UserName}", ct);
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(string.Empty, "Could not save user. Username or email may already exist.");
            await LoadLookupsAsync(ct);
            return View(model);
        }
        catch (Exception)
        {
            ModelState.AddModelError(string.Empty, "Could not save user because of an unexpected error. Try again.");
            await LoadLookupsAsync(ct);
            return View(model);
        }

        TempData["Success"] = $"User '{e.UserName}' created successfully.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var e = await _db.Users.FindAsync([id], ct);
        if (e is null) return NotFound();

        await LoadLookupsAsync(ct);
        return View(new UserFormViewModel
        {
            Uid = e.Uid,
            UserName = e.UserName,
            FullName = e.FullName,
            MobileNo = e.MobileNo,
            Email = e.Email,
            RoleName = e.RoleName,
            UserType = e.UserType,
            TerminalName = e.TerminalName ?? string.Empty,
            Branch = e.Branch,
            IsActive = e.IsActive
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, UserFormViewModel model, CancellationToken ct)
    {
        if (id != model.Uid) return BadRequest();

        NormalizeOptionalFields(model);
        ValidateUserForm(model, requirePassword: false);

        if (!ModelState.IsValid)
        {
            await LoadLookupsAsync(ct);
            return View(model);
        }

        var e = await _db.Users.FindAsync([id], ct);
        if (e is null) return NotFound();

        var userName = model.UserName.Trim();
        if (await _db.Users.AnyAsync(x => x.UserName == userName && x.Uid != id, ct))
        {
            ModelState.AddModelError(nameof(model.UserName), "Username already exists.");
            await LoadLookupsAsync(ct);
            return View(model);
        }

        e.UserName = userName;
        e.FullName = model.FullName.Trim();
        e.MobileNo = NormalizeName(model.MobileNo);
        e.Email = NormalizeName(model.Email);
        e.RoleName = AppRoles.Normalize(model.RoleName);
        e.UserType = NormalizeName(model.UserType);
        e.TerminalName = NormalizeName(model.TerminalName)!;
        e.Branch = NormalizeName(model.Branch);
        e.IsActive = model.IsActive;
        e.UpdatedDate = DateTime.Now;
        if (!string.IsNullOrWhiteSpace(model.Password))
            e.PasswordHash = _hash.Hash(model.Password);

        try
        {
            await _db.SaveChangesAsync(ct);
            await _audit.WriteAsync("Update", "Users", e.Uid.ToString(), $"Updated user {e.UserName}", ct);
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(string.Empty, "Could not update user. Username or email may already exist.");
            await LoadLookupsAsync(ct);
            return View(model);
        }
        catch (Exception)
        {
            ModelState.AddModelError(string.Empty, "Could not update user because of an unexpected error. Try again.");
            await LoadLookupsAsync(ct);
            return View(model);
        }

        TempData["Success"] = $"User '{e.UserName}' updated successfully.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var e = await _db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Uid == id, ct);
        return e is null ? NotFound() : View(e);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Deactivate(int id, CancellationToken ct)
    {
        var e = await _db.Users.FindAsync([id], ct);
        if (e is null) return NotFound();
        e.IsActive = false;
        e.UpdatedDate = DateTime.Now;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync("Cancel", "Users", e.Uid.ToString(), $"Deactivated {e.UserName}", ct);
        TempData["Success"] = "User deactivated.";
        return RedirectToAction(nameof(Index));
    }

    private async Task LoadLookupsAsync(CancellationToken ct)
    {
        ViewBag.Terminals = await _db.Terminals.AsNoTracking()
            .Where(x => x.IsActive)
            .OrderBy(x => x.TerminalName)
            .Select(x => new SelectListItem
            {
                Value = x.TerminalName,
                Text = x.TerminalName
            })
            .ToListAsync(ct);

        ViewBag.Branches = await _db.Branches.AsNoTracking()
            .Where(x => x.IsActive)
            .OrderBy(x => x.BranchName)
            .Select(x => new SelectListItem
            {
                Value = x.BranchName,
                Text = x.BranchName
            })
            .ToListAsync(ct);
    }

    private void ValidateUserForm(UserFormViewModel model, bool requirePassword)
    {
        if (string.IsNullOrWhiteSpace(model.UserName))
            ModelState.AddModelError(nameof(model.UserName), "Username is required.");
        if (string.IsNullOrWhiteSpace(model.FullName))
            ModelState.AddModelError(nameof(model.FullName), "Full name is required.");

        if (requirePassword)
        {
            if (string.IsNullOrWhiteSpace(model.Password))
                ModelState.AddModelError(nameof(model.Password), "Password is required.");
            else if (!AppRoles.IsPasswordStrongEnough(model.Password, out var pwdError))
                ModelState.AddModelError(nameof(model.Password), pwdError);
        }
        else if (!string.IsNullOrWhiteSpace(model.Password)
                 && !AppRoles.IsPasswordStrongEnough(model.Password, out var pwdError))
        {
            ModelState.AddModelError(nameof(model.Password), pwdError);
        }

        if (string.IsNullOrWhiteSpace(model.TerminalName))
            ModelState.AddModelError(nameof(model.TerminalName), "Terminal is required. Select an active terminal.");
        if (!AppRoles.IsKnown(model.RoleName))
            ModelState.AddModelError(nameof(model.RoleName), "Select a valid role.");
    }

    private void NormalizeOptionalFields(UserFormViewModel model)
    {
        model.UserName = model.UserName?.Trim() ?? string.Empty;
        model.FullName = model.FullName?.Trim() ?? string.Empty;
        model.MobileNo = NormalizeName(model.MobileNo);
        model.Email = NormalizeName(model.Email);
        model.UserType = NormalizeName(model.UserType);
        model.TerminalName = model.TerminalName?.Trim() ?? string.Empty;
        model.Branch = NormalizeName(model.Branch);
        model.Password = string.IsNullOrWhiteSpace(model.Password) ? null : model.Password;

        // Empty email should not fail [EmailAddress] binding quirks.
        if (model.Email is null)
            ModelState.Remove(nameof(model.Email));
    }

    private static string? NormalizeName(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
