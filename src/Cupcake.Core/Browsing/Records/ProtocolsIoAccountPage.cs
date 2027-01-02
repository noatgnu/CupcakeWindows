using Cupcake.Core.Editing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;

namespace Cupcake.Core.Browsing.Records;

internal sealed class ProtocolsIoAccountPage(BrowseSource source) : NotebookPage(source)
{
    private ProtocolsIoAccountStatusDto? account;

    public override Task RefreshAsync(DetailChoices choices, bool includesNotes, CancellationToken cancellationToken = default) =>
        Source.OnServerAsync(
            async (connection, _, running) =>
                account = await connection.GetAsync<ProtocolsIoAccountStatusDto>(ProtocolsIoForms.Account, running).ConfigureAwait(false),
            cancellationToken);

    private protected override Task<DetailPage?> ReadAsync(
        NotebookContext context, Viewer viewer, DetailChoices choices, CancellationToken cancellationToken)
    {
        var isConnected = account is { Connected: true };
        return Task.FromResult<DetailPage?>(new DetailPage(
            "protocols.io",
            [
                new DetailSection("Connected Account", [.. isConnected ? Fields(account!) : []])
                {
                    EmptyMessage = account is null
                        ? "Your protocols.io account is shown when Cupcake can reach the server."
                        : ProtocolsIoForms.WhyConnect,
                },
            ])
        {
            Edits = account is null ? []
                : isConnected ? [new EditOption("Disconnect", new RecordEdit.DisconnectProtocolsIo()) { IsPrimary = true }]
                : [new EditOption("Connect", new RecordEdit.ConnectProtocolsIo()) { IsPrimary = true }],
        });
    }

    private IEnumerable<DetailItem> Fields(ProtocolsIoAccountStatusDto connected) =>
        new[]
        {
            new FieldItem("Name", connected.Name ?? ""),
            new FieldItem("Username", connected.Username ?? ""),
            new FieldItem("Last used", connected.LastUsedAt is null ? "" : Source.Moments.Relative(connected.LastUsedAt)),
        }.Where(field => field.Value.Length > 0);
}
