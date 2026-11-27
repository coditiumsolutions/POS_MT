using Microsoft.AspNetCore.Mvc.Rendering;

namespace POS_MT.ViewModels;

public sealed class BillSummaryCustomerRowViewModel
{
    public int Uid { get; set; }
    public string CustomerCode { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string? Area { get; set; }
    public string? MobileNo { get; set; }
    public bool Selected { get; set; }
}

public sealed class BillSummaryViewModel
{
    public int Month { get; set; }
    public int Year { get; set; }
    public int? SelectedCustomerUid { get; set; }

    public List<SelectListItem> Months { get; set; } = [];
    public List<SelectListItem> Years { get; set; } = [];
    public List<BillSummaryCustomerRowViewModel> Customers { get; set; } = [];
}

public sealed class PrintBillLineViewModel
{
    public string Label { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public bool IsCredit { get; set; }
}

public sealed class PrintBillViewModel
{
    public int CustomerUid { get; set; }
    public string CustomerCode { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string? Area { get; set; }
    public string? MobileNo { get; set; }
    public int Month { get; set; }
    public int Year { get; set; }
    public string MonthLabel { get; set; } = string.Empty;

    public List<PrintBillLineViewModel> ProductLines { get; set; } = [];
    public decimal ProductsTotal { get; set; }
    public decimal AdvanceAmount { get; set; }
    public decimal ArrearsAmount { get; set; }
    public decimal TotalBill { get; set; }
}
