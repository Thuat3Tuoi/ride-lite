using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Application.Abstractions.Data;
using Payment.Application.Abstractions.Messaging;
using Payment.Domain.Errors;
using LedgerEntryEntity = Payment.Domain.Entities.LedgerEntry;

namespace Payment.Application.Features.LedgerEntry.Commands.CreateRefundLedgerEntry;

public sealed class CreateRefundLedgerEntryHandler : ICommandHandler<CreateRefundLedgerEntryCommand, CreateRefundLedgerEntryResult>
{
    private readonly ILedgerEntryRepository _ledgerEntryRepository;

    public CreateRefundLedgerEntryHandler(ILedgerEntryRepository ledgerEntryRepository)
    {
        _ledgerEntryRepository = ledgerEntryRepository;
    }

    public async Task<CreateRefundLedgerEntryResult> HandleAsync(
        CreateRefundLedgerEntryCommand command,
        CancellationToken cancellationToken = default)
    {
        var entry = await _ledgerEntryRepository.GetByEntryRefAsync(
            LedgerEntryEntity.RefundReference(command.RefundId), cancellationToken)
            ?? throw new AppException(PaymentErrors.LedgerEntryNotFound);

        if (entry.PaymentId != command.PaymentId || entry.Amount != command.Amount
            || entry.DebitAccount != command.DebitAccount.Trim()
            || entry.CreditAccount != command.CreditAccount.Trim())
        {
            throw new AppException(PaymentErrors.DuplicateLedgerEntryRef);
        }

        return new CreateRefundLedgerEntryResult(
            entry.Id,
            entry.PaymentId,
            entry.RefundId!.Value,
            entry.EntryType.ToString(),
            entry.EntryRef,
            entry.DebitAccount,
            entry.CreditAccount,
            entry.Amount,
            entry.CreatedAt
        );
    }
}

