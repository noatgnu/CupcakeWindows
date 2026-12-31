using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Sync;

internal sealed class ProtocolSync(SyncConnection connection)
{
    public Task PullAsync(CancellationToken cancellationToken) =>
        connection.PullTrackedAsync<CachedProtocol, ProtocolDto>("protocols/", dto => dto.Id, StoreAsync, cancellationToken);

    public async Task RefreshRatingAsync(long protocolServerId, long userId, CancellationToken cancellationToken)
    {
        var page = await connection.Client.GetAsync<PaginatedResponse<ProtocolRatingDto>>(
            "ratings/",
            [SyncConnection.Filter("protocol", protocolServerId), SyncConnection.Filter("user", userId)],
            cancellationToken: cancellationToken).ConfigureAwait(false);
        await connection.SaveAsync(
            async context =>
            {
                var row = await context.ProtocolRatings.FindAsync([protocolServerId], cancellationToken).ConfigureAwait(false);
                if (row is not null)
                {
                    context.Remove(row);
                    await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }

                if (page.Results.Count > 0)
                {
                    context.Add(new CachedProtocolRating
                    {
                        ProtocolServerId = protocolServerId,
                        ServerId = page.Results[0].Id,
                        ComplexityRating = page.Results[0].ComplexityRating,
                        DurationRating = page.Results[0].DurationRating,
                    });
                }
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateAsync<TRequest>(Guid clientId, TRequest request, CancellationToken cancellationToken)
    {
        var serverId = await connection.ReadAsync(context => context.RequireServerIdAsync<CachedProtocol>(clientId, cancellationToken))
            .ConfigureAwait(false);
        var dto = await connection.PatchAsync<TRequest, ProtocolDto>($"protocols/{serverId}/", request, cancellationToken).ConfigureAwait(false);
        await connection.LinkAsync<CachedProtocol>(clientId, dto.Id, row => Apply(row, dto), cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateSectionAsync(Guid clientId, UpdateProtocolSectionRequest request, CancellationToken cancellationToken)
    {
        var serverId = await connection.ReadAsync(context => context.RequireServerIdAsync<CachedProtocolSection>(clientId, cancellationToken))
            .ConfigureAwait(false);
        await connection.PatchAsync<UpdateProtocolSectionRequest, SavedProtocolSectionDto>($"sections/{serverId}/", request, cancellationToken)
            .ConfigureAwait(false);
        await connection.LinkAsync<CachedProtocolSection>(
            clientId, serverId, row => row.SectionDescription = request.SectionDescription, cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateStepAsync(Guid clientId, UpdateProtocolStepRequest request, CancellationToken cancellationToken)
    {
        var serverId = await connection.ReadAsync(context => context.RequireServerIdAsync<CachedProtocolStep>(clientId, cancellationToken))
            .ConfigureAwait(false);
        var dto = await connection.PatchAsync<UpdateProtocolStepRequest, ProtocolStepDto>($"steps/{serverId}/", request, cancellationToken)
            .ConfigureAwait(false);
        await connection.LinkAsync<CachedProtocolStep>(clientId, serverId, row => Apply(row, dto), cancellationToken).ConfigureAwait(false);
    }

    public async Task RateAsync(RateProtocolRequest request, long userId, CancellationToken cancellationToken)
    {
        await RefreshRatingAsync(request.Protocol, userId, cancellationToken).ConfigureAwait(false);
        var existing = await connection.ReadAsync(
            context => context.ProtocolRatings.FirstOrDefaultAsync(row => row.ProtocolServerId == request.Protocol, cancellationToken))
            .ConfigureAwait(false);
        await (existing is null
            ? connection.PostAsync<RateProtocolRequest, ProtocolRatingDto>("ratings/", request, cancellationToken)
            : connection.PatchAsync<RateProtocolRequest, ProtocolRatingDto>($"ratings/{existing.ServerId}/", request, cancellationToken))
            .ConfigureAwait(false);
        await RefreshRatingAsync(request.Protocol, userId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Guid> ImportAsync(string url, CancellationToken cancellationToken)
    {
        var dto = await connection.PostAsync<ImportProtocolFromUrlRequest, ProtocolDto>(
            "protocols-io/protocols/import/", new ImportProtocolFromUrlRequest { Url = url }, cancellationToken).ConfigureAwait(false);
        await connection.SaveAsync(context => StoreAsync(context, [dto], cancellationToken), cancellationToken).ConfigureAwait(false);
        return await connection.ReadAsync(async context =>
            (await context.Protocols.FirstAsync(row => row.ServerId == dto.Id, cancellationToken).ConfigureAwait(false)).ClientId)
            .ConfigureAwait(false);
    }

    public async Task SendProtocolAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        var row = await context.RequireAsync<CachedProtocol>(clientId, cancellationToken).ConfigureAwait(false);
        if (row.ServerId is not null)
        {
            return;
        }

        var dto = await connection.PostAsync<CreateProtocolRequest, ProtocolDto>(
            "protocols/",
            new CreateProtocolRequest
            {
                ProtocolTitle = row.ProtocolTitle,
                ProtocolDescription = row.ProtocolDescription,
                Enabled = row.Enabled,
            },
            cancellationToken).ConfigureAwait(false);
        await connection.LinkAsync<CachedProtocol>(
            clientId,
            dto.Id,
            linked =>
            {
                Apply(linked, dto);
                linked.IsLocallyAuthored = true;
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task SendSectionAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        var row = await context.RequireAsync<CachedProtocolSection>(clientId, cancellationToken).ConfigureAwait(false);
        if (row.ServerId is not null)
        {
            return;
        }

        var dto = await connection.PostAsync<CreateProtocolSectionRequest, SavedProtocolSectionDto>(
            "sections/",
            new CreateProtocolSectionRequest
            {
                Protocol = await context.RequireParentAsync<CachedProtocol>(row.ProtocolClientId, cancellationToken).ConfigureAwait(false),
                SectionDescription = row.SectionDescription,
                SectionDuration = row.SectionDuration,
                Order = row.Order,
            },
            cancellationToken).ConfigureAwait(false);
        await connection.LinkAsync<CachedProtocolSection>(clientId, dto.Id, _ => { }, cancellationToken).ConfigureAwait(false);
    }

    public async Task SendStepAsync(Guid clientId, CancellationToken cancellationToken)
    {
        using var context = connection.Notebook.CreateContext();
        var row = await context.ProtocolSteps
            .Include(step => step.Section!.Protocol)
            .FirstOrDefaultAsync(step => step.ClientId == clientId, cancellationToken)
            .ConfigureAwait(false) ?? throw new SyncException(RowQueries.MissingRow);
        if (row.ServerId is not null)
        {
            return;
        }

        var dto = await connection.PostAsync<CreateProtocolStepRequest, ProtocolStepDto>(
            "steps/",
            new CreateProtocolStepRequest
            {
                Protocol = row.Section?.Protocol?.ServerId ?? throw new ParentNotSyncedException(),
                StepSection = row.Section.ServerId ?? throw new ParentNotSyncedException(),
                StepDescription = row.StepDescription,
                StepDuration = row.StepDuration,
                Order = row.Order,
            },
            cancellationToken).ConfigureAwait(false);
        await connection.LinkAsync<CachedProtocolStep>(clientId, dto.Id, linked => Apply(linked, dto), cancellationToken).ConfigureAwait(false);
    }

    private static async Task StoreAsync(NotebookContext context, IReadOnlyList<ProtocolDto> page, CancellationToken cancellationToken)
    {
        await context.UpsertLinkedAsync(
            page,
            dto => dto.Id,
            dto => new CachedProtocol
            {
                ProtocolTitle = dto.ProtocolTitle,
                Enabled = dto.Enabled,
                CreatedAt = ApiDate.Parse(dto.CreatedAt) ?? DateTimeOffset.UtcNow,
            },
            Apply,
            cancellationToken).ConfigureAwait(false);
        await context.RecordAuthorsAsync(
            RecordAuthorKind.Protocol, page, dto => (dto.Id, dto.Owner, dto.OwnerUsername), cancellationToken).ConfigureAwait(false);
        var protocols = context.ChangeTracker.Entries<CachedProtocol>().ToDictionary(entry => entry.Entity.ServerId!.Value, entry => entry.Entity.ClientId);

        var sections = page.SelectMany(dto => dto.Sections.Select(section => (Protocol: protocols[dto.Id], Dto: section))).ToList();
        await context.UpsertLinkedAsync(
            sections,
            section => section.Dto.Id,
            section => new CachedProtocolSection { Order = section.Dto.Order },
            (row, section) =>
            {
                Apply(row, section.Dto);
                row.ProtocolClientId = section.Protocol;
            },
            cancellationToken).ConfigureAwait(false);
        var sectionIds = context.ChangeTracker.Entries<CachedProtocolSection>()
            .ToDictionary(entry => entry.Entity.ServerId!.Value, entry => entry.Entity.ClientId);

        await context.UpsertLinkedAsync(
            sections.SelectMany(section => section.Dto.Steps.Select(step => (Section: sectionIds[section.Dto.Id], Dto: step))).ToList(),
            step => step.Dto.Id,
            step => new CachedProtocolStep { StepDescription = step.Dto.StepDescription, Order = step.Dto.Order },
            (row, step) =>
            {
                Apply(row, step.Dto);
                row.SectionClientId = step.Section;
            },
            cancellationToken).ConfigureAwait(false);
    }

    private static void Apply(CachedProtocol row, ProtocolDto dto)
    {
        row.ProtocolTitle = dto.ProtocolTitle;
        row.ProtocolDescription = dto.ProtocolDescription;
        row.Enabled = dto.Enabled;
        row.UpdatedAt = ApiDate.Parse(dto.UpdatedAt) ?? row.UpdatedAt;
        row.OwnerServerId = dto.Owner;
        row.EditorServerIds = [.. dto.Editors];
        row.ViewerServerIds = [.. dto.Viewers];
        row.MissingSince = null;
    }

    private static void Apply(CachedProtocolSection row, ProtocolSectionDto dto)
    {
        row.SectionDescription = dto.SectionDescription;
        row.SectionDuration = dto.SectionDuration;
        row.Order = dto.Order;
    }

    private static void Apply(CachedProtocolStep row, ProtocolStepDto dto)
    {
        row.StepDescription = dto.StepDescription;
        row.StepDuration = dto.StepDuration;
        row.Order = dto.Order;
    }
}
