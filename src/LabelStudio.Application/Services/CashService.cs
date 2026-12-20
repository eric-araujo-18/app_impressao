using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Services;

/// <summary>
/// Caixa da loja: abertura com o troco inicial, reforços, sangrias e despesas, e o fechamento com a contagem da gaveta. As vendas e os
/// recebimentos entram sozinhos, pelo horário em que foram registrados.
/// </summary>
public interface ICashService
{
    /// <summary>Caixa aberto, com o resumo até agora, e o último fechado.</summary>
    Task<CashState> GetStateAsync(CancellationToken cancellationToken = default);

    /// <summary>Resumo de um caixa, aberto ou fechado.</summary>
    Task<CashSummary> SummarizeAsync(CashSession session, CancellationToken cancellationToken = default);

    /// <summary>Caixas abertos no período, do mais recente para o mais antigo.</summary>
    Task<PagedResult<CashSession>> GetHistoryAsync(PageRequest page, DateRange? period = null, CancellationToken cancellationToken = default);

    Task<CashSession?> FindAsync(int id, CancellationToken cancellationToken = default);

    Task<OperationResult<CashSession>> OpenAsync(decimal amount, string source, string notes, CancellationToken cancellationToken = default);

    Task<OperationResult<CashSession>> AddEntryAsync(
        CashEntryKind kind, decimal amount, string description, CancellationToken cancellationToken = default);

    /// <param name="counted">Dinheiro contado na gaveta.</param>
    /// <param name="leftInDrawer">Parte do contado que fica para o próximo caixa.</param>
    /// <param name="notes">Observações, como a explicação de uma diferença.</param>
    /// <param name="cancellationToken">Cancelamento.</param>
    Task<OperationResult<CashSession>> CloseAsync(decimal counted, decimal leftInDrawer, string notes, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="ICashService"/>
public sealed class CashService(
    ICashRepository sessions, ISaleRepository sales, StoreEvents events, AccessControl access, TimeProvider clock) : ICashService
{
    public const string ClosedCode = "cash.closed";

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private string RecordName => access.RecordName(Sale.PersonMaxLength);

    public async Task<CashState> GetStateAsync(CancellationToken cancellationToken = default)
    {
        var open = await sessions.GetOpenAsync(cancellationToken);
        var summary = open is null ? null : await SummarizeAsync(open, cancellationToken);
        return new CashState(open, summary, await sessions.GetLastClosedAsync(cancellationToken));
    }

    public async Task<CashSummary> SummarizeAsync(CashSession session, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        var activity = await sales.GetCashActivityAsync(session.OpenedAtUtc, session.ClosedAtUtc, cancellationToken);
        return CashRegister.Summarize(session, activity);
    }

    public Task<PagedResult<CashSession>> GetHistoryAsync(PageRequest page, DateRange? period = null, CancellationToken cancellationToken = default) =>
        sessions.GetHistoryAsync(page, period?.GetStartUtc(clock.LocalTimeZone), period?.GetEndUtc(clock.LocalTimeZone), cancellationToken);

    public Task<CashSession?> FindAsync(int id, CancellationToken cancellationToken = default) => sessions.FindAsync(id, cancellationToken);

    public async Task<OperationResult<CashSession>> OpenAsync(decimal amount, string source, string notes, CancellationToken cancellationToken = default)
    {
        if (await access.DemandAsync(AccessRight.OperateCashRegister, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<CashSession>(denied.Issues);
        }

        var session = new CashSession
        {
            OpenedAtUtc = Now,
            OpenedBy = RecordName,
            OpeningAmount = amount,
            OpeningSource = TextCleaner.Line(source),
            OpeningNotes = TextCleaner.Paragraph(notes),
        };
        if (CashRegister.ValidateOpening(session) is { Count: > 0 } issues)
        {
            return Operation.Failure<CashSession>(issues);
        }

        return Notify(await sessions.OpenAsync(session, cancellationToken));
    }

    public async Task<OperationResult<CashSession>> AddEntryAsync(
        CashEntryKind kind, decimal amount, string description, CancellationToken cancellationToken = default)
    {
        if (await access.DemandAsync(AccessRight.OperateCashRegister, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<CashSession>(denied.Issues);
        }

        if (await sessions.GetOpenAsync(cancellationToken) is not { } open)
        {
            return Operation.Failure<CashSession>(ClosedCode, "O caixa está fechado. Abra o caixa antes de lançar.");
        }

        var entry = new CashEntry
        {
            CashSessionId = open.Id,
            Kind = kind,
            Amount = amount,
            Description = TextCleaner.Line(description),
            OccurredAtUtc = Now,
            RegisteredBy = RecordName,
        };
        if (CashRegister.ValidateEntry(entry) is { Count: > 0 } issues)
        {
            return Operation.Failure<CashSession>(issues);
        }

        return Notify(await sessions.AddEntryAsync(entry, cancellationToken));
    }

    public async Task<OperationResult<CashSession>> CloseAsync(
        decimal counted, decimal leftInDrawer, string notes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notes);
        if (await access.DemandAsync(AccessRight.OperateCashRegister, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<CashSession>(denied.Issues);
        }

        if (await sessions.GetOpenAsync(cancellationToken) is not { } open)
        {
            return Operation.Failure<CashSession>(ClosedCode, "O caixa já está fechado.");
        }

        var text = TextCleaner.Paragraph(notes);
        if (CashRegister.ValidateClosing(counted, leftInDrawer, text) is { Count: > 0 } issues)
        {
            return Operation.Failure<CashSession>(issues);
        }

        var summary = await SummarizeAsync(open, cancellationToken);
        var now = Now;
        var user = RecordName;
        return Notify(await sessions.CloseAsync(
            open.Id,
            session =>
            {
                session.ClosedAtUtc = now;
                session.ClosedBy = user;
                session.ExpectedAmount = summary.Expected;
                session.CountedAmount = counted;
                session.LeftInDrawer = leftInDrawer;
                session.ClosingNotes = text;
            },
            cancellationToken));
    }

    private OperationResult<CashSession> Notify(OperationResult<CashSession> result)
    {
        if (result.Succeeded)
        {
            events.NotifyChanged();
        }

        return result;
    }
}
