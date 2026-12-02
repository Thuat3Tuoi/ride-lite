using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Application.Abstractions.Data;
using Payment.Application.Abstractions.Messaging;
using Payment.Domain.Errors;
using LedgerEntryEntity = Payment.Domain.Entities.LedgerEntry;

namespace Payment.Application.Features.LedgerEntry.Commands.CreatePaymentLedgerEntry;

public sealed class CreatePaymentLedgerEntryHandler : ICommandHandler<CreatePaymentLedgerEntryCommand, CreatePaymentLedgerEntryResult>
{
    private readonly ILedgerEntryRepository _ledgerEntryRepository;

    public CreatePaymentLedgerEntryHandler(ILedgerEntryRepository ledgerEntryRepository)
    {
        _ledgerEntryRepository = ledgerEntryRepository;
    }

    public async Task<CreatePaymentLedgerEntryResult> HandleAsync(
        CreatePaymentLedgerEntryCommand command,
        CancellationToken cancellationToken = default)
    {
        var entry = await _ledgerEntryRepository.GetByEntryRefAsync(
            LedgerEntryEntity.PaymentReference(command.PaymentId), cancellationToken)
            ?? throw new AppException(PaymentErrors.LedgerEntryNotFound);

        if (entry.Amount != command.Amount || entry.DebitAccount != command.DebitAccount.Trim()
            || entry.CreditAccount != command.CreditAccount.Trim())
        {
            throw new AppException(PaymentErrors.DuplicateLedgerEntryRef);
        }

        return new CreatePaymentLedgerEntryResult(
            entry.Id,
            entry.PaymentId,
            entry.EntryType.ToString(),
            entry.EntryRef,
            entry.DebitAccount,
            entry.CreditAccount,
            entry.Amount,
            entry.CreatedAt
        );
    }
}

