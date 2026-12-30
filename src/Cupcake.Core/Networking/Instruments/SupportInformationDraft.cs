using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Cupcake.Core.Networking.Dtos;

namespace Cupcake.Core.Networking.Instruments;

public sealed partial record SupportInformationDraft
{
    public long? Id { get; init; }

    public string VendorName { get; init; } = "";

    public string ManufacturerName { get; init; } = "";

    public string SerialNumber { get; init; } = "";

    public string MaintenanceFrequencyDays { get; init; } = "";

    public string WarrantyStartDate { get; init; } = "";

    public string WarrantyEndDate { get; init; } = "";

    public string? FrequencyError =>
        MaintenanceFrequencyDays.Trim().Length == 0 || FrequencyDays > 0 ? null : "Enter a whole number of days";

    public string? DateError
    {
        get
        {
            var start = WarrantyStartDate.Trim();
            var end = WarrantyEndDate.Trim();
            if ((start.Length > 0 && !DatePattern().IsMatch(start)) || (end.Length > 0 && !DatePattern().IsMatch(end)))
            {
                return "Use YYYY-MM-DD";
            }

            return start.Length > 0 && end.Length > 0 && string.CompareOrdinal(end, start) < 0
                ? "The warranty ends before it starts"
                : null;
        }
    }

    public bool CanSave =>
        FrequencyError is null
        && DateError is null
        && new[] { VendorName, ManufacturerName, SerialNumber }.Any(value => !string.IsNullOrWhiteSpace(value));

    private int? FrequencyDays =>
        int.TryParse(MaintenanceFrequencyDays.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var days) ? days : null;

    public static SupportInformationDraft From(SupportInformationDto information) => new()
    {
        Id = information.Id,
        VendorName = information.VendorName ?? "",
        ManufacturerName = information.ManufacturerName ?? "",
        SerialNumber = information.SerialNumber ?? "",
        MaintenanceFrequencyDays = information.MaintenanceFrequencyDays?.ToString(CultureInfo.InvariantCulture) ?? "",
        WarrantyStartDate = information.WarrantyStartDate ?? "",
        WarrantyEndDate = information.WarrantyEndDate ?? "",
    };

    public JsonObject ToJson() => new()
    {
        ["vendor_name"] = TextOrNull(VendorName),
        ["manufacturer_name"] = TextOrNull(ManufacturerName),
        ["serial_number"] = TextOrNull(SerialNumber),
        ["maintenance_frequency_days"] = FrequencyDays,
        ["warranty_start_date"] = TextOrNull(WarrantyStartDate),
        ["warranty_end_date"] = TextOrNull(WarrantyEndDate),
    };

    private static JsonNode? TextOrNull(string value) => string.IsNullOrWhiteSpace(value) ? null : JsonValue.Create(value.Trim());

    [GeneratedRegex(@"\A[0-9]{4}-[0-9]{2}-[0-9]{2}\z")]
    private static partial Regex DatePattern();
}
