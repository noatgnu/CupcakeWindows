using Cupcake.Core.Networking.Dtos;

namespace Cupcake.Core.Browsing.Records;

internal sealed record InstrumentManagement(
    IReadOnlyList<SupportInformationDto> Support,
    IReadOnlyList<InstrumentPermissionDto> Permissions,
    IReadOnlyList<InstrumentFileDto> Files);
