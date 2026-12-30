using System.Text.Json.Serialization;

namespace Cupcake.Core.Networking.Dtos;

public sealed record ExternalContactDetailDto
{
    public required long Id { get; init; }

    public string? ContactMethodAltName { get; init; }

    public string? ContactType { get; init; }

    public string? ContactValue { get; init; }
}

public sealed record ExternalContactDto
{
    public required long Id { get; init; }

    public required string ContactName { get; init; }

    public IReadOnlyList<ExternalContactDetailDto>? ContactDetails { get; init; }
}

public sealed record SupportInformationDto
{
    public required long Id { get; init; }

    public string? VendorName { get; init; }

    public IReadOnlyList<ExternalContactDto>? VendorContacts { get; init; }

    public string? ManufacturerName { get; init; }

    public IReadOnlyList<ExternalContactDto>? ManufacturerContacts { get; init; }

    public string? SerialNumber { get; init; }

    public int? MaintenanceFrequencyDays { get; init; }

    public string? LocationName { get; init; }

    public string? WarrantyStartDate { get; init; }

    public string? WarrantyEndDate { get; init; }
}

public sealed record InstrumentSupportDetailDto
{
    public required long Id { get; init; }

    public long? User { get; init; }

    public required IReadOnlyList<SupportInformationDto> SupportInformation { get; init; }
}

public sealed record LinkSupportInformationRequest
{
    public required IReadOnlyList<long> SupportInformation { get; init; }
}

public sealed record SupportContactsRequest
{
    public required IReadOnlyList<long> VendorContactsIds { get; init; }

    public required IReadOnlyList<long> ManufacturerContactsIds { get; init; }
}

public sealed record CreateContactDetailRequest
{
    public required string ContactMethodAltName { get; init; }

    public required string ContactType { get; init; }

    public required string ContactValue { get; init; }
}

public sealed record CreateExternalContactRequest
{
    public required string ContactName { get; init; }

    public required IReadOnlyList<long> ContactDetailsIds { get; init; }
}

public sealed record InstrumentPermissionDto
{
    public required long Id { get; init; }

    public required long Instrument { get; init; }

    public required long User { get; init; }

    public string? UserUsername { get; init; }

    public string? UserDisplayName { get; init; }

    public required bool CanView { get; init; }

    public required bool CanBook { get; init; }

    public required bool CanManage { get; init; }
}

public sealed record CreateInstrumentPermissionRequest
{
    public required long User { get; init; }

    public required long Instrument { get; init; }

    public required bool CanView { get; init; }

    public required bool CanBook { get; init; }

    public required bool CanManage { get; init; }
}

public sealed record UpdateInstrumentPermissionRequest
{
    public required bool CanView { get; init; }

    public required bool CanBook { get; init; }

    public required bool CanManage { get; init; }
}

public sealed record MaintenanceLogAnnotationDto
{
    public required long Id { get; init; }

    public required long MaintenanceLog { get; init; }

    public long? Annotation { get; init; }

    public string? AnnotationName { get; init; }

    public string? AnnotationType { get; init; }

    public string? AnnotationText { get; init; }

    public string? FileUrl { get; init; }

    public string? CreatedAt { get; init; }

    [JsonIgnore]
    public bool IsText => AnnotationType is null or "text";
}

public sealed record MaintenanceNoteData
{
    public required string Annotation { get; init; }

    public required string AnnotationType { get; init; }
}

public sealed record CreateMaintenanceNoteRequest
{
    public required long MaintenanceLog { get; init; }

    public required MaintenanceNoteData AnnotationData { get; init; }
}

public sealed record MaintenanceAttachmentUploadResponse
{
    public long? AnnotationId { get; init; }

    public long? MaintenanceLogAnnotationId { get; init; }

    public string? Message { get; init; }

    public string? Warning { get; init; }

    public string? Error { get; init; }
}

public sealed record InstrumentFileDto
{
    public required long Id { get; init; }

    public required long Instrument { get; init; }

    public long? Folder { get; init; }

    public string? FolderName { get; init; }

    public string? AnnotationName { get; init; }

    public string? AnnotationType { get; init; }

    public string? AnnotationText { get; init; }

    public string? FileUrl { get; init; }

    public string? CreatedAt { get; init; }

    [JsonIgnore]
    public string DisplayName =>
        !string.IsNullOrEmpty(AnnotationName) ? AnnotationName
        : !string.IsNullOrEmpty(AnnotationText) ? AnnotationText
        : "Untitled";
}

public sealed record InstrumentFileUploadResponse
{
    public long? AnnotationId { get; init; }

    public long? InstrumentAnnotationId { get; init; }

    public string? Message { get; init; }

    public string? Warning { get; init; }

    public string? Error { get; init; }
}
