using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using POS_MT.Data;
using POS_MT.Interfaces;
using POS_MT.Models;
using POS_MT.Services;
using POS_MT.ViewModels;

namespace POS_MT.Controllers;

[Authorize(Policy = "AdminOnly")]
public class SetupController : Controller
{
    public const string PosItemLayoutKey = "PosItemLayout";

    private readonly POSDbContext _db;
    private readonly IAuditService _audit;

    public SetupController(POSDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var layout = await _db.Configurations.AsNoTracking()
            .Where(x => x.ConfigKey == PosItemLayoutKey)
            .Select(x => x.ConfigValue)
            .FirstOrDefaultAsync(ct);

        var model = new ModuleCardsViewModel
        {
            PageTitle = "Setup",
            PageSubtitle = "Configure system settings and master data.",
            Modules = RoleModuleAccess.Filter(NavigationCatalog.SetupModules, User).ToList(),
            PosItemLayout = IsCardLayout(layout) ? "Card" : "Grid",
            CashSaleDate = ResolveSessionCashSaleDate()
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult SaveCashSaleDate(DateTime? saleDate)
    {
        var day = saleDate?.Date ?? DateTime.Today;
        if (day > DateTime.Today)
        {
            TempData["Error"] = "Sale date cannot be in the future.";
            return RedirectToAction(nameof(Index));
        }

        if (day == DateTime.Today)
        {
            HttpContext.Session.Remove(AccountController.SessionCashSaleDateKey);
            TempData["Success"] = "Cash sale date reset to today.";
        }
        else
        {
            HttpContext.Session.SetString(
                AccountController.SessionCashSaleDateKey,
                day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            TempData["Success"] =
                $"Temporary Cash sale date set to {day:dd-MMM-yyyy}. It resets to today on next login.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult ResetCashSaleDate()
    {
        HttpContext.Session.Remove(AccountController.SessionCashSaleDateKey);
        TempData["Success"] = "Cash sale date reset to today.";
        return RedirectToAction(nameof(Index));
    }

    private DateTime ResolveSessionCashSaleDate()
    {
        var raw = HttpContext.Session.GetString(AccountController.SessionCashSaleDateKey);
        if (string.IsNullOrWhiteSpace(raw))
            return DateTime.Today;

        if (DateTime.TryParseExact(
                raw.Trim(),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var day)
            && day.Date <= DateTime.Today)
        {
            return day.Date;
        }

        HttpContext.Session.Remove(AccountController.SessionCashSaleDateKey);
        return DateTime.Today;
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SavePosLayout(string? layout, CancellationToken ct)
    {
        var value = IsCardLayout(layout) ? "Card" : "Grid";
        var row = await _db.Configurations
            .Where(x => x.ConfigKey == PosItemLayoutKey)
            .OrderBy(x => x.Uid)
            .FirstOrDefaultAsync(ct);

        if (row is null)
        {
            row = new Configuration
            {
                ConfigKey = PosItemLayoutKey,
                ConfigValue = value
            };
            _db.Configurations.Add(row);
            await _db.SaveChangesAsync(ct);
            if (row.ConfigId is null)
            {
                row.ConfigId = row.Uid;
                await _db.SaveChangesAsync(ct);
            }
        }
        else
        {
            row.ConfigValue = value;
            await _db.SaveChangesAsync(ct);
        }

        await _audit.WriteAsync("Update", "Configuration", row.Uid.ToString(),
            $"POS item layout set to {value}", ct);
        TempData["Success"] = value == "Card"
            ? "Cash page will show category buttons and item cards."
            : "Cash page will show the product grid.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Printable product-code barcodes for testing the POS Barcode scanner.</summary>
    [HttpGet]
    public async Task<IActionResult> TestBarcodes(CancellationToken ct)
    {
        ViewData["Title"] = "Test Barcodes";
        var products = await _db.Products.AsNoTracking()
            .Where(x => x.IsActive)
            .OrderBy(x => x.ProductCode)
            .Select(x => new TestBarcodeItemViewModel
            {
                ProductCode = x.ProductCode,
                ProductName = x.ProductName,
                BarcodeValue = string.IsNullOrWhiteSpace(x.Barcode) ? x.ProductCode : x.Barcode!
            })
            .ToListAsync(ct);
        return View(products);
    }

    internal static bool IsCardLayout(string? value)
        => string.Equals(value, "Card", StringComparison.OrdinalIgnoreCase)
           || string.Equals(value, "Cards", StringComparison.OrdinalIgnoreCase);
}
