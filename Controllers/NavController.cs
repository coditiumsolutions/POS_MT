using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using POS_MT.Interfaces;
using POS_MT.Services;

namespace POS_MT.Controllers;

[Authorize]
public class NavController : Controller
{
    private readonly INavContextService _navContext;

    public NavController(INavContextService navContext)
    {
        _navContext = navContext;
    }

    [HttpGet]
    public IActionResult Select(string key)
    {
        var area = NavigationCatalog.FindArea(key);
        if (area is null)
        {
            _navContext.Clear();
            return RedirectToAction("Index", "Dashboard");
        }

        _navContext.SetArea(area.Key);

        if (string.Equals(area.Key, "POS", StringComparison.OrdinalIgnoreCase))
        {
            return RedirectToAction("Index", "POS");
        }

        if (string.Equals(area.Key, "Customers", StringComparison.OrdinalIgnoreCase))
        {
            return RedirectToAction("Index", "Customers");
        }

        if (string.Equals(area.Key, "Employees", StringComparison.OrdinalIgnoreCase))
        {
            return RedirectToAction("Index", "Employees");
        }

        if (string.Equals(area.Key, "Adjustments", StringComparison.OrdinalIgnoreCase))
        {
            return RedirectToAction("Index", "SalesReturns");
        }

        if (string.Equals(area.Key, "Billings", StringComparison.OrdinalIgnoreCase))
        {
            return RedirectToAction("GenerateBill", "Billings");
        }

        if (string.Equals(area.Key, "SalesInvoice", StringComparison.OrdinalIgnoreCase)
            || string.Equals(area.Key, "Invoices", StringComparison.OrdinalIgnoreCase))
        {
            return RedirectToAction("Index", "SalesInvoices");
        }

        if (string.Equals(area.Key, "Inventories", StringComparison.OrdinalIgnoreCase))
        {
            return RedirectToAction("Index", "Inventories");
        }

        if (string.Equals(area.Key, "AllModules", StringComparison.OrdinalIgnoreCase))
        {
            return RedirectToAction("Index", "Modules");
        }

        if (string.Equals(area.Key, "Reports", StringComparison.OrdinalIgnoreCase))
        {
            return RedirectToAction("SalesItem", "Reports");
        }

        return RedirectToAction("Index", "Dashboard");
    }

    [HttpGet]
    public IActionResult Clear()
    {
        _navContext.SetArea("POS");
        return RedirectToAction("Cash", "POS");
    }
}
