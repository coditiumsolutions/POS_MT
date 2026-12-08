using System.ComponentModel.DataAnnotations;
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
    public decimal Quantity { get; set; }
    public decimal Amount { get; set; }
    public bool IsCredit { get; set; }
}

public sealed class AdvanceAmountRowViewModel
{
    public int Uid { get; set; }
    public string CustomerCode { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string? Area { get; set; }
    public string? MobileNo { get; set; }
    public decimal AdvanceBalance { get; set; }
    public decimal ArrearsBalance { get; set; }
}

public sealed class AdvanceAmountPageViewModel
{
    public decimal TotalAdvance { get; set; }
    public decimal TotalArrears { get; set; }
    public List<AdvanceAmountRowViewModel> Rows { get; set; } = [];
}

public sealed class RecoverableAmountRowViewModel
{
    public int CustomerUid { get; set; }
    public string CustomerCode { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string? Area { get; set; }
    public string? MobileNo { get; set; }
    public int InvoiceCount { get; set; }
    public decimal NetAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal RecoverableAmount { get; set; }
}

public sealed class MonthlyBillPaymentRowViewModel
{
    public int Uid { get; set; }
    public string PaymentNo { get; set; } = string.Empty;
    public DateTime PaymentDate { get; set; }
    public decimal Amount { get; set; }
    public decimal AppliedToInvoiceAmount { get; set; }
    public string? PaymentMethod { get; set; }
    public string? ReferenceNo { get; set; }
    public string? Remarks { get; set; }
    public string? InvoiceNo { get; set; }
}

public sealed class CollectPaymentFormViewModel
{
    public int CustomerUid { get; set; }
    public int Month { get; set; }
    public int Year { get; set; }

    public string CustomerCode { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string? Area { get; set; }
    public string MonthLabel { get; set; } = string.Empty;

    public decimal BillNetAmount { get; set; }
    public decimal BillPaidAmount { get; set; }
    public decimal BillBalanceAmount { get; set; }
    public decimal ArrearsAmount { get; set; }
    public decimal CustomerAdvanceBalance { get; set; }
    public int InvoiceCount { get; set; }

    [Display(Name = "Payment Date")]
    public DateTime PaymentDate { get; set; } = DateTime.Now;

    [Required]
    [Range(0.01, 999999999)]
    [Display(Name = "Amount")]
    public decimal Amount { get; set; }

    [Display(Name = "Payment Method")]
    public int? PaymentMethodUid { get; set; }

    [StringLength(100)]
    [Display(Name = "Reference No")]
    public string? ReferenceNo { get; set; }

    [StringLength(500)]
    public string? Remarks { get; set; }

    public List<SelectListItem> PaymentMethods { get; set; } = [];
    public List<SelectListItem> Months { get; set; } = [];
    public List<SelectListItem> Years { get; set; } = [];
    public List<MonthlyBillPaymentRowViewModel> Payments { get; set; } = [];
}

public sealed class CollectPaymentSelectViewModel
{
    public int Month { get; set; }
    public int Year { get; set; }
    public List<SelectListItem> Months { get; set; } = [];
    public List<SelectListItem> Years { get; set; } = [];
    public List<BillSummaryCustomerRowViewModel> Customers { get; set; } = [];
}

public sealed class GenerateBillRowViewModel
{
    public int CustomerUid { get; set; }
    public string CustomerCode { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string? Area { get; set; }
    public string? MobileNo { get; set; }
    public decimal NetAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal BalanceAmount { get; set; }
}

public sealed class GenerateBillPageViewModel
{
    public int Month { get; set; }
    public int Year { get; set; }
    public List<SelectListItem> Months { get; set; } = [];
    public List<SelectListItem> Years { get; set; } = [];
    public List<GenerateBillRowViewModel> Rows { get; set; } = [];
}

public sealed class RecoverableAmountPageViewModel
{
    public int Month { get; set; }
    public int Year { get; set; }
    public List<SelectListItem> Months { get; set; } = [];
    public List<SelectListItem> Years { get; set; } = [];
    public decimal TotalRecoverable { get; set; }
    public decimal TotalNet { get; set; }
    public decimal TotalPaid { get; set; }
    public List<RecoverableAmountRowViewModel> Rows { get; set; } = [];
}

public sealed class CustomerInvoiceDetailLineViewModel
{
    public int Uid { get; set; }
    public string ProductCode { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DeliveryCharges { get; set; }
    public decimal LineTotal { get; set; }
    public string? EntryDate { get; set; }
}

public sealed class CustomerInvoiceRowViewModel
{
    public int Uid { get; set; }
    public string InvoiceNo { get; set; } = string.Empty;
    public DateTime InvoiceDate { get; set; }
    public string InvoiceStatus { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
    public decimal NetAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal BalanceAmount { get; set; }
    public string? Remarks { get; set; }
    public List<CustomerInvoiceDetailLineViewModel> Lines { get; set; } = [];
}

public sealed class CustomerInvoicesPageViewModel
{
    public int CustomerUid { get; set; }
    public string CustomerCode { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string? Area { get; set; }
    public string? MobileNo { get; set; }
    public int Month { get; set; }
    public int Year { get; set; }
    public List<SelectListItem> Months { get; set; } = [];
    public List<SelectListItem> Years { get; set; } = [];
    public decimal TotalNet { get; set; }
    public decimal TotalPaid { get; set; }
    public decimal TotalBalance { get; set; }
    public List<CustomerInvoiceRowViewModel> Invoices { get; set; } = [];
}

public sealed class CollectionsRowViewModel
{
    public int CustomerUid { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string? Area { get; set; }
    public string? MobileNo { get; set; }
    public decimal TotalDue { get; set; }
    public decimal TotalPaid { get; set; }
    public decimal Balance { get; set; }
}

public sealed class CollectionsPageViewModel
{
    public int Month { get; set; }
    public int Year { get; set; }
    public string? SearchCustomer { get; set; }
    public List<SelectListItem> Months { get; set; } = [];
    public List<SelectListItem> Years { get; set; } = [];
    public decimal TotalDue { get; set; }
    public decimal TotalPaid { get; set; }
    public decimal TotalBalance { get; set; }
    public List<CollectionsRowViewModel> Rows { get; set; } = [];
}

public sealed class PrintBillViewModel
{
    public int CustomerUid { get; set; }
    public string CustomerCode { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string? Area { get; set; }
    public string? MobileNo { get; set; }
    public string? PhoneNo { get; set; }
    public int Month { get; set; }
    public int Year { get; set; }
    public string MonthLabel { get; set; } = string.Empty;

    public List<PrintBillLineViewModel> ProductLines { get; set; } = [];
    public decimal ProductsTotal { get; set; }
    public decimal AdvanceAmount { get; set; }
    public decimal ArrearsAmount { get; set; }
    public decimal TotalBill { get; set; }
}
