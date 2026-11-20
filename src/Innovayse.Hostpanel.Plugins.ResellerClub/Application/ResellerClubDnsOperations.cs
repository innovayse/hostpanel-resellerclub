using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Registrar;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.ResellerClub.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain;
using Innovayse.Hostpanel.Plugins.ResellerClub.Domain.Enums;
using static Innovayse.Hostpanel.Plugins.ResellerClub.Application.ResellerClubOutcomes;
using ChangeAnswer = Hostpanel.Sdk.Plugins.Results.OperationResult<Hostpanel.Sdk.Plugins.Enums.RegistrarRefusalReason>;

namespace Innovayse.Hostpanel.Plugins.ResellerClub.Application;

/// <summary>
/// The operations on the records of the DNS zone ResellerClub hosts for a domain the account holds. A record is found
/// by its type, host and value, and every change reads the zone first, so a repeat is
/// <see cref="PanelOperationOutcome.AlreadyApplied"/>.
/// </summary>
internal sealed class ResellerClubDnsOperations
{
    /// <summary>Reads what the registrar holds and runs a change on a domain the account holds.</summary>
    private readonly ResellerClubDomainLoader _loader;

    /// <summary>Initializes a new instance of the <see cref="ResellerClubDnsOperations"/> class.</summary>
    /// <param name="loader">Reads what the registrar holds and runs a change on a domain the account holds.</param>
    public ResellerClubDnsOperations(ResellerClubDomainLoader loader)
    {
        _loader = loader;
    }

    /// <summary>Reads every record of the zone of a domain.</summary>
    /// <param name="context">The account and the domain.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The records, nothing found, or a refusal.</returns>
    public Task<ValueResult<IReadOnlyList<RegistrarDnsRecord>, RegistrarRefusalReason>> GetAsync(
        RegistrarDomainContext context,
        CancellationToken ct)
    {
        return _loader.ReadDomainAsync(
            context.Connection,
            context.Domain,
            (api, domain) => ZoneOfAsync(api, domain, ct),
            ct);
    }

    /// <summary>Adds a record to the zone of a domain.</summary>
    /// <param name="context">The account, the domain and the record.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Done, already there, nothing found, or a refusal.</returns>
    public async Task<OperationResult<RegistrarRefusalReason>> AddAsync(
        RegistrarDnsRecordContext context,
        CancellationToken ct)
    {
        if (!ResellerClubDnsRecords.IsWellFormed(context.Record))
        {
            return ChangeAnswer.Refused(RegistrarRefusalReason.DnsRecordInvalid);
        }

        return await _loader.ChangeDomainAsync(
            context.Connection,
            context.Domain,
            async (api, domain) =>
            {
                var present = await FindRecordAsync(api, domain, context.Record, ct);
                if (present.Outcome == ResellerClubOutcome.Refused)
                {
                    return NotDone(present);
                }

                return present.Outcome == ResellerClubOutcome.Ok
                    ? ChangeAnswer.AlreadyDone()
                    : Applied(await api.AddDnsRecordAsync(domain.Name, context.Record, ct));
            },
            ct);
    }

    /// <summary>Changes a record of the zone of a domain to new content.</summary>
    /// <param name="context">The account, the domain, the record as it is now and the content it should have.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Done, already that content, nothing found, or a refusal.</returns>
    public async Task<OperationResult<RegistrarRefusalReason>> UpdateAsync(
        RegistrarDnsRecordUpdateContext context,
        CancellationToken ct)
    {
        var wellFormed = ResellerClubDnsRecords.IsWellFormed(context.Current)
            && ResellerClubDnsRecords.IsWellFormed(context.Updated);
        if (!wellFormed)
        {
            return ChangeAnswer.Refused(RegistrarRefusalReason.DnsRecordInvalid);
        }

        return await _loader.ChangeDomainAsync(
            context.Connection,
            context.Domain,
            (api, domain) => UpdateRecordAsync(api, domain, context, ct),
            ct);
    }

    /// <summary>Removes a record from the zone of a domain.</summary>
    /// <param name="context">The account, the domain and the record.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Done, already gone, nothing found, or a refusal.</returns>
    public async Task<OperationResult<RegistrarRefusalReason>> DeleteAsync(
        RegistrarDnsRecordRemovalContext context,
        CancellationToken ct)
    {
        if (!ResellerClubDnsRecords.IsWellFormed(context.Record))
        {
            return ChangeAnswer.Refused(RegistrarRefusalReason.DnsRecordInvalid);
        }

        return await _loader.ChangeDomainAsync(
            context.Connection,
            context.Domain,
            async (api, domain) =>
            {
                var present = await FindRecordAsync(api, domain, context.Record, ct);
                if (present.Outcome == ResellerClubOutcome.Refused)
                {
                    return NotDone(present);
                }

                return present.Outcome == ResellerClubOutcome.Ok
                    ? Applied(await api.DeleteDnsRecordAsync(domain.Name, context.Record, ct))
                    : ChangeAnswer.AlreadyDone();
            },
            ct);
    }

    /// <summary>Reads every record of the zone of a domain, type after type.</summary>
    /// <param name="api">The client.</param>
    /// <param name="domain">The domain order.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The records, or the refusal of the first type the registrar refused to list.</returns>
    private static async Task<ValueResult<IReadOnlyList<RegistrarDnsRecord>, RegistrarRefusalReason>> ZoneOfAsync(
        IResellerClubApi api,
        ResellerClubDomain domain,
        CancellationToken ct)
    {
        var records = new List<RegistrarDnsRecord>();
        foreach (var type in ResellerClubDnsRecords.SupportedTypes)
        {
            var listed = await api.ListDnsRecordsAsync(domain.Name, type, ct);
            if (listed.Outcome != ResellerClubOutcome.Ok)
            {
                return NotDone<IReadOnlyList<RegistrarDnsRecord>>(listed);
            }

            records.AddRange(listed.Value);
        }

        return ValueResult<IReadOnlyList<RegistrarDnsRecord>, RegistrarRefusalReason>.Done(records);
    }

    /// <summary>Finds the record of a zone that a given record stands for, by its type, host and value.</summary>
    /// <param name="api">The client.</param>
    /// <param name="domain">The domain order.</param>
    /// <param name="record">The record to look for.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The record as the zone holds it, <see cref="ResellerClubOutcome.NotFound"/> when the zone holds no such record,
    /// or a refusal.
    /// </returns>
    private static async Task<ResellerClubResult<RegistrarDnsRecord>> FindRecordAsync(
        IResellerClubApi api,
        ResellerClubDomain domain,
        RegistrarDnsRecord record,
        CancellationToken ct)
    {
        var listed = await api.ListDnsRecordsAsync(domain.Name, record.Type, ct);
        if (listed.Outcome != ResellerClubOutcome.Ok)
        {
            return ResellerClubResult<RegistrarDnsRecord>.Unfinished(listed);
        }

        var held = listed.Value.FirstOrDefault(existing => ResellerClubDnsRecords.Same(existing, record));
        if (held is null)
        {
            return ResellerClubResult<RegistrarDnsRecord>.NotFound();
        }

        return ResellerClubResult<RegistrarDnsRecord>.Ok(held);
    }

    /// <summary>Changes a record of a zone to the wanted content, doing nothing when it already has it.</summary>
    /// <param name="api">The client.</param>
    /// <param name="domain">The domain order.</param>
    /// <param name="context">The account, the domain, the record as it is now and the content it should have.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Succeeded, already applied, nothing found, or a refusal.</returns>
    private static async Task<ChangeAnswer> UpdateRecordAsync(
        IResellerClubApi api,
        ResellerClubDomain domain,
        RegistrarDnsRecordUpdateContext context,
        CancellationToken ct)
    {
        var current = await FindRecordAsync(api, domain, context.Current, ct);
        if (current.Outcome == ResellerClubOutcome.Refused)
        {
            return NotDone(current);
        }

        var updated = await FindRecordAsync(api, domain, context.Updated, ct);
        if (updated.Outcome == ResellerClubOutcome.Refused)
        {
            return NotDone(updated);
        }

        var hasCurrent = current.Outcome == ResellerClubOutcome.Ok;
        var hasUpdated = updated.Outcome == ResellerClubOutcome.Ok;
        if (ResellerClubDnsRecords.Same(context.Current, context.Updated))
        {
            // The record keeps its type, host and value: only its time to live or priority can differ, and the
            // registrar changes those in place.
            if (!hasCurrent)
            {
                return ChangeAnswer.NotFound();
            }

            return ResellerClubDnsRecords.HasWantedTiming(current.Value, context.Updated)
                ? ChangeAnswer.AlreadyDone()
                : Applied(await api.UpdateDnsRecordAsync(domain.Name, current.Value, context.Updated, ct));
        }

        if (!hasCurrent)
        {
            return hasUpdated ? ChangeAnswer.AlreadyDone() : ChangeAnswer.NotFound();
        }

        // The new record goes in before the old one comes out, so a lost answer leaves a state the retry can finish.
        if (!hasUpdated)
        {
            var added = Applied(await api.AddDnsRecordAsync(domain.Name, context.Updated, ct));
            if (added.Outcome == PanelOperationOutcome.Refused)
            {
                return added;
            }
        }

        return Applied(await api.DeleteDnsRecordAsync(domain.Name, context.Current, ct));
    }
}
