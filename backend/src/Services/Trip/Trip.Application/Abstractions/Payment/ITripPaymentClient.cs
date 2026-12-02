namespace Trip.Application.Abstractions.Payment;

public interface ITripPaymentClient
{
    Task<bool> IsMethodAvailableAsync(string paymentMethod, CancellationToken cancellationToken);
}
