using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Editing;

internal sealed class AccessForms(BrowseSource source)
{
    private const string Editors = "editors";
    private const string Viewers = "viewers";

    public async Task<EditForm> OpenAsync(RecordLink record, CancellationToken cancellationToken)
    {
        RowList<FormOption> editors = [];
        RowList<FormOption> viewers = [];
        string? owner = null;
        await source.OnServerAsync(
            async (connection, _, running) =>
            {
                if (record is RecordLink.Protocol(var protocol))
                {
                    var id = await connection.ReadAsync(context => context.RequireServerIdAsync<CachedProtocol>(protocol, running)).ConfigureAwait(false);
                    var dto = await connection.GetAsync<ProtocolDto>($"protocols/{id}/", running).ConfigureAwait(false);
                    (owner, editors, viewers) = (
                        dto.OwnerUsername, People(dto.Editors, dto.EditorsUsernames), People(dto.Viewers, dto.ViewersUsernames));
                }
                else if (record is RecordLink.Session(var session))
                {
                    var id = await connection.ReadAsync(context => context.RequireServerIdAsync<CachedSession>(session, running)).ConfigureAwait(false);
                    var dto = await connection.GetAsync<SessionDto>($"sessions/{id}/", running).ConfigureAwait(false);
                    (owner, editors, viewers) = (
                        dto.OwnerUsername, People(dto.Editors, dto.EditorsUsernames), People(dto.Viewers, dto.ViewersUsernames));
                }
            },
            cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Manage Access",
            SubmitLabel = "Save",
            Destination = owner is null ? "" : $"Owner: {owner}",
            Fields =
            [
                new PeopleField(Editors, "Editors", editors) { Search = PeopleDirectory.For(source) },
                new PeopleField(Viewers, "Viewers", viewers) { Search = PeopleDirectory.For(source) },
            ],
            Check = values => values.Chosen(Editors).Intersect(values.Chosen(Viewers)).Any()
                ? "Someone is listed as both an editor and a viewer."
                : null,
            Submit = async (values, token) =>
            {
                var chosenEditors = ServerIds(values.Chosen(Editors));
                var chosenViewers = ServerIds(values.Chosen(Viewers));
                await source.OnServerAsync(
                    (_, services, running) => record switch
                    {
                        RecordLink.Protocol(var id) => services.Protocols.UpdateAsync(
                            id, new UpdateProtocolAccessRequest { Editors = chosenEditors, Viewers = chosenViewers }, running),
                        RecordLink.Session(var id) => services.Sessions.UpdateAsync(
                            id, new UpdateSessionAccessRequest { Editors = chosenEditors, Viewers = chosenViewers }, running),
                        _ => throw new ArgumentOutOfRangeException(nameof(record), record, null),
                    },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    private static RowList<FormOption> People(IReadOnlyList<long> ids, IReadOnlyList<string> names) =>
        [.. ids.Zip(names, (id, name) => new FormOption(id.ToString(CultureInfo.InvariantCulture), name))];

    private static List<long> ServerIds(RowList<string> ids) => [.. ids.Select(id => long.Parse(id, CultureInfo.InvariantCulture))];
}
