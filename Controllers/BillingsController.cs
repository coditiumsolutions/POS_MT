using System.Globalization;
using System.Security.Claims;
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

[Authorize]
public class BillingsController : Controller
{
    private const string MonthlySupplyRemarkPrefix = "Monthly Supply";
    private const string MonthlyEntryDatePrefix = "EntryDate:";

    private readonly POSDbContext _db;
    private readonly INavContextService _navContext;
    private readonly ICustomerAdvanceService _advance;
    private readonly IAuditService _audit;

    public BillingsController(
        POSDbContext db,
        INavContextService navContext,
        ICustomerAdvanceService advance,
        IAuditService audit)
    {
        _db = db;
        _navContext = navContext;
        _advance = advance;
        _audit = audit;
    }

    private void EnsureBillingsNav() => _navContext.SetArea("Billings");

    [HttpGet]
    public IActionResult Index() => RedirectToAction(nameof(GenerateBill));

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
    public async Task<IActionResult> GenerateBill(int? month, int? year, CancellationToken ct = default)
    {
        EnsureBillingsNav();
        ViewData["Title"] = "Monthly Bills";

        var now = DateTime.Now;
        var selectedMonth = month is >= 1 and <= 12 ? month.Value : now.Month;
        var selectedYear = year is >= 2020 and <= 2100 ? year.Value : now.Year;
        var monthStart = new DateTime(selectedYear, selectedMonth, 1);
        var monthEndExclusive = monthStart.AddMonths(1);

        var raw = await (
            from inv in _db.SalesInvoices.AsNoTracking()
            join c in _db.Customers.AsNoTracking() on inv.CustomerUid equals c.Uid
            where inv.CustomerUid != null
                  && inv.InvoiceStatus != "Cancelled"
                  && inv.InvoiceStatus != SalesReturnsController.ReturnStatus
                  && inv.InvoiceStatus != WastageController.WastageStatus
                  && inv.Remarks != null
                  && inv.Remarks.StartsWith(MonthlySupplyRemarkPrefix)
                  && inv.InvoiceDate >= monthStart
                  && inv.InvoiceDate < monthEndExclusive
                  && c.IsActive
                  && c.CustomerCode != "C001"
                  && !c.CustomerName.Contains("Walk-in")
                  && !c.CustomerName.Contains("Walk-In")
                  && !c.CustomerName.Contains("Walk In")
            select new
            {
                CustomerUid = c.Uid,
                c.CustomerCode,
                c.CustomerName,
                c.Area,
                inv.NetAmount,
                inv.PaidAmount,
                inv.BalanceAmount
            })
            .ToListAsync(ct);

        var rows = raw
            .GroupBy(x => new { x.CustomerUid, x.CustomerCode, x.CustomerName, x.Area })
            .Select(g => new GenerateBillRowViewModel
            {
                CustomerUid = g.Key.CustomerUid,
                CustomerCode = g.Key.CustomerCode,
                CustomerName = g.Key.CustomerName,
                Area = g.Key.Area,
                NetAmount = g.Sum(x => x.NetAmount),
                PaidAmount = g.Sum(x => x.PaidAmount),
                BalanceAmount = g.Sum(x => x.BalanceAmount)
            })
            .OrderBy(x => x.CustomerName)
            .ThenBy(x => x.CustomerCode)
            .ToList();

        return View(new GenerateBillPageViewModel
        {
            Month = selectedMonth,
            Year = selectedYear,
            Months = BuildMonthOptions(selectedMonth),
            Years = BuildYearOptions(selectedYear, now.Year),
            Rows = rows
        });
    }

    [HttpGet]
    public async Task<IActionResult> AdvanceAmount(CancellationToken ct = default)
    {
        EnsureBillingsNav();
        await _advance.EnsureSchemaAsync(ct);
        ViewData["Title"] = "Balance Amount";

        var rows = await _db.Customers.AsNoTracking()
            .Where(x => x.IsActive
                        && x.CustomerCode != "C001"
                        && !x.CustomerName.Contains("Walk-in")
                        && !x.CustomerName.Contains("Walk-In")
                        && !x.CustomerName.Contains("Walk In"))
            .OrderBy(x => x.CustomerName)
            .ThenBy(x => x.CustomerCode)
            .Select(x => new AdvanceAmountRowViewModel
            {
                Uid = x.Uid,
                CustomerCode = x.CustomerCode,
                CustomerName = x.CustomerName,
                Area = x.Area,
                MobileNo = x.MobileNo,
                AdvanceBalance = x.AdvanceBalance,
                ArrearsBalance = x.ArrearsBalance
            })
            .ToListAsync(ct);

        return View(new AdvanceAmountPageViewModel
        {
            Rows = rows,
            TotalAdvance = rows.Sum(x => x.AdvanceBalance),
            TotalArrears = rows.Sum(x => x.ArrearsBalance)
        });
    }

    [HttpGet]
    public async Task<IActionResult> Collections(int? month, int? year, string? searchCustomer, CancellationToken ct = default)
    {
        EnsureBillingsNav();
        ViewData["Title"] = "Collections";
        return View(await BuildCollectionsPageAsync(month, year, searchCustomer, ct));
    }

    [HttpGet]
    public async Task<IActionResult> PrintCollections(int? month, int? year, string? searchCustomer, CancellationToken ct = default)
    {
        EnsureBillingsNav();
        ViewData["Title"] = "Collections Report";
        return View(await BuildCollectionsPageAsync(month, year, searchCustomer, ct));
    }

    [HttpGet]
    public async Task<IActionResult> RecoverableAmount(int? month, int? year, CancellationToken ct = default)
    {
        EnsureBillingsNav();
        ViewData["Title"] = "Invoices";

        var now = DateTime.Now;
        var selectedMonth = month is >= 1 and <= 12 ? month.Value : now.Month;
        var selectedYear = year is >= 2020 and <= 2100 ? year.Value : now.Year;
        var monthStart = new DateTime(selectedYear, selectedMonth, 1);
        var monthEndExclusive = monthStart.AddMonths(1);

        var customers = await _db.Customers.AsNoTracking()
            .Where(c => c.IsActive
                        && c.CustomerCode != "C001"
                        && !c.CustomerName.Contains("Walk-in")
                        && !c.CustomerName.Contains("Walk-In")
                        && !c.CustomerName.Contains("Walk In"))
            .Select(c => new
            {
                c.Uid,
                c.CustomerCode,
                c.CustomerName,
                c.Area,
                c.MobileNo
            })
            .OrderBy(c => c.CustomerName)
            .ThenBy(c => c.CustomerCode)
            .ToListAsync(ct);

        var invoiceAgg = await _db.SalesInvoices.AsNoTracking()
            .Where(inv => inv.CustomerUid != null
                          && inv.InvoiceStatus != "Cancelled"
                          && inv.InvoiceStatus != SalesReturnsController.ReturnStatus
                          && inv.InvoiceStatus != WastageController.WastageStatus
                          && inv.InvoiceDate >= monthStart
                          && inv.InvoiceDate < monthEndExclusive)
            .GroupBy(inv => inv.CustomerUid!.Value)
            .Select(g => new
            {
                CustomerUid = g.Key,
                InvoiceCount = g.Count(),
                NetAmount = g.Sum(x => x.NetAmount),
                PaidAmount = g.Sum(x => x.PaidAmount),
                RecoverableAmount = g.Sum(x => x.BalanceAmount)
            })
            .ToListAsync(ct);

        var aggByCustomer = invoiceAgg.ToDictionary(x => x.CustomerUid);

        var rows = customers.Select(c =>
        {
            aggByCustomer.TryGetValue(c.Uid, out var agg);
            return new RecoverableAmountRowViewModel
            {
                CustomerUid = c.Uid,
                CustomerCode = c.CustomerCode,
                CustomerName = c.CustomerName,
                Area = c.Area,
                MobileNo = c.MobileNo,
                InvoiceCount = agg?.InvoiceCount ?? 0,
                NetAmount = agg?.NetAmount ?? 0m,
                PaidAmount = agg?.PaidAmount ?? 0m,
                RecoverableAmount = agg?.RecoverableAmount ?? 0m
            };
        }).ToList();

        return View(new RecoverableAmountPageViewModel
        {
            Month = selectedMonth,
            Year = selectedYear,
            Months = BuildMonthOptions(selectedMonth),
            Years = BuildYearOptions(selectedYear, now.Year),
            Rows = rows,
            TotalRecoverable = rows.Sum(x => x.RecoverableAmount),
            TotalNet = rows.Sum(x => x.NetAmount),
            TotalPaid = rows.Sum(x => x.PaidAmount)
        });
    }

    [HttpGet]
    public async Task<IActionResult> CustomerInvoices(int customerUid, int? month, int? year, CancellationToken ct = default)
    {
        EnsureBillingsNav();

        if (customerUid <= 0)
            return BadRequest("Customer is required.");

        var customer = await _db.Customers.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Uid == customerUid && x.IsActive, ct);
        if (customer is null)
            return NotFound();

        var now = DateTime.Now;
        var selectedMonth = month is >= 1 and <= 12 ? month.Value : now.Month;
        var selectedYear = year is >= 2020 and <= 2100 ? year.Value : now.Year;
        var monthStart = new DateTime(selectedYear, selectedMonth, 1);
        var monthEndExclusive = monthStart.AddMonths(1);

        ViewData["Title"] = $"Invoices — {customer.CustomerName}";

        var invoices = await _db.SalesInvoices.AsNoTracking()
            .Where(inv => inv.CustomerUid == customerUid
                          && inv.InvoiceStatus != "Cancelled"
                          && inv.InvoiceStatus != SalesReturnsController.ReturnStatus
                          && inv.InvoiceStatus != WastageController.WastageStatus
                          && inv.InvoiceDate >= monthStart
                          && inv.InvoiceDate < monthEndExclusive)
            .OrderByDescending(inv => inv.InvoiceDate)
            .ThenByDescending(inv => inv.Uid)
            .Select(inv => new CustomerInvoiceRowViewModel
            {
                Uid = inv.Uid,
                InvoiceNo = inv.InvoiceNo,
                InvoiceDate = inv.InvoiceDate,
                InvoiceStatus = inv.InvoiceStatus,
                PaymentStatus = inv.PaymentStatus,
                NetAmount = inv.NetAmount,
                PaidAmount = inv.PaidAmount,
                BalanceAmount = inv.BalanceAmount,
                Remarks = inv.Remarks
            })
            .ToListAsync(ct);

        var invoiceIds = invoices.Select(x => x.Uid).ToList();
        if (invoiceIds.Count > 0)
        {
            var detailRows = await _db.SalesInvoiceDetails.AsNoTracking()
                .Where(d => invoiceIds.Contains(d.SalesInvoiceUid))
                .OrderBy(d => d.Uid)
                .Select(d => new
                {
                    d.Uid,
                    d.SalesInvoiceUid,
                    d.ProductCode,
                    d.ProductName,
                    d.Quantity,
                    d.UnitPrice,
                    d.DeliveryCharges,
                    d.LineTotal,
                    d.Remarks
                })
                .ToListAsync(ct);

            var linesByInvoice = detailRows
                .GroupBy(d => d.SalesInvoiceUid)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(d => new CustomerInvoiceDetailLineViewModel
                    {
                        Uid = d.Uid,
                        ProductCode = d.ProductCode ?? string.Empty,
                        ProductName = string.IsNullOrWhiteSpace(d.ProductName) ? (d.ProductCode ?? "Item") : d.ProductName!,
                        Quantity = d.Quantity,
                        UnitPrice = d.UnitPrice,
                        DeliveryCharges = d.DeliveryCharges,
                        LineTotal = d.LineTotal + Math.Max(0, d.DeliveryCharges),
                        EntryDate = TryParseEntryDateLabel(d.Remarks)
                    }).ToList());

            foreach (var inv in invoices)
            {
                if (linesByInvoice.TryGetValue(inv.Uid, out var lines))
                    inv.Lines = lines;
            }
        }

        return View(new CustomerInvoicesPageViewModel
        {
            CustomerUid = customer.Uid,
            CustomerCode = customer.CustomerCode,
            CustomerName = customer.CustomerName,
            Area = customer.Area,
            MobileNo = customer.MobileNo,
            Month = selectedMonth,
            Year = selectedYear,
            Months = BuildMonthOptions(selectedMonth),
            Years = BuildYearOptions(selectedYear, now.Year),
            Invoices = invoices,
            TotalNet = invoices.Sum(x => x.NetAmount),
            TotalPaid = invoices.Sum(x => x.PaidAmount),
            TotalBalance = invoices.Sum(x => x.BalanceAmount)
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteCustomerInvoiceLine(
        int id,
        int customerUid,
        int month,
        int year,
        CancellationToken ct = default)
    {
        EnsureBillingsNav();

        if (id <= 0 || customerUid <= 0 || month is < 1 or > 12 || year is < 2020 or > 2100)
            return BadRequest("Detail line, customer, month, and year are required.");

        var detail = await _db.SalesInvoiceDetails.FirstOrDefaultAsync(x => x.Uid == id, ct);
        if (detail is null)
        {
            TempData["Error"] = "Invoice line was not found.";
            return RedirectToAction(nameof(CustomerInvoices), new { customerUid, month, year });
        }

        var invoice = await _db.SalesInvoices.FirstOrDefaultAsync(x => x.Uid == detail.SalesInvoiceUid, ct);
        if (invoice is null || invoice.CustomerUid != customerUid)
        {
            TempData["Error"] = "Invoice was not found for this customer.";
            return RedirectToAction(nameof(CustomerInvoices), new { customerUid, month, year });
        }

        var productLabel = detail.ProductName ?? detail.ProductCode ?? detail.Uid.ToString();
        var invoiceUid = detail.SalesInvoiceUid;

        _db.SalesInvoiceDetails.Remove(detail);
        await _db.SaveChangesAsync(ct);

        var remaining = await _db.SalesInvoiceDetails
            .Where(x => x.SalesInvoiceUid == invoiceUid)
            .Select(x => new { x.LineTotal, x.DeliveryCharges })
            .ToListAsync(ct);

        var subTotal = remaining.Sum(x => x.LineTotal);
        var otherCharges = remaining.Sum(x => Math.Max(0, x.DeliveryCharges));
        invoice.SubTotal = subTotal;
        invoice.OtherCharges = otherCharges;
        invoice.DiscountAmount = 0;
        invoice.TaxAmount = 0;
        invoice.NetAmount = subTotal + otherCharges;
        invoice.BalanceAmount = Math.Max(0, invoice.NetAmount - invoice.PaidAmount);
        if (invoice.NetAmount <= 0)
        {
            invoice.PaymentStatus = "Unpaid";
            invoice.PaidAmount = 0;
            invoice.BalanceAmount = 0;
        }
        else if (invoice.PaidAmount <= 0)
        {
            invoice.PaymentStatus = "Unpaid";
        }
        else if (invoice.PaidAmount >= invoice.NetAmount)
        {
            invoice.PaymentStatus = "Paid";
            invoice.BalanceAmount = 0;
        }
        else
        {
            invoice.PaymentStatus = "Partial";
        }

        invoice.UpdatedDate = DateTime.Now;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(
            "Delete",
            "SalesInvoiceDetails",
            id.ToString(),
            $"Deleted invoice line '{productLabel}' from invoice {invoice.InvoiceNo} (customer {customerUid}).",
            ct);

        TempData["Success"] = "Invoice line deleted.";
        return RedirectToAction(nameof(CustomerInvoices), new { customerUid, month, year });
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
                    d.Quantity,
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
                    d.Quantity,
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
                Quantity = g.Sum(x => x.Quantity),
                Amount = g.Sum(x => x.LineTotal + Math.Max(0, x.DeliveryCharges)),
                IsCredit = false
            })
            .Where(x => x.Amount != 0)
            .ToList();

        var productsTotal = productLines.Sum(x => x.Amount);

        var arrears = await _advance.GetArrearsBalanceAsync(customerUid, ct);
        if (arrears < 0) arrears = 0;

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
            PhoneNo = customer.PhoneNo,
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

    [HttpGet]
    public async Task<IActionResult> CollectPayment(
        int? customerUid,
        int? month,
        int? year,
        CancellationToken ct = default)
    {
        EnsureBillingsNav();
        await _advance.EnsureSchemaAsync(ct);

        var now = DateTime.Now;
        var selectedMonth = month is >= 1 and <= 12 ? month.Value : now.Month;
        var selectedYear = year is >= 2020 and <= 2100 ? year.Value : now.Year;

        if (customerUid is null or <= 0)
        {
            ViewData["Title"] = "Collect Payment";
            return View("CollectPaymentSelect", new CollectPaymentSelectViewModel
            {
                Month = selectedMonth,
                Year = selectedYear,
                Months = BuildMonthOptions(selectedMonth),
                Years = BuildYearOptions(selectedYear, now.Year),
                Customers = await LoadMonthlyCustomersAsync(null, ct)
            });
        }

        var model = await BuildCollectPaymentFormAsync(customerUid.Value, selectedMonth, selectedYear, ct);
        if (model is null)
            return NotFound();

        ViewData["Title"] = "Collect Payment";
        return View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CollectPayment(CollectPaymentFormViewModel model, CancellationToken ct = default)
    {
        EnsureBillingsNav();
        await _advance.EnsureSchemaAsync(ct);

        if (model.CustomerUid <= 0 || model.Month is < 1 or > 12 || model.Year is < 2020 or > 2100)
            return BadRequest("Customer, month, and year are required.");

        if (!ModelState.IsValid)
        {
            var invalid = await BuildCollectPaymentFormAsync(model.CustomerUid, model.Month, model.Year, ct);
            if (invalid is null) return NotFound();
            invalid.PaymentDate = model.PaymentDate;
            invalid.Amount = model.Amount;
            invalid.PaymentMethodUid = model.PaymentMethodUid;
            invalid.ReferenceNo = model.ReferenceNo;
            invalid.Remarks = model.Remarks;
            ViewData["Title"] = "Collect Payment";
            return View(invalid);
        }

        var customer = await _db.Customers.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Uid == model.CustomerUid && x.IsActive, ct);
        if (customer is null)
            return NotFound();

        int? userUid = null;
        if (int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var parsedUserId))
            userUid = parsedUserId;

        var monthStart = new DateTime(model.Year, model.Month, 1);
        var monthEndExclusive = monthStart.AddMonths(1);
        var monthLabel = monthStart.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
        var remarksBase = string.IsNullOrWhiteSpace(model.Remarks)
            ? $"Monthly bill payment ({monthLabel})"
            : model.Remarks.Trim();
        if (remarksBase.Length > 500)
            remarksBase = remarksBase[..500];

        var unpaidInvoices = await _db.SalesInvoices
            .Where(x => x.CustomerUid == model.CustomerUid
                        && x.InvoiceStatus != "Cancelled"
                        && x.InvoiceStatus != SalesReturnsController.ReturnStatus
                        && x.InvoiceStatus != WastageController.WastageStatus
                        && x.Remarks != null
                        && x.Remarks.StartsWith(MonthlySupplyRemarkPrefix)
                        && x.InvoiceDate >= monthStart
                        && x.InvoiceDate < monthEndExclusive
                        && x.BalanceAmount > 0)
            .OrderBy(x => x.InvoiceDate)
            .ThenBy(x => x.Uid)
            .ToListAsync(ct);

        var remaining = decimal.Round(model.Amount, 2);
        if (remaining <= 0)
        {
            ModelState.AddModelError(nameof(model.Amount), "Amount must be greater than zero.");
            var retry = await BuildCollectPaymentFormAsync(model.CustomerUid, model.Month, model.Year, ct);
            if (retry is null) return NotFound();
            retry.PaymentDate = model.PaymentDate;
            retry.Amount = model.Amount;
            retry.PaymentMethodUid = model.PaymentMethodUid;
            retry.ReferenceNo = model.ReferenceNo;
            retry.Remarks = model.Remarks;
            ViewData["Title"] = "Collect Payment";
            return View(retry);
        }

        var paymentDate = model.PaymentDate == default ? DateTime.Now : model.PaymentDate;
        var createdCount = 0;
        var appliedTotal = 0m;
        var advanceTotal = 0m;

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            foreach (var invoice in unpaidInvoices)
            {
                if (remaining <= 0)
                    break;

                var due = Math.Max(0, invoice.BalanceAmount);
                if (due <= 0)
                    continue;

                var chunk = Math.Min(remaining, due);
                var payment = new CustomerPayment
                {
                    PaymentNo = await NextMonthlyPaymentNoAsync(ct),
                    PaymentDate = paymentDate,
                    CustomerUid = model.CustomerUid,
                    SalesInvoiceUid = invoice.Uid,
                    PaymentMethodUid = model.PaymentMethodUid,
                    Amount = chunk,
                    ReferenceNo = string.IsNullOrWhiteSpace(model.ReferenceNo) ? null : model.ReferenceNo.Trim(),
                    UserUid = userUid,
                    Remarks = remarksBase,
                    BillingYear = model.Year,
                    BillingMonth = model.Month,
                    CreatedDate = DateTime.Now
                };

                _db.CustomerPayments.Add(payment);
                await _advance.ApplyNewPaymentAsync(payment, ct);
                remaining = decimal.Round(remaining - chunk, 2);
                appliedTotal += payment.AppliedToInvoiceAmount;
                advanceTotal += payment.Amount - payment.AppliedToInvoiceAmount;
                createdCount++;
            }

            if (remaining > 0)
            {
                var advancePayment = new CustomerPayment
                {
                    PaymentNo = await NextMonthlyPaymentNoAsync(ct),
                    PaymentDate = paymentDate,
                    CustomerUid = model.CustomerUid,
                    SalesInvoiceUid = null,
                    PaymentMethodUid = model.PaymentMethodUid,
                    Amount = remaining,
                    ReferenceNo = string.IsNullOrWhiteSpace(model.ReferenceNo) ? null : model.ReferenceNo.Trim(),
                    UserUid = userUid,
                    Remarks = remarksBase,
                    BillingYear = model.Year,
                    BillingMonth = model.Month,
                    CreatedDate = DateTime.Now
                };

                _db.CustomerPayments.Add(advancePayment);
                await _advance.ApplyNewPaymentAsync(advancePayment, ct);
                await _advance.AutoApplyAdvanceFifoAsync(model.CustomerUid, userUid, terminalUid: null, ct);
                advanceTotal += advancePayment.Amount - advancePayment.AppliedToInvoiceAmount;
                createdCount++;
            }

            await _db.SaveChangesAsync(ct);
            await _audit.WriteAsync(
                "Payment",
                "CustomerPayments",
                model.CustomerUid.ToString(),
                $"Monthly bill payment {monthLabel} for {customer.CustomerCode}: {model.Amount:N2} " +
                $"(applied {appliedTotal:N2}, advance {advanceTotal:N2}, entries {createdCount})",
                ct);
            await tx.CommitAsync(ct);
        }
        catch (InvalidOperationException ex)
        {
            await tx.RollbackAsync(ct);
            ModelState.AddModelError(string.Empty, ex.Message);
            var failed = await BuildCollectPaymentFormAsync(model.CustomerUid, model.Month, model.Year, ct);
            if (failed is null) return NotFound();
            failed.PaymentDate = model.PaymentDate;
            failed.Amount = model.Amount;
            failed.PaymentMethodUid = model.PaymentMethodUid;
            failed.ReferenceNo = model.ReferenceNo;
            failed.Remarks = model.Remarks;
            ViewData["Title"] = "Collect Payment";
            return View(failed);
        }

        var balance = await _advance.GetAdvanceBalanceAsync(model.CustomerUid, ct);
        TempData["Success"] = createdCount > 1
            ? $"Payment recorded in {createdCount} entries. Applied {appliedTotal:N2} to monthly invoices; customer advance credit {balance:N2}."
            : appliedTotal > 0 && advanceTotal > 0
                ? $"Payment saved. Applied {appliedTotal:N2} to bill; advance credit now {balance:N2}."
                : appliedTotal > 0
                    ? $"Payment of {appliedTotal:N2} applied to monthly bill."
                    : $"Payment saved as advance. Customer advance credit: {balance:N2}.";

        return RedirectToAction(nameof(CollectPayment), new
        {
            customerUid = model.CustomerUid,
            month = model.Month,
            year = model.Year
        });
    }

    private async Task<CollectionsPageViewModel> BuildCollectionsPageAsync(
        int? month,
        int? year,
        string? searchCustomer,
        CancellationToken ct)
    {
        var now = DateTime.Now;
        var selectedMonth = month is >= 1 and <= 12 ? month.Value : now.Month;
        var selectedYear = year is >= 2020 and <= 2100 ? year.Value : now.Year;
        var monthStart = new DateTime(selectedYear, selectedMonth, 1);
        var monthEndExclusive = monthStart.AddMonths(1);
        var search = string.IsNullOrWhiteSpace(searchCustomer) ? null : searchCustomer.Trim();

        var raw = await (
            from inv in _db.SalesInvoices.AsNoTracking()
            join c in _db.Customers.AsNoTracking() on inv.CustomerUid equals c.Uid
            where inv.CustomerUid != null
                  && inv.InvoiceStatus != "Cancelled"
                  && inv.InvoiceStatus != SalesReturnsController.ReturnStatus
                  && inv.InvoiceStatus != WastageController.WastageStatus
                  && inv.Remarks != null
                  && inv.Remarks.StartsWith(MonthlySupplyRemarkPrefix)
                  && inv.InvoiceDate >= monthStart
                  && inv.InvoiceDate < monthEndExclusive
                  && c.IsActive
                  && c.CustomerCode != "C001"
                  && !c.CustomerName.Contains("Walk-in")
                  && !c.CustomerName.Contains("Walk-In")
                  && !c.CustomerName.Contains("Walk In")
            select new
            {
                CustomerUid = c.Uid,
                c.CustomerCode,
                c.CustomerName,
                c.Area,
                c.MobileNo,
                inv.NetAmount,
                inv.PaidAmount,
                inv.BalanceAmount
            })
            .ToListAsync(ct);

        var rows = raw
            .GroupBy(x => new { x.CustomerUid, x.CustomerCode, x.CustomerName, x.Area, x.MobileNo })
            .Select(g => new CollectionsRowViewModel
            {
                CustomerUid = g.Key.CustomerUid,
                CustomerName = g.Key.CustomerName,
                Area = g.Key.Area,
                MobileNo = g.Key.MobileNo,
                TotalDue = g.Sum(x => x.NetAmount),
                TotalPaid = g.Sum(x => x.PaidAmount),
                Balance = g.Sum(x => x.BalanceAmount)
            })
            .OrderBy(x => x.CustomerName)
            .ToList();

        if (search is not null)
        {
            rows = rows
                .Where(x =>
                    x.CustomerName.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || (!string.IsNullOrWhiteSpace(x.Area) && x.Area.Contains(search, StringComparison.OrdinalIgnoreCase))
                    || (!string.IsNullOrWhiteSpace(x.MobileNo) && x.MobileNo.Contains(search, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }

        return new CollectionsPageViewModel
        {
            Month = selectedMonth,
            Year = selectedYear,
            SearchCustomer = search,
            Months = BuildMonthOptions(selectedMonth),
            Years = BuildYearOptions(selectedYear, now.Year),
            Rows = rows,
            TotalDue = rows.Sum(x => x.TotalDue),
            TotalPaid = rows.Sum(x => x.TotalPaid),
            TotalBalance = rows.Sum(x => x.Balance)
        };
    }

    private async Task<CollectPaymentFormViewModel?> BuildCollectPaymentFormAsync(
        int customerUid,
        int month,
        int year,
        CancellationToken ct)
    {
        var customer = await _db.Customers.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Uid == customerUid && x.IsActive, ct);
        if (customer is null)
            return null;

        var monthStart = new DateTime(year, month, 1);
        var monthEndExclusive = monthStart.AddMonths(1);

        var invoiceTotals = await _db.SalesInvoices.AsNoTracking()
            .Where(x => x.CustomerUid == customerUid
                        && x.InvoiceStatus != "Cancelled"
                        && x.InvoiceStatus != SalesReturnsController.ReturnStatus
                        && x.InvoiceStatus != WastageController.WastageStatus
                        && x.Remarks != null
                        && x.Remarks.StartsWith(MonthlySupplyRemarkPrefix)
                        && x.InvoiceDate >= monthStart
                        && x.InvoiceDate < monthEndExclusive)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Count = g.Count(),
                Net = g.Sum(x => x.NetAmount),
                Paid = g.Sum(x => x.PaidAmount),
                Balance = g.Sum(x => x.BalanceAmount)
            })
            .FirstOrDefaultAsync(ct);

        var payments = await (
            from p in _db.CustomerPayments.AsNoTracking()
            join inv in _db.SalesInvoices.AsNoTracking() on p.SalesInvoiceUid equals inv.Uid into invJoin
            from inv in invJoin.DefaultIfEmpty()
            join pm in _db.PaymentMethods.AsNoTracking() on p.PaymentMethodUid equals pm.Uid into pmJoin
            from pm in pmJoin.DefaultIfEmpty()
            where p.CustomerUid == customerUid
                  && p.BillingYear == year
                  && p.BillingMonth == month
            orderby p.PaymentDate descending, p.Uid descending
            select new MonthlyBillPaymentRowViewModel
            {
                Uid = p.Uid,
                PaymentNo = p.PaymentNo,
                PaymentDate = p.PaymentDate,
                Amount = p.Amount,
                AppliedToInvoiceAmount = p.AppliedToInvoiceAmount,
                PaymentMethod = pm != null ? pm.PaymentName : null,
                ReferenceNo = p.ReferenceNo,
                Remarks = p.Remarks,
                InvoiceNo = inv != null ? inv.InvoiceNo : null
            }).ToListAsync(ct);

        var paymentMethods = await _db.PaymentMethods.AsNoTracking()
            .Where(x => x.IsActive)
            .OrderBy(x => x.PaymentName)
            .Select(x => new SelectListItem(x.PaymentName, x.Uid.ToString(CultureInfo.InvariantCulture)))
            .ToListAsync(ct);

        var arrears = await _advance.GetArrearsBalanceAsync(customerUid, ct);
        if (arrears < 0) arrears = 0;

        var advance = await _advance.GetAdvanceBalanceAsync(customerUid, ct);
        if (advance < 0) advance = 0;

        var netBill = invoiceTotals?.Net ?? 0m;
        var paid = invoiceTotals?.Paid ?? 0m;
        // Balance Due = Net Bill + Arrears - Advance - Paid
        var balanceDue = Math.Max(0, netBill + arrears - advance - paid);

        return new CollectPaymentFormViewModel
        {
            CustomerUid = customer.Uid,
            Month = month,
            Year = year,
            CustomerCode = customer.CustomerCode,
            CustomerName = customer.CustomerName,
            Area = customer.Area,
            MonthLabel = monthStart.ToString("MMMM yyyy", CultureInfo.InvariantCulture),
            BillNetAmount = netBill,
            BillPaidAmount = paid,
            BillBalanceAmount = balanceDue,
            ArrearsAmount = arrears,
            CustomerAdvanceBalance = advance,
            InvoiceCount = invoiceTotals?.Count ?? 0,
            PaymentDate = DateTime.Now,
            Amount = balanceDue > 0 ? balanceDue : 0m,
            PaymentMethods = paymentMethods,
            Months = BuildMonthOptions(month),
            Years = BuildYearOptions(year, DateTime.Now.Year),
            Payments = payments
        };
    }

    private async Task<string> NextMonthlyPaymentNoAsync(CancellationToken ct)
    {
        var paymentNo = $"MBP-{DateTime.Now:yyyyMMddHHmmssfff}";
        while (await _db.CustomerPayments.AnyAsync(x => x.PaymentNo == paymentNo, ct))
            paymentNo = $"MBP-{DateTime.Now:yyyyMMddHHmmssfff}-{Random.Shared.Next(10, 99)}";
        return paymentNo;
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

    private static string? TryParseEntryDateLabel(string? remarks)
    {
        if (string.IsNullOrWhiteSpace(remarks) || !remarks.StartsWith(MonthlyEntryDatePrefix, StringComparison.OrdinalIgnoreCase))
            return null;
        var raw = remarks[MonthlyEntryDatePrefix.Length..].Trim();
        if (raw.Length >= 10 && DateTime.TryParseExact(raw[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            return day.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture);
        return null;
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
