using System.Globalization;
using System.Text.Json.Nodes;
using Cupcake.Core.Browsing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Networking.Instruments;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Editing;

internal sealed class SupportForms(BrowseSource source)
{
    private const string Path = "support-information/";
    private const string Vendor = "vendor";
    private const string Manufacturer = "manufacturer";
    private const string Serial = "serial";
    private const string Frequency = "frequency";
    private const string Warranty = "warranty";
    private const string Start = "start";
    private const string End = "end";
    private const string Name = "name";
    private const string Email = "email";
    private const string Phone = "phone";
    private const string DayFormat = "yyyy-MM-dd";

    public EditForm Add(long instrumentServerId) => Form(
        "Add Support Details",
        new SupportInformationDraft(),
        async (draft, connection, cancellationToken) =>
        {
            var created = await connection.PostAsync<JsonObject, SupportInformationDto>(Path, draft.ToJson(), cancellationToken).ConfigureAwait(false);
            var instrument = $"instruments/{instrumentServerId}/";
            var detail = await connection.GetAsync<InstrumentSupportDetailDto>(instrument, cancellationToken).ConfigureAwait(false);
            await connection.Client.SendWithoutReplyAsync(
                HttpMethod.Patch,
                instrument,
                new LinkSupportInformationRequest { SupportInformation = [.. detail.SupportInformation.Select(row => row.Id), created.Id] },
                cancellationToken).ConfigureAwait(false);
        });

    public async Task<EditForm> EditAsync(long serverId, CancellationToken cancellationToken) => Form(
        "Edit Support Details",
        SupportInformationDraft.From(await ReadAsync(serverId, cancellationToken).ConfigureAwait(false)),
        (draft, connection, token) => connection.Client.SendWithoutReplyAsync(HttpMethod.Patch, $"{Path}{serverId}/", draft.ToJson(), token));

    public EditForm Delete(long serverId) => Removal(
        "Delete Support Details?", "The vendor, manufacturer and warranty details will be deleted. This can't be undone.", $"{Path}{serverId}/");

    public EditForm AddContact(RecordEdit.AddContact edit) => new()
    {
        Title = edit.AsVendor ? "Add Vendor Contact" : "Add Manufacturer Contact",
        SubmitLabel = "Add",
        Fields =
        [
            new TextField(Name, "Name") { IsRequired = true },
            new TextField(Email, "Email (optional)"),
            new TextField(Phone, "Phone (optional)"),
        ],
        Submit = async (values, token) =>
        {
            var draft = new ContactDraft
            {
                SupportId = edit.SupportServerId, AsVendor = edit.AsVendor, Name = values.Text(Name), Email = values.Text(Email),
                Phone = values.Text(Phone),
            };
            await source.OnServerAsync((connection, _, running) => AddContactAsync(connection, draft, running), token).ConfigureAwait(false);
            return new EditResult { Refreshes = true };
        },
    };

    public EditForm RemoveContact(RecordEdit.RemoveContact edit) =>
        Removal("Remove Contact?", $"{edit.Name} will be deleted from this instrument's contacts.", $"external-contacts/{edit.ServerId}/");

    private static async Task AddContactAsync(SyncConnection connection, ContactDraft draft, CancellationToken cancellationToken)
    {
        var details = new List<long>();
        foreach (var detail in draft.Details)
        {
            details.Add((await connection.PostAsync<CreateContactDetailRequest, ExternalContactDetailDto>(
                "external-contact-details/", detail, cancellationToken).ConfigureAwait(false)).Id);
        }

        var contact = await connection.PostAsync<CreateExternalContactRequest, ExternalContactDto>(
            "external-contacts/",
            new CreateExternalContactRequest { ContactName = draft.Name, ContactDetailsIds = details },
            cancellationToken).ConfigureAwait(false);
        var path = $"{Path}{draft.SupportId}/";
        var support = await connection.GetAsync<SupportInformationDto>(path, cancellationToken).ConfigureAwait(false);
        var vendors = (support.VendorContacts ?? []).Select(row => row.Id);
        var manufacturers = (support.ManufacturerContacts ?? []).Select(row => row.Id);
        await connection.Client.SendWithoutReplyAsync(
            HttpMethod.Patch,
            path,
            new SupportContactsRequest
            {
                VendorContactsIds = [.. draft.AsVendor ? vendors.Append(contact.Id) : vendors],
                ManufacturerContactsIds = [.. draft.AsVendor ? manufacturers : manufacturers.Append(contact.Id)],
            },
            cancellationToken).ConfigureAwait(false);
    }

    private static DateOnly? Day(string text) =>
        DateOnly.TryParseExact(text, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    private static string Text(DateOnly? day) => day?.ToString(DayFormat, CultureInfo.InvariantCulture) ?? "";

    private static SupportInformationDraft DraftFrom(FormValues values) => new()
    {
        VendorName = values.Text(Vendor),
        ManufacturerName = values.Text(Manufacturer),
        SerialNumber = values.Text(Serial),
        MaintenanceFrequencyDays = values.Number(Frequency)?.ToString(CultureInfo.InvariantCulture) ?? "",
        WarrantyStartDate = values.IsOn(Warranty) ? Text(values.Day(Start)) : "",
        WarrantyEndDate = values.IsOn(Warranty) ? Text(values.Day(End)) : "",
    };

    private static string? ProblemWith(FormValues values)
    {
        var draft = DraftFrom(values);
        return draft.FrequencyError is not null ? "Enter the maintenance interval as a whole number of days."
            : values.IsOn(Warranty) && draft.WarrantyStartDate.Length + draft.WarrantyEndDate.Length == 0 ? "Choose the warranty dates."
            : draft.DateError is not null ? "The warranty has to end after it starts."
            : draft.CanSave ? null : "Enter a vendor, manufacturer or serial number.";
    }

    private EditForm Form(
        string title, SupportInformationDraft draft, Func<SupportInformationDraft, SyncConnection, CancellationToken, Task> save) => new()
    {
        Title = title,
        SubmitLabel = "Save",
        Fields =
        [
            new TextField(Vendor, "Vendor", draft.VendorName),
            new TextField(Manufacturer, "Manufacturer", draft.ManufacturerName),
            new TextField(Serial, "Serial number", draft.SerialNumber),
            new NumberField(
                Frequency,
                "Maintenance every (days)",
                double.TryParse(draft.MaintenanceFrequencyDays, CultureInfo.InvariantCulture, out var days) ? days : null),
            new SwitchField(Warranty, "Has a warranty", draft.WarrantyStartDate.Length + draft.WarrantyEndDate.Length > 0),
            new DayField(Start, "Warranty starts", Day(draft.WarrantyStartDate)) { ShownWhen = Warranty },
            new DayField(End, "Warranty ends", Day(draft.WarrantyEndDate)) { ShownWhen = Warranty },
        ],
        Check = ProblemWith,
        Submit = async (values, token) =>
        {
            await source.OnServerAsync((connection, _, running) => save(DraftFrom(values), connection, running), token).ConfigureAwait(false);
            return new EditResult { Refreshes = true };
        },
    };

    private EditForm Removal(string title, string message, string path) => new()
    {
        Title = title,
        Message = message,
        SubmitLabel = "Delete",
        IsDestructive = true,
        Submit = async (_, token) =>
        {
            await source.OnServerAsync((connection, _, running) => connection.DeleteAsync(path, running), token).ConfigureAwait(false);
            return new EditResult { Refreshes = true };
        },
    };

    private async Task<SupportInformationDto> ReadAsync(long serverId, CancellationToken cancellationToken)
    {
        SupportInformationDto? found = null;
        await source.OnServerAsync(
            async (connection, _, running) =>
                found = await connection.GetAsync<SupportInformationDto>($"{Path}{serverId}/", running).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        return found!;
    }
}
