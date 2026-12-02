using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Application.Features.Checkout;
using Payment.Application.Features.Payment.Commands.CreatePayment;
using Payment.Application.Tests.Fakes;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;
using Xunit;
using PaymentEntity = Payment.Domain.Entities.Payment;

namespace Payment.Application.Tests.Features.Payment;

public sealed class CreatePaymentHandlerTests
{
    private static readonly CheckoutOptions SePayOptions = new()
    {
        MerchantId = "test-merchant",
        MerchantSecretKey = "test-merchant-secret",
        IpnSecretKey = "test-ipn-secret",
        PublicBaseUrl = "https://example.test"
    };

    [Theory]
    [InlineData(" cash ", PaymentMethodCodes.Cash, PaymentMethodCodes.Cash)]
    [InlineData(" bank_transfer ", PaymentMethodCodes.BankTransfer, PaymentMethodCodes.SePayProvider)]
    [InlineData(" card ", PaymentMethodCodes.Card, PaymentMethodCodes.SePayProvider)]
    [InlineData(" napas_bank_transfer ", PaymentMethodCodes.NapasBankTransfer, PaymentMethodCodes.SePayProvider)]
    public async Task CreateCheckout_UsesTheSelectedMethodForCommandAndTripEvent(
        string input, string code, string provider)
    {
        var repository = new FakePaymentRepository();
        var handler = FakeCheckoutDependencies.CreateHandler(repository, SePayOptions);

        var created = await handler.HandleAsync(new CreatePaymentCommand(100, input, 50000m));
        var automatic = await handler.OpenTripCheckoutAsync(101, Guid.NewGuid(), code, 50000m, default);

        Assert.Equal(2, repository.Payments.Count);
        Assert.Equal(provider == PaymentMethodCodes.SePayProvider, created.HasOnlineCheckout);
        Assert.Equal(automatic.Id, repository.Payments[1].Id);
        Assert.All(repository.Payments, payment =>
        {
            Assert.Equal(code, payment.PaymentMethod);
            Assert.Equal(provider, payment.ProviderCode);
            Assert.True(payment.IsTripCheckout);
            if (provider == PaymentMethodCodes.SePayProvider)
            {
                Assert.StartsWith("RID-", payment.InvoiceNumber);
            }
            else
            {
                Assert.Null(payment.InvoiceNumber);
            }
        });
    }

    [Fact]
    public async Task OpenTripCheckout_WithoutSePayConfig_ReusesExistingCheckoutButRejectsNewOne()
    {
        var repository = new FakePaymentRepository();
        var configured = FakeCheckoutDependencies.CreateHandler(repository, SePayOptions);
        var attemptId = Guid.NewGuid();
        var existing = await configured.OpenTripCheckoutAsync(100, attemptId, PaymentMethodCodes.Card, 50000m, default);

        var disabled = FakeCheckoutDependencies.CreateHandler(repository);
        var retried = await disabled.OpenTripCheckoutAsync(100, attemptId, PaymentMethodCodes.Card, 50000m, default);
        var failure = await Assert.ThrowsAsync<AppException>(() =>
            disabled.OpenTripCheckoutAsync(101, Guid.NewGuid(), PaymentMethodCodes.Card, 50000m, default));

        Assert.Equal(existing.Id, retried.Id);
        Assert.Equal(existing.InvoiceNumber, retried.InvoiceNumber);
        Assert.Equal(PaymentErrors.CheckoutUnavailable, failure.Error);
        Assert.Single(repository.Payments);
    }

    [Fact]
    public async Task Create_ValidPayment_ShouldSavePayment()
    {
        // Arrange
        var repository = new FakePaymentRepository();
        var handler = FakeCheckoutDependencies.CreateHandler(repository);
        var command = new CreatePaymentCommand(
            TripId: 100,
            PaymentMethod: "CASH",
            Amount: 50000m,
            IdempotencyKey: "test-idem-key-1"
        );

        // Act
        var result = await handler.HandleAsync(command);

        // Assert
        Assert.True(result.Id > 0);
        Assert.Equal(100, result.TripId);
        Assert.Equal("CASH", result.PaymentMethod);
        Assert.Equal(50000m, result.Amount);
        Assert.Equal("Pending", result.Status);
        Assert.Equal("test-idem-key-1", result.IdempotencyKey);
        Assert.Single(repository.Payments);
        Assert.True(repository.Saved);
    }

    [Fact]
    public async Task Create_DuplicateIdempotencyKey_ShouldThrow()
    {
        // Arrange
        var repository = new FakePaymentRepository();
        var existingPayment = PaymentEntity.Create(
            tripId: 100,
            paymentMethod: "CASH",
            amount: 50000m,
            idempotencyKey: "dup-idem-key"
        );
        await repository.AddAsync(existingPayment);

        var handler = FakeCheckoutDependencies.CreateHandler(repository);
        var command = new CreatePaymentCommand(
            TripId: 101,
            PaymentMethod: "CASH",
            Amount: 75000m,
            IdempotencyKey: "dup-idem-key"
        );

        // Act + Assert
        var exception = await Assert.ThrowsAsync<AppException>(
            () => handler.HandleAsync(command)
        );

        Assert.Equal(PaymentErrors.DuplicateIdempotencyKey.Code, exception.Error.Code);
        Assert.Single(repository.Payments);
        Assert.False(repository.Saved);
    }

    [Fact]
    public async Task Create_InvalidAmount_ShouldThrowArgumentException()
    {
        // Arrange
        var repository = new FakePaymentRepository();
        var handler = FakeCheckoutDependencies.CreateHandler(repository);
        var command = new CreatePaymentCommand(
            TripId: 100,
            PaymentMethod: "CASH",
            Amount: -5000m
        );

        // Act + Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => handler.HandleAsync(command)
        );

        Assert.Empty(repository.Payments);
        Assert.False(repository.Saved);
    }

    [Fact]
    public async Task Create_InvalidTripId_ShouldThrowArgumentException()
    {
        // Arrange
        var repository = new FakePaymentRepository();
        var handler = FakeCheckoutDependencies.CreateHandler(repository);
        var command = new CreatePaymentCommand(
            TripId: 0,
            PaymentMethod: "CASH",
            Amount: 50000m
        );

        // Act + Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => handler.HandleAsync(command)
        );

        Assert.Empty(repository.Payments);
        Assert.False(repository.Saved);
    }

    [Fact]
    public async Task Create_WithoutIdempotencyKey_ShouldSaveSuccessfully()
    {
        // Arrange
        var repository = new FakePaymentRepository();
        var handler = FakeCheckoutDependencies.CreateHandler(repository);
        var command = new CreatePaymentCommand(
            TripId: 100,
            PaymentMethod: "CASH",
            Amount: 50000m,
            IdempotencyKey: null
        );

        // Act
        var result = await handler.HandleAsync(command);

        // Assert
        Assert.True(result.Id > 0);
        Assert.Null(result.IdempotencyKey);
        Assert.Single(repository.Payments);
        Assert.True(repository.Saved);
    }
}

