using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using POS_MT.Data;
using POS_MT.Interfaces;
using POS_MT.Services;
using POS_MT.ViewModels;

namespace POS_MT.Controllers;

[Authorize]
public class BillingsController : Controller
{
    private const string MonthlySupplyRemarkPrefix = "Monthly Supply";
    private const string MonthlyEntryDatePrefix = "EntryDate:";

    private readonly POSDbContext _db;
    private readonly INavContextService _navContext;
    private readonly ICustomerAdvanceService _advance;

    public BillingsController(POSDbContext db, INavContextService navContext, ICustomerAdvanceService advance)
    {
        _db = db;
        _navContext = navContext;
        _advance = advance;
    }

    private void EnsureBillingsNav() => _navContext.SetArea("Billings");

    [HttpGet]
    public IActionResult Index() => RedirectToAction(nameof(BillSummary));

    [HttpGet]
    public async Task<IActionResult> BillSummary(int? month, int? year, int? customerUid, CancellationToken ct = default)
    {
        EnsureBillingsNav();
        ViewData["Title"] = "Bill Summary";

        var now = DateTime.Now;
        var selectedMonth = month is >= 1 and <= 12 ? month.Value : now.Month;
        var selectedYear = year is >= 2020 and <= 2100 ? year.Value : now.Year;

        return View(new BillSummaryViewModel
        {
            Month = selectedMonth,
            Year = selectedYear,
            SelectedCustomerUid = customerUid is > 0 ? customerUid : null,
            Months = BuildMonthOptions(selectedMonth),
            Years = BuildYearOptions(selectedYear, now.Year),
            Customers = await LoadMonthlyCustomersAsync(customerUid is > 0 ? customerUid.Value : null, ct)
        });
    }

    [HttpGet]
    public async Task<IActionResult> PrintBill(int customerUid, int month, int year, CancellationToken ct = default)
    {
        EnsureBillingsNav();

        if (customerUid <= 0 || month is < 1 or > 12 || year is < 2020 or > 2100)
            return BadRequest("Customer, month, and year are required.");

        var customer = await _db.Customers.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Uid == customerUid && x.IsActive, ct);
        if (customer is null)
            return NotFound();

        var monthStart = new DateTime(year, month, 1);
        var monthEndExclusive = monthStart.AddMonths(1);
        var entryDateKeys = BuildEntryDateRemarkKeys(monthStart, monthEndExclusive.AddDays(-1));

        var invoices = await _db.SalesInvoices.AsNoTracking()
            .Where(x => x.CustomerUid == customerUid
                        && x.InvoiceStatus != "Cancelled"
                        && x.InvoiceStatus != SalesReturnsController.ReturnStatus
                        && x.InvoiceStatus != WastageController.WastageStatus
                        && x.Remarks != null
                        && x.Remarks.StartsWith(MonthlySupplyRemarkPrefix)
                        && x.InvoiceDate >= monthStart
                        && x.InvoiceDate < monthEndExclusive)
            .Select(x => new { x.Uid })
            .ToListAsync(ct);

        var invoiceIds = invoices.Select(x => x.Uid).ToList();
        var details = invoiceIds.Count == 0
            ? []
            : await _db.SalesInvoiceDetails.AsNoTracking()
                .Where(d => invoiceIds.Contains(d.SalesInvoiceUid)
                            && d.Remarks != null
                            && entryDateKeys.Contains(d.Remarks))
                .Select(d => new
                {
                    d.ProductName,
                    d.ProductCode,
                    d.LineTotal,
                    d.DeliveryCharges
                })
                .ToListAsync(ct);

        // Fallback: if EntryDate keys miss (older data), use all lines on the month invoice.
        if (details.Count == 0 && invoiceIds.Count > 0)
        {
            details = await _db.SalesInvoiceDetails.AsNoTracking()
                .Where(d => invoiceIds.Contains(d.SalesInvoiceUid))
                .Select(d => new
                {
                    d.ProductName,
                    d.ProductCode,
                    d.LineTotal,
                    d.DeliveryCharges
                })
                .ToListAsync(ct);
        }

        var productLines = details
            .GroupBy(d =>
            {
                var name = string.IsNullOrWhiteSpace(d.ProductName) ? d.ProductCode : d.ProductName;
                return string.IsNullOrWhiteSpace(name) ? "Item" : name.Trim();
            })
            .OrderBy(g => g.Key)
            .Select(g => new PrintBillLineViewModel
            {
                Label = g.Key,
                Amount = g.Sum(x => x.LineTotal + Math.Max(0, x.DeliveryCharges)),
                IsCredit = false
            })
            .Where(x => x.Amount != 0)
            .ToList();

        var productsTotal = productLines.Sum(x => x.Amount);

        var arrears = await _db.SalesInvoices.AsNoTracking()
            .Where(x => x.CustomerUid == customerUid
                        && x.InvoiceStatus != "Cancelled"
                        && x.InvoiceStatus != SalesReturnsController.ReturnStatus
                        && x.InvoiceStatus != WastageController.WastageStatus
                        && x.BalanceAmount > 0
                        && (
                            (x.Remarks != null
                             && x.Remarks.StartsWith(CustomerClassification.OpeningBalanceRemarkPrefix))
                            || x.InvoiceDate < monthStart
                        ))
            .SumAsync(x => (decimal?)x.BalanceAmount, ct) ?? 0m;

        var advance = await _advance.GetAdvanceBalanceAsync(customerUid, ct);
        if (advance < 0) advance = 0;

        var totalBill = productsTotal - advance + arrears;

        return View(new PrintBillViewModel
        {
            CustomerUid = customer.Uid,
            CustomerCode = customer.CustomerCode,
            CustomerName = customer.CustomerName,
            Area = customer.Area,
            MobileNo = customer.MobileNo,
            Month = month,
            Year = year,
            MonthLabel = monthStart.ToString("MMMM yyyy", CultureInfo.InvariantCulture),
            ProductLines = productLines,
            ProductsTotal = productsTotal,
            AdvanceAmount = advance,
            ArrearsAmount = arrears,
            TotalBill = totalBill
        });
    }

    private async Task<List<BillSummaryCustomerRowViewModel>> LoadMonthlyCustomersAsync(
        int? selectedUid,
        CancellationToken ct)
    {
        var monthlyCustomerIds = await _db.CustomerMonthlySupplies.AsNoTracking()
            .Where(x => x.CustomerUid != null)
            .Select(x => x.CustomerUid!.Value)
            .Distinct()
            .ToListAsync(ct);

        var customersQuery = _db.Customers.AsNoTracking()
            .Where(x => x.IsActive
                        && x.CustomerCode != "C001"
                        && !x.CustomerName.Contains("Walk-in")
                        && !x.CustomerName.Contains("Walk-In")
                        && !x.CustomerName.Contains("Walk In"));

        if (monthlyCustomerIds.Count > 0)
            customersQuery = customersQuery.Where(x => monthlyCustomerIds.Contains(x.Uid));

        var customers = await customersQuery
            .OrderBy(x => x.CustomerName)
            .Select(x => new BillSummaryCustomerRowViewModel
            {
                Uid = x.Uid,
                CustomerCode = x.CustomerCode,
                CustomerName = x.CustomerName,
                Area = x.Area,
                MobileNo = x.MobileNo,
                Selected = selectedUid.HasValue && x.Uid == selectedUid.Value
            })
            .ToListAsync(ct);

        return customers;
    }

    private static List<string> BuildEntryDateRemarkKeys(DateTime startDate, DateTime toInclusive)
    {
        var keys = new List<string>();
        for (var day = startDate.Date; day <= toInclusive.Date; day = day.AddDays(1))
            keys.Add($"{MonthlyEntryDatePrefix}{day:yyyy-MM-dd}");
        return keys;
    }

    private static List<SelectListItem> BuildMonthOptions(int selectedMonth) =>
        Enumerable.Range(1, 12)
            .Select(m => new SelectListItem(
                CultureInfo.CurrentCulture.DateTimeFormat.GetMonthName(m),
                m.ToString(CultureInfo.InvariantCulture),
                m == selectedMonth))
            .ToList();

    private static List<SelectListItem> BuildYearOptions(int selectedYear, int currentYear)
    {
        var years = Enumerable.Range(Math.Min(2024, currentYear - 1), 5)
            .Distinct()
            .OrderBy(y => y)
            .ToList();
        if (!years.Contains(selectedYear))
            years.Add(selectedYear);
        years.Sort();
        return years
            .Select(y => new SelectListItem(
                y.ToString(CultureInfo.InvariantCulture),
                y.ToString(CultureInfo.InvariantCulture),
                y == selectedYear))
            .ToList();
    }
}
