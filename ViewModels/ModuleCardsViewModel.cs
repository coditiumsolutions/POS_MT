using POS_MT.Services;

namespace POS_MT.ViewModels;

public sealed class ModuleCardsViewModel
{
    public string PageTitle { get; set; } = "Modules";

    public string PageSubtitle { get; set; } = string.Empty;

    public List<ModuleCardItem> Modules { get; set; } = [];

    public List<ModuleSection> Sections { get; set; } = [];

    /// <summary>Cash POS item layout: Grid or Card.</summary>
    public string PosItemLayout { get; set; } = "Grid";

    /// <summary>Temporary Cash POS sale date for this login session (yyyy-MM-dd). Defaults to today.</summary>
    public DateTime CashSaleDate { get; set; } = DateTime.Today;
}
