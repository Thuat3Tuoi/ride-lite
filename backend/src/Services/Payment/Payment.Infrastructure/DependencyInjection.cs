using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Payment.Application;
using Payment.Application.Abstractions.Data;
using Payment.Application.Abstractions.Email;
using Payment.Application.Features.Checkout;
using Payment.Application.Features.LedgerEntry.Commands.CreatePaymentLedgerEntry;
using Payment.Application.Features.LedgerEntry.Commands.CreateRefundLedgerEntry;
using Payment.Application.Features.LedgerEntry.Queries.GetLedgerEntriesByPaymentId;
using Payment.Application.Features.LedgerEntry.Queries.GetLedgerEntriesByRefundId;
using Payment.Application.Features.Payment.Commands.CancelPayment;
using Payment.Application.Features.Payment.Commands.CompletePayment;
using Payment.Application.Features.Payment.Commands.CreatePayment;
using Payment.Application.Features.Payment.Commands.ProcessPayment;
using Payment.Application.Features.Payment.Queries.GetPaymentById;
using Payment.Application.Features.Payment.Queries.GetPaymentByTripId;
using Payment.Application.Features.Refund.Commands.CompleteRefund;
using Payment.Application.Features.Refund.Commands.CreateRefund;
using Payment.Application.Features.Refund.Commands.ProcessRefund;
using Payment.Application.Features.Refund.Queries.GetRefundById;
using Payment.Application.Features.Refund.Queries.GetRefundsByPaymentId;
using Payment.Infrastructure.Data.DataContext;
using Payment.Infrastructure.Data.Repositories;
using Payment.Infrastructure.Services.Email;

namespace Payment.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Database
        var connectionString =
            configuration.GetConnectionString("Database")
            ?? throw new InvalidOperationException(
                "Database connection string is not configured.");

        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseNpgsql(connectionString));

        // Repositories
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IRefundRepository, RefundRepository>();
        services.AddScoped<ILedgerEntryRepository, LedgerEntryRepository>();
        services.AddScoped<ITripPaymentSyncRepository, TripPaymentSyncRepository>();

        services.AddSingleton(configuration.GetSection("Checkout").Get<CheckoutOptions>() ?? new CheckoutOptions());
        services.AddSingleton<PaymentMethodFactory>();
        services.AddScoped<CheckoutSettlement>();

        // Email configuration
        services.Configure<SmtpOptions>(
            configuration.GetSection(
                SmtpOptions.SectionName
            )
        );

        // Email implementation
        services.AddScoped<IEmailSender, SmtpEmailSender>();

        // Application (FluentValidation & Decorated Handlers)
        services.AddApplication();

        // Command & Query Handlers
        services.AddPaymentHandlers();

        return services;
    }

    private static IServiceCollection AddPaymentHandlers(this IServiceCollection services)
    {
        // Payment Handlers
        services.AddScoped<CreatePaymentHandler>();
        services.AddScoped<ProcessPaymentHandler>();
        services.AddScoped<CompletePaymentHandler>();
        services.AddScoped<CancelPaymentHandler>();
        services.AddScoped<GetPaymentByIdHandler>();
        services.AddScoped<GetPaymentByTripIdHandler>();

        // Refund Handlers
        services.AddScoped<CreateRefundHandler>();
        services.AddScoped<ProcessRefundHandler>();
        services.AddScoped<CompleteRefundHandler>();
        services.AddScoped<GetRefundByIdHandler>();
        services.AddScoped<GetRefundsByPaymentIdHandler>();

        // LedgerEntry Handlers
        services.AddScoped<CreatePaymentLedgerEntryHandler>();
        services.AddScoped<CreateRefundLedgerEntryHandler>();
        services.AddScoped<GetLedgerEntriesByPaymentIdHandler>();
        services.AddScoped<GetLedgerEntriesByRefundIdHandler>();

        return services;
    }
}
