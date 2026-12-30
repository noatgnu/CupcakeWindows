using Cupcake.Core.Networking.Dtos;

namespace Cupcake.Core.Networking.Instruments;

public sealed record ContactDraft
{
    public required long SupportId { get; init; }

    public required bool AsVendor { get; init; }

    public string Name { get; init; } = "";

    public string Email { get; init; } = "";

    public string Phone { get; init; } = "";

    public bool CanSave => !string.IsNullOrWhiteSpace(Name);

    public IReadOnlyList<CreateContactDetailRequest> Details =>
    [
        .. new[] { ("Email", "email", Email), ("Phone", "phone", Phone) }
            .Where(method => !string.IsNullOrWhiteSpace(method.Item3))
            .Select(method => new CreateContactDetailRequest
            {
                ContactMethodAltName = method.Item1,
                ContactType = method.Item2,
                ContactValue = method.Item3.Trim(),
            }),
    ];
}
